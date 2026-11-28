"""Generates SteamPipe build scripts for a GameBuilder release build and optionally uploads it with steamcmd.

The App ID is read from ConnectionSettings.asset (the one place it lives), depot ids and paths from steampipe.json,
platform folder names and excluded folder markers from GameBuildSettings.asset.

Without --upload nothing is sent to Steam: the VDF files are written and the steamcmd command is printed.
See Tools/Steam/README.md.
"""

import argparse
import json
import os
import re
import shutil
import subprocess
import sys
from pathlib import Path

ToolFolder = Path(__file__).resolve().parent
ProjectRoot = ToolFolder.parent.parent
ConfigPath = ToolFolder / "steampipe.json"
TemplateFolder = ToolFolder / "templates"
SteamCmdEnvironmentVariable = "STEAMCMD"
SteamCmdExecutableName = "steamcmd"
WindowsExecutableExtension = ".exe"


class ReleaseError(Exception):
    pass


def read_serialized_value(asset_path, field_name):
    text = asset_path.read_text(encoding="utf-8")
    match = re.search(rf"^\s*<?{re.escape(field_name)}>?(?:k__BackingField)?:[ \t]*(.*)$", text, re.MULTILINE)
    if match is None:
        raise ReleaseError(f"{field_name} not found in {asset_path}")
    return match.group(1).strip()


def read_serialized_list(asset_path, field_name):
    lines = asset_path.read_text(encoding="utf-8").splitlines()
    header = re.compile(rf"^(\s*)<?{re.escape(field_name)}>?(?:k__BackingField)?:\s*(\[\])?\s*$")
    for index, line in enumerate(lines):
        match = header.match(line)
        if match is None:
            continue
        if match.group(2):
            return []
        indent = len(match.group(1))
        values = []
        for item in lines[index + 1:]:
            item_match = re.match(r"^(\s*)- (.*)$", item)
            if item_match is None or len(item_match.group(1)) < indent:
                break
            values.append(item_match.group(2).strip())
        return values
    raise ReleaseError(f"{field_name} not found in {asset_path}")


def load_settings():
    config = json.loads(ConfigPath.read_text(encoding="utf-8"))
    connection_asset = ProjectRoot / config["ConnectionSettingsAsset"]
    build_asset = ProjectRoot / config["GameBuildSettingsAsset"]
    project_asset = ProjectRoot / config["ProjectSettingsAsset"]

    app_id = int(read_serialized_value(connection_asset, "SteamAppId"))
    settings = {
        "AppId": app_id,
        "SpacewarAppId": int(config["SpacewarAppId"]),
        "WindowsDepotId": int(config["WindowsDepotId"]) or app_id + int(config["WindowsDepotOffset"]),
        "LinuxDepotId": int(config["LinuxDepotId"]) or app_id + int(config["LinuxDepotOffset"]),
        "IsWindowsDepotDefault": int(config["WindowsDepotId"]) == 0,
        "IsLinuxDepotDefault": int(config["LinuxDepotId"]) == 0,
        "GeneratedFolder": ProjectRoot / config["GeneratedFolder"],
        "SteamCmdPath": config["SteamCmdPath"],
        "OutputRootFolder": ProjectRoot / read_serialized_value(build_asset, "OutputRootFolder"),
        "ReleaseLabel": read_serialized_value(build_asset, "ReleaseLabel"),
        "DirtyTreeSuffix": read_serialized_value(build_asset, "DirtyTreeSuffix"),
        "WindowsFolderName": read_serialized_value(build_asset, "WindowsFolderName"),
        "LinuxFolderName": read_serialized_value(build_asset, "LinuxFolderName"),
        "ExcludedFolderMarkers": read_serialized_list(build_asset, "ExcludedFolderMarkers"),
        "ProductName": read_serialized_value(project_asset, "productName"),
    }
    if settings["WindowsDepotId"] == settings["LinuxDepotId"]:
        raise ReleaseError("WindowsDepotId and LinuxDepotId are the same; fix steampipe.json")
    return settings


def is_release_build(folder_name, settings):
    return f"-{settings['ReleaseLabel']}-" in folder_name


def find_build_folder(requested_path, settings, is_dirty_allowed):
    if requested_path:
        folder = Path(requested_path).resolve()
        if not folder.is_dir():
            raise ReleaseError(f"Build folder {folder} doesn't exist")
        return folder

    root = settings["OutputRootFolder"]
    candidates = [path for path in root.iterdir() if path.is_dir() and is_release_build(path.name, settings)
                  and (is_dirty_allowed or not path.name.endswith(settings["DirtyTreeSuffix"]))] if root.is_dir() else []
    if not candidates:
        raise ReleaseError(f"No clean release build in {root}; commit and run Tools/Build/Release, or pick one with --build")
    return max(candidates, key=lambda path: path.stat().st_mtime)


def check_build_folder(folder, settings, is_dirty_allowed):
    if not is_release_build(folder.name, settings):
        raise ReleaseError(f"{folder.name} isn't a {settings['ReleaseLabel']} build; development builds carry DevTools and never ship")
    if folder.name.endswith(settings["DirtyTreeSuffix"]) and not is_dirty_allowed:
        raise ReleaseError(f"{folder.name} was built from uncommitted changes; commit, rebuild, or pass --allow-dirty for a test")

    platforms = [
        (settings["WindowsFolderName"], settings["ProductName"] + WindowsExecutableExtension),
        (settings["LinuxFolderName"], settings["ProductName"]),
    ]
    for platform_folder, executable in platforms:
        if not (folder / platform_folder / executable).is_file():
            raise ReleaseError(f"{folder / platform_folder / executable} is missing; the build must contain both platforms")


