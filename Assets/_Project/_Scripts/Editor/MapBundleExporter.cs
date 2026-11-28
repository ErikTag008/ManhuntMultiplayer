using Project.Assets._Project._Scripts.SceneFlow.Maps;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Project.Assets._Project._Scripts.Editor
{
    // Exports the selected map prefab (with a MapRoot) as a bundle map into the local map library, one bundle per MapLibrarySettings bundle target
    public static class MapBundleExporter
    {
        private const string ExportPath = "Tools/Maps/Export Selected Map Bundle";
        private const string OpenLibraryPath = "Tools/Maps/Open Map Library Folder";
        private const string TempOutputFolder = "Temp/MapBundles";
        // the build also writes a manifest bundle named after its folder, which must not clash with the map's bundle
        private const string OutputFolderSuffix = "-build";
        private const string SdkVersionProperty = "_sdkVersion";
        private const string DialogTitle = "Export Map Bundle";
        private const string DialogOk = "OK";
        private const BuildAssetBundleOptions BundleOptions = BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode;

        [MenuItem(ExportPath)]
        private static void ExportSelected()
        {
            if (!TryGetSettings(out var settings)) return;

            var map = GetSelectedMapPrefab();
            if (map == null)
            {
                EditorUtility.DisplayDialog(DialogTitle, $"Select a map prefab asset with a {nameof(MapRoot)} on its root.", DialogOk);
                return;
            }

            TryExport(map, settings, out _);
        }

        [MenuItem(ExportPath, true)]
        private static bool CanExportSelected() => GetSelectedMapPrefab() != null;

        // validates and builds the map into the library folder; shows its own dialog when it can't
        public static bool TryExport(GameObject map, MapLibrarySettings settings, out MapBundleInfo info)
        {
            info = null;
            StampSdkVersion(map.GetComponent<MapRoot>());
            var errors = new List<string>();
            bool hasPreview = MapPreviewCapture.TryFindBundlePreview(map, settings, out string previewSourcePath);
            // Steam refuses a preview of exactly its limit too, after it has already created the item
            if (hasPreview && new FileInfo(previewSourcePath).Length >= settings.MaxPreviewSizeInBytes)
            {
                errors.Add($"Its preview {Path.GetFileName(previewSourcePath)} must be smaller than {settings.MaxPreviewSizeInKilobytes} KB.");
                ShowErrors(map.name, errors);
                return false;
            }

            if (!MapValidator.Validate(map, settings, MapValidator.NoBundleSize, errors))
            {
                ShowErrors(map.name, errors);
                return false;
            }

            if (!TryGetBuildTargets(settings, errors, out var buildTargets))
            {
                ShowErrors(map.name, errors);
                return false;
            }

            var mapRoot = map.GetComponent<MapRoot>();
            // every platform builds before anything is copied, so a failed build leaves the library's older export whole
            var builtBundlePaths = new List<string>();
            long largestBundleSizeInBytes = 0;
            foreach (var (target, buildTarget) in buildTargets)
            {
                if (!TryBuildBundle(map, mapRoot.Id, target.Name, buildTarget, out string builtBundlePath)) return false;

                builtBundlePaths.Add(builtBundlePath);
                largestBundleSizeInBytes = Math.Max(largestBundleSizeInBytes, new FileInfo(builtBundlePath).Length);
            }

            if (!MapValidator.Validate(map, settings, largestBundleSizeInBytes, errors))
            {
                ShowErrors(map.name, errors);
                return false;
            }

            string libraryFolder = settings.FolderPath;
            Directory.CreateDirectory(libraryFolder);
            info = new MapBundleInfo
            {
                Id = mapRoot.Id,
                DisplayName = mapRoot.DisplayName,
                SdkVersion = mapRoot.SdkVersion
            };
            var oldBundleFileNames = GetOldBundleFileNames(mapRoot.Id, settings);
            try
            {
                for (int i = 0; i < buildTargets.Count; i++)
                {
                    string platform = buildTargets[i].Target.Name;
                    string bundleFileName = settings.GetBundleFileName(mapRoot.Id, platform);
                    File.Copy(builtBundlePaths[i], Path.Combine(libraryFolder, bundleFileName), true);
                    info.Bundles.Add(new MapPlatformBundle { Platform = platform, BundleFileName = bundleFileName });
                    oldBundleFileNames.Remove(bundleFileName);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // nothing was deleted yet, so the old sidecar's files are still there (one may be half-copied and fail its load)
                errors.Add($"Copying a bundle into the library failed ({e.Message}). Leave Play Mode if it has the map loaded, then export again.");
                ShowErrors(map.name, errors);
                return false;
            }

            // only after every new bundle is in place, so a failed copy never removes a file the old sidecar needs
            foreach (var oldBundleFileName in oldBundleFileNames)
            {
                string oldBundlePath = Path.Combine(libraryFolder, oldBundleFileName);
                try
                {
                    if (File.Exists(oldBundlePath)) File.Delete(oldBundlePath);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    // a stale file the new sidecar doesn't list is harmless, so the export still finishes
                    Debug.LogWarning($"[{nameof(MapBundleExporter)}] Couldn't delete the old bundle {oldBundleFileName}: {e.Message}", map);
                }
            }

            info.PreviewFileName = CopyPreview(mapRoot.Id, hasPreview ? previewSourcePath : null, settings);
            string infoPath = Path.Combine(libraryFolder, settings.GetInfoFileName(mapRoot.Id));
            File.WriteAllText(infoPath, JsonUtility.ToJson(info, true));
            Debug.Log($"[{nameof(MapBundleExporter)}] Exported {mapRoot.DisplayName} for {buildTargets.Count} platforms (largest bundle {largestBundleSizeInBytes} bytes) to {libraryFolder}", map);
            if (!hasPreview)
            {
                Debug.LogWarning($"[{nameof(MapBundleExporter)}] {map.name} has no {map.name}{MapPreviewCapture.PreviewNameSuffix} image next to it, " +
                    $"so the map vote shows it without a preview. Use {MapPreviewCapture.CapturePath} or save a PNG/JPG under that name.", map);
            }

            return true;
        }

        [MenuItem(OpenLibraryPath)]
        private static void OpenLibraryFolder()
        {
            if (!TryGetSettings(out var settings)) return;

            Directory.CreateDirectory(settings.FolderPath);
            EditorUtility.RevealInFinder(settings.FolderPath);
        }

        public static GameObject GetSelectedMapPrefab()
        {
            var selected = Selection.activeGameObject;
            if (selected == null || !PrefabUtility.IsPartOfPrefabAsset(selected)) return null;

            var root = selected.transform.root.gameObject;
            return root.TryGetComponent(out MapRoot _) ? root : null;
        }

        // editor code may search the AssetDatabase; the game gets the settings through Reflex
        public static bool TryGetSettings(out MapLibrarySettings settings)
        {
            settings = null;
            string[] guids = AssetDatabase.FindAssets($"t:{nameof(MapLibrarySettings)}");
            if (guids.Length > 0) settings = AssetDatabase.LoadAssetAtPath<MapLibrarySettings>(AssetDatabase.GUIDToAssetPath(guids[0]));
            if (settings != null) return true;

            EditorUtility.DisplayDialog(DialogTitle, $"There is no {nameof(MapLibrarySettings)} asset in the project.", DialogOk);
            return false;
        }

        // the bundle carries the SDK version it was exported with
        private static void StampSdkVersion(MapRoot mapRoot)
        {
            if (mapRoot.SdkVersion == MapSdk.Version) return;

            var serializedRoot = new SerializedObject(mapRoot);
            serializedRoot.FindProperty(SdkVersionProperty).intValue = MapSdk.Version;
            serializedRoot.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssetIfDirty(mapRoot.gameObject);
        }

        // every target must be a known build target with its build support module installed, or nothing is exported
        private static bool TryGetBuildTargets(MapLibrarySettings settings, List<string> errors, out List<(MapBundleTarget Target, BuildTarget BuildTarget)> buildTargets)
        {
            buildTargets = new();
            if (settings.BundleTargets.Count == 0) errors.Add($"{nameof(MapLibrarySettings)} lists no bundle targets.");

            foreach (var target in settings.BundleTargets)
            {
                if (!Enum.TryParse(target.BuildTargetName, out BuildTarget buildTarget))
                {
                    errors.Add($"The bundle target {target.Name} names an unknown build target \"{target.BuildTargetName}\".");
                    continue;
                }

                if (!BuildPipeline.IsBuildTargetSupported(BuildPipeline.GetBuildTargetGroup(buildTarget), buildTarget))
                {
                    errors.Add($"Building for {target.Name} needs the {buildTarget} build support module in Unity Hub.");
                    continue;
                }

                buildTargets.Add((target, buildTarget));
            }

            return errors.Count == 0;
        }

        private static bool TryBuildBundle(GameObject map, string mapId, string platform, BuildTarget buildTarget, out string builtBundlePath)
        {
            // AssetBundle names are always lowercase
            string bundleName = mapId.ToLowerInvariant();
            string outputFolder = Path.Combine(TempOutputFolder, $"{mapId}-{platform.ToLowerInvariant()}{OutputFolderSuffix}");
            Directory.CreateDirectory(outputFolder);
            builtBundlePath = Path.Combine(outputFolder, bundleName);

            var builds = new[]
            {
                new AssetBundleBuild
                {
                    assetBundleName = bundleName,
                    assetNames = new[] { AssetDatabase.GetAssetPath(map) }
                }
            };
            // the bundle build compiles player scripts, so it needs the backend the release build uses for that platform (only Mono is installed for Linux)
            var originalBackend = PlayerSettings.GetScriptingBackend(NamedBuildTarget.Standalone);
            var bundleBackend = GetScriptingBackend(buildTarget, originalBackend);
            AssetBundleManifest manifest;
            try
            {
                PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, bundleBackend);
                manifest = BuildPipeline.BuildAssetBundles(outputFolder, builds, BundleOptions, buildTarget);
            }
            finally
            {
                if (bundleBackend != originalBackend)
                {
                    PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, originalBackend);
                    // the bundle build saves dirty assets itself, which wrote the temporary backend to ProjectSettings.asset,
                    // and only SaveAssets writes the restore back (SaveAssetIfDirty skips project settings)
                    AssetDatabase.SaveAssets();
                }
            }

            if (manifest != null && File.Exists(builtBundlePath)) return true;

            EditorUtility.DisplayDialog(DialogTitle, $"Building the {platform} bundle for {map.name} failed; see the Console.", DialogOk);
            return false;
        }

        // the backend GameBuildSettings builds that platform with; any other platform keeps the current one
        private static ScriptingImplementation GetScriptingBackend(BuildTarget buildTarget, ScriptingImplementation currentBackend)
        {
            if (!GameBuildSettings.TryLoad(out var buildSettings)) return currentBackend;

            return buildTarget switch
            {
                BuildTarget.StandaloneWindows64 => buildSettings.WindowsScriptingBackend,
                BuildTarget.StandaloneLinux64 => buildSettings.LinuxScriptingBackend,
                _ => currentBackend
            };
        }

        // the single bundle older exports wrote, and every bundle the previous sidecar lists, so a dropped target leaves no stale file behind;
        // read without the full sidecar checks, so a sidecar from an older SDK still names its files, but only plain bundle file names count
        private static HashSet<string> GetOldBundleFileNames(string mapId, MapLibrarySettings settings)
        {
            // Windows file names ignore case, so a differently cased old name must still match the new file it overwrote
            var fileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { mapId + settings.BundleExtension };
            string infoPath = Path.Combine(settings.FolderPath, settings.GetInfoFileName(mapId));
            if (!File.Exists(infoPath)) return fileNames;

            MapBundleInfo oldInfo;
            try
            {
                oldInfo = JsonUtility.FromJson<MapBundleInfo>(File.ReadAllText(infoPath));
            }
            catch (ArgumentException)
            {
                return fileNames;
            }

            if (oldInfo?.Bundles == null) return fileNames;

            foreach (var bundle in oldInfo.Bundles)
            {
                string fileName = bundle?.BundleFileName;
                if (string.IsNullOrWhiteSpace(fileName) || Path.GetFileName(fileName) != fileName) continue;
                if (!fileName.EndsWith(settings.BundleExtension, StringComparison.OrdinalIgnoreCase)) continue;

                fileNames.Add(fileName);
            }

            return fileNames;
        }

        // copies the preview next to the bundle, replacing an older one in any format; returns its file name, or null without one
        private static string CopyPreview(string mapId, string previewSourcePath, MapLibrarySettings settings)
        {
            string libraryFolder = settings.FolderPath;
            foreach (var extension in settings.PreviewExtensions)
            {
                string oldPreviewPath = Path.Combine(libraryFolder, settings.GetPreviewFileName(mapId, extension));
                if (File.Exists(oldPreviewPath)) File.Delete(oldPreviewPath);
            }

            if (previewSourcePath == null) return null;

            string previewFileName = settings.GetPreviewFileName(mapId, Path.GetExtension(previewSourcePath));
            File.Copy(previewSourcePath, Path.Combine(libraryFolder, previewFileName), true);
            return previewFileName;
        }

        private static void ShowErrors(string mapName, List<string> errors)
        {
            string message = $"{mapName} can't be exported:\n\n- {string.Join("\n- ", errors)}";
            Debug.LogError($"[{nameof(MapBundleExporter)}] {message}");
            EditorUtility.DisplayDialog(DialogTitle, message, DialogOk);
        }
    }
}
