# Steam release (SteamPipe)

How a GameBuilder release build gets onto Steam. Tooling in this folder:

| File | Role |
| --- | --- |
| `steam_upload.py` | Picks a release build, writes the SteamPipe scripts, prints or runs the `steamcmd` command |
| `steampipe.json` | Depot ids, asset paths it reads, generated-files folder, optional `steamcmd` path |
| `templates/app_build.vdf`, `templates/depot_build.vdf` | SteamPipe templates; `{{Name}}` tokens are filled by the script |

Generated scripts go to `Builds/SteamPipe/<build name>/` and steamcmd logs to `Builds/SteamPipe/output/` (both git-ignored).

## App ID: the one place to change

The App ID lives **only** in `Assets/_Project/ScriptableObjects/Networking/ConnectionSettings.asset` → `Steam App Id` (480 = Valve's Spacewar test app). The game (`SteamPlatform`), the Workshop uploader (`WorkshopMapUploader`) and `steam_upload.py` all read it from there.

When the own App ID arrives:

1. Set `Steam App Id` in `ConnectionSettings.asset`, save, and commit.
2. On Steamworks, check the depot ids. The first depot is usually App ID + 1; add a second depot for Linux. If they aren't App ID + 1 (Windows) and App ID + 2 (Linux), put the real ids in `steampipe.json` (`WindowsDepotId`, `LinuxDepotId`; `0` means App ID + offset).
3. Steamworks → Installation → General: launch options `ManhuntMultiplayer.exe` (Windows) and `ManhuntMultiplayer` (Linux, OS = Linux), each tied to its depot.
4. Create a `beta` branch in Steamworks → SteamPipe → Builds for the first uploads.
5. Workshop items uploaded to App 480 don't move over. Upload the maps again with Tools/Maps/Upload Selected Map To Workshop and a fresh `WorkshopItemInfo` (clear its ItemId).

## Uploading a build

1. Commit everything, then run **Tools/Build/Release** (one folder with `Windows/` and `Linux/`, no `-dirty` suffix).
2. Install steamcmd (Steamworks SDK `tools/ContentBuilder/builder/steamcmd.exe`, or Valve's standalone download). Point the script at it with `STEAMCMD`, `SteamCmdPath` in `steampipe.json`, or `PATH`.
3. Dry run (nothing is sent): `python Tools/Steam/steam_upload.py`, which writes the scripts and prints the command.
4. Preview (steamcmd logs in and lists the files, uploads nothing): `python Tools/Steam/steam_upload.py --preview --upload --user <build account>`. Check that no `*_BackUpThisFolder_*` or `*_DoNotShip*` file is listed in `Builds/SteamPipe/output/`.
5. Real upload to beta: `python Tools/Steam/steam_upload.py --upload --user <build account> --set-live beta`.
6. Install the beta branch on Windows and Linux through Steam and start it from Steam (the overlay only hooks when Steam launches the game).

steamcmd can exit with 0 after a failed login or build, so confirm success in its output ("Successfully finished AppID ... build") or in the log in `Builds/SteamPipe/output/`, not the exit code.

steamcmd asks for the password and the Steam Guard code itself; the script never stores either. Use a separate build account with only the build permissions.

## What the script refuses

- Development builds (they contain DevTools).
- `-dirty` builds, unless `--allow-dirty` (tests only).
- A build that is missing `Windows/ManhuntMultiplayer.exe` or `Linux/ManhuntMultiplayer`.
- `--upload` while the App ID is still 480.

## Not verified yet (first real upload)

- Whether `FileExclusion` with `*marker*` also drops files inside the IL2CPP backup folder (check the preview file list).
- Whether the Linux executable keeps its executable bit when uploaded from Windows (check the Linux install starts; if not, set the bit after install and look up SteamPipe's options).
- `SteamClient.RestartAppIfNecessary` isn't called yet, so a release exe started outside Steam runs without the overlay. Add it once the own App ID is set (with 480 it would relaunch Spacewar).