def fill_template(template_name, values):
    text = (TemplateFolder / template_name).read_text(encoding="utf-8")
    for key, value in values.items():
        text = text.replace("{{" + key + "}}", str(value))
    leftover = re.search(r"\{\{(\w+)\}\}", text)
    if leftover is not None:
        raise ReleaseError(f"{template_name}: no value for {{{{{leftover.group(1)}}}}}")
    return text


def vdf_text(value):
    return re.sub(r"[\r\n]+", " ", str(value)).replace('"', "'").replace("{", "(").replace("}", ")")


def write_scripts(build_folder, settings, description, set_live, is_preview):
    script_folder = settings["GeneratedFolder"] / build_folder.name
    output_folder = settings["GeneratedFolder"] / "output"
    script_folder.mkdir(parents=True, exist_ok=True)
    output_folder.mkdir(parents=True, exist_ok=True)

    exclusions = "\n".join(f'\t"FileExclusion" "*{vdf_text(marker)}*"' for marker in settings["ExcludedFolderMarkers"])
    depots = [
        (settings["WindowsDepotId"], settings["WindowsFolderName"]),
        (settings["LinuxDepotId"], settings["LinuxFolderName"]),
    ]
    depot_scripts = {}
    for depot_id, platform_folder in depots:
        depot_path = script_folder / f"depot_build_{depot_id}.vdf"
        depot_path.write_text(fill_template("depot_build.vdf", {
            "DepotId": depot_id,
            "ContentRoot": build_folder / platform_folder,
            "FileExclusions": exclusions,
        }), encoding="utf-8")
        depot_scripts[platform_folder] = depot_path

    app_path = script_folder / f"app_build_{settings['AppId']}.vdf"
    app_path.write_text(fill_template("app_build.vdf", {
        "AppId": settings["AppId"],
        "Description": vdf_text(description or build_folder.name),
        "Preview": 1 if is_preview else 0,
        "SetLive": vdf_text(set_live),
        "BuildOutput": output_folder,
        "WindowsDepotId": settings["WindowsDepotId"],
        "WindowsDepotScript": depot_scripts[settings["WindowsFolderName"]],
        "LinuxDepotId": settings["LinuxDepotId"],
        "LinuxDepotScript": depot_scripts[settings["LinuxFolderName"]],
    }), encoding="utf-8")
    return app_path


def find_steamcmd(settings):
    for candidate in (os.environ.get(SteamCmdEnvironmentVariable), settings["SteamCmdPath"]):
        if candidate and Path(candidate).is_file():
            return candidate
    found = shutil.which(SteamCmdExecutableName)
    if found is None:
        raise ReleaseError(f"steamcmd not found; set {SteamCmdEnvironmentVariable}, SteamCmdPath in steampipe.json, or add it to PATH")
    return found


def main():
    parser = argparse.ArgumentParser(description="Generate SteamPipe scripts for a release build and optionally upload it.")
    parser.add_argument("--build", help="build folder (default: the newest Builds/*-Release-* folder)")
    parser.add_argument("--desc", help="build description shown on Steamworks (default: the build folder name)")
    parser.add_argument("--set-live", default="", help="branch to set the build live on, e.g. beta (default: none)")
    parser.add_argument("--preview", action="store_true", help="steamcmd checks and lists the files but uploads nothing")
    parser.add_argument("--allow-dirty", action="store_true", help="accept a build made from uncommitted changes (tests only)")
    parser.add_argument("--upload", action="store_true", help="run steamcmd; without it only the scripts are written")
    parser.add_argument("--user", help="Steam build account for --upload; steamcmd asks for the password and Steam Guard code")
    arguments = parser.parse_args()

    try:
        settings = load_settings()
        build_folder = find_build_folder(arguments.build, settings, arguments.allow_dirty)
        check_build_folder(build_folder, settings, arguments.allow_dirty)
        app_script = write_scripts(build_folder, settings, arguments.desc, arguments.set_live, arguments.preview)

        print(f"Build:   {build_folder}")
        print(f"App:     {settings['AppId']}")
        for platform, key in (("Windows", "WindowsDepotId"), ("Linux", "LinuxDepotId")):
            default_note = " (App ID + offset, check it on Steamworks)" if settings[f"Is{platform}DepotDefault"] else ""
            print(f"{platform + ' depot:':<15}{settings[key]}{default_note}")
        print(f"Scripts: {app_script.parent}")

        is_spacewar = settings["AppId"] == settings["SpacewarAppId"]
        if is_spacewar:
            print(f"\nApp {settings['AppId']} is Valve's Spacewar test app: set your own App ID in ConnectionSettings.asset before uploading.")
        command_user = arguments.user or "<build account>"
        print(f'\nUpload command:\n  steamcmd +login {command_user} +run_app_build "{app_script}" +quit')

        if not arguments.upload:
            return 0
        if is_spacewar:
            raise ReleaseError("Refusing to upload to Spacewar")
        if not arguments.user:
            raise ReleaseError("--upload needs --user")
        steamcmd = find_steamcmd(settings)
        return subprocess.call([steamcmd, "+login", arguments.user, "+run_app_build", str(app_script), "+quit"])
    except ReleaseError as error:
        print(f"ERROR: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
