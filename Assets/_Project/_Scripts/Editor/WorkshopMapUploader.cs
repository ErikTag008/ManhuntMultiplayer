using Cysharp.Threading.Tasks;
using Project.Assets._Project._Scripts.Networking;
using Project.Assets._Project._Scripts.SceneFlow.Maps;
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using PublishedFileId = Steamworks.Data.PublishedFileId;
using PublishResult = Steamworks.Ugc.PublishResult;
using SteamClient = Steamworks.SteamClient;
using UgcEditor = Steamworks.Ugc.Editor;

namespace Project.Assets._Project._Scripts.Editor
{
    // Exports the selected bundle map and uploads it as a Workshop item: a new one, or the item its WorkshopItemInfo names.
    // The item's folder holds the same files as the map library (sidecar, bundle, preview), so a subscriber's Steam
    // install folder is scanned like the library. Runs outside play mode only, where the game doesn't own the Steam client.
    public class WorkshopMapUploader : EditorWindow
    {
        private const string MenuPath = "Tools/Maps/Upload Selected Map To Workshop...";
        private const string WindowTitle = "Workshop Upload";
        private const string InfoNameSuffix = "Workshop";
        private const string InfoExtension = ".asset";
        private const string StagingRootFolder = "Temp/WorkshopUpload";
        private const string AgreementUrlFormat = "steam://url/CommunityFilePage/{0}";
        private const string ScriptProperty = "m_Script";
        private const string DialogOk = "OK";
        private const string DialogCancel = "Cancel";
        private const string DialogUpload = "Upload";
        private const string DialogOpenAgreement = "Open agreement";
        // Valve's public test app: anything uploaded there is visible to everyone using it
        private const uint SpacewarAppId = 480;
        private const ulong NoItemId = 0;
        private const float PercentPerUnit = 100f;

        private GameObject _map;
        private WorkshopItemInfo _info;
        private SerializedObject _serializedInfo;
        private string _changeNote = "";
        private bool _isUploading;
        private float _uploadProgress;

        [MenuItem(MenuPath)]
        private static void Open() => GetWindow<WorkshopMapUploader>(WindowTitle);

        private void OnEnable()
        {
            Selection.selectionChanged += HandleSelectionChanged;
            HandleSelectionChanged();
        }

        private void OnGUI()
        {
            if (_map == null)
            {
                EditorGUILayout.HelpBox($"Select a map prefab asset with a {nameof(MapRoot)} on its root.", MessageType.Info);
                return;
            }

            var mapRoot = _map.GetComponent<MapRoot>();
            EditorGUILayout.LabelField("Map", $"{mapRoot.DisplayName} ({mapRoot.Id})");
            if (_info == null)
            {
                EditorGUILayout.HelpBox($"{_map.name} has no Workshop item info yet. It's saved as {_map.name}{InfoNameSuffix}{InfoExtension} next to the prefab.", MessageType.Info);
                if (GUILayout.Button("Create Workshop Item Info")) SetInfo(CreateInfo(_map));
                return;
            }

            using (new EditorGUI.DisabledScope(_isUploading))
            {
                DrawInfo();
                _changeNote = EditorGUILayout.TextField("Change note", _changeNote);
                string itemText = _info.ItemId == NoItemId ? "creates a new Workshop item" : $"updates Workshop item {_info.ItemId}";
                EditorGUILayout.HelpBox($"Upload exports the map first, then {itemText}.", MessageType.None);
                if (GUILayout.Button(DialogUpload)) StartUpload();
            }

            if (!_isUploading) return;

            var progressRect = EditorGUILayout.GetControlRect();
            EditorGUI.ProgressBar(progressRect, _uploadProgress, $"Uploading {Mathf.RoundToInt(_uploadProgress * PercentPerUnit)}%");
        }

        private void HandleSelectionChanged()
        {
            // the upload keeps the map it started with
            if (_isUploading) return;

            _map = MapBundleExporter.GetSelectedMapPrefab();
            SetInfo(_map != null ? AssetDatabase.LoadAssetAtPath<WorkshopItemInfo>(GetInfoPath(_map)) : null);
            Repaint();
        }

        private void SetInfo(WorkshopItemInfo info)
        {
            _info = info;
            _serializedInfo = info != null ? new SerializedObject(info) : null;
        }

        private void DrawInfo()
        {
            _serializedInfo.Update();
            var property = _serializedInfo.GetIterator();
            bool enterChildren = true;
            while (property.NextVisible(enterChildren))
            {
                enterChildren = false;
                if (property.name == ScriptProperty) continue;

                EditorGUILayout.PropertyField(property, true);
            }
            _serializedInfo.ApplyModifiedProperties();
        }

        private void StartUpload()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog(WindowTitle, "Leave play mode first: the game owns the Steam client while it runs.", DialogOk);
                return;
            }

            // the game shuts its client down when play mode ends, so outside it only a running upload holds one
            if (SteamClient.IsValid)
            {
                EditorUtility.DisplayDialog(WindowTitle, "Another upload is still running. Wait for it to finish.", DialogOk);
                return;
            }

            if (!TryFindAsset(out WorkshopSettings workshopSettings) || !TryFindAsset(out ConnectionSettings connectionSettings)) return;
            if (!MapBundleExporter.TryGetSettings(out var librarySettings)) return;

            uint appId = connectionSettings.SteamAppId;
            string itemText = _info.ItemId == NoItemId ? "a new item" : $"item {_info.ItemId}";
            string spacewarWarning = appId == SpacewarAppId ? "\n\nApp 480 is Valve's public Spacewar test app: other developers can see what's uploaded there." : "";
            string question = $"Upload {_map.name} to the Workshop of Steam app {appId} as {itemText}, visibility {_info.Visibility}?{spacewarWarning}";
            if (!EditorUtility.DisplayDialog(WindowTitle, question, DialogUpload, DialogCancel)) return;

            if (!MapBundleExporter.TryExport(_map, librarySettings, out var bundleInfo)) return;

            string contentFolder = StageContent(bundleInfo, librarySettings);
            string previewPath = string.IsNullOrEmpty(bundleInfo.PreviewFileName) ? null : Path.Combine(contentFolder, bundleInfo.PreviewFileName);
            string title = string.IsNullOrEmpty(_info.Title) ? bundleInfo.DisplayName : _info.Title;
            UploadAsync(appId, workshopSettings.MapTag, title, contentFolder, previewPath).Forget();
        }

        // a fresh folder with only this map's files, so nothing else in the library goes up with it
        private static string StageContent(MapBundleInfo bundleInfo, MapLibrarySettings librarySettings)
        {
            string contentFolder = Path.GetFullPath(Path.Combine(StagingRootFolder, bundleInfo.Id));
            if (Directory.Exists(contentFolder)) Directory.Delete(contentFolder, true);
            Directory.CreateDirectory(contentFolder);

            string libraryFolder = librarySettings.FolderPath;
            CopyFile(libraryFolder, contentFolder, librarySettings.GetInfoFileName(bundleInfo.Id));
            foreach (var bundle in bundleInfo.Bundles) CopyFile(libraryFolder, contentFolder, bundle.BundleFileName);
            if (!string.IsNullOrEmpty(bundleInfo.PreviewFileName)) CopyFile(libraryFolder, contentFolder, bundleInfo.PreviewFileName);
            return contentFolder;
        }

        private static void CopyFile(string sourceFolder, string targetFolder, string fileName) =>
            File.Copy(Path.Combine(sourceFolder, fileName), Path.Combine(targetFolder, fileName), true);

        private async UniTaskVoid UploadAsync(uint appId, string mapTag, string title, string contentFolder, string previewPath)
        {
            var info = _info;
            _isUploading = true;
            _uploadProgress = 0f;
            // a domain reload mid-upload would drop the Steam client and this method with it
            EditorApplication.LockReloadAssemblies();
            // the game would take over this client and lose it when the upload shuts it down
            EditorApplication.playModeStateChanged += BlockPlayMode;
            bool hasStartedSteam = false;
            try
            {
                // asyncCallbacks off: the Editor update pumps them on the main thread below
                SteamClient.Init(appId, false);
                hasStartedSteam = true;
                EditorApplication.update += SteamClient.RunCallbacks;

                var item = CreateItemEditor(info, appId, mapTag, title, contentFolder, previewPath);
                var progress = new Progress<float>(HandleUploadProgress);
                var result = await item.SubmitAsync(progress).AsUniTask();
                HandleResult(info, result);
            }
            catch (Exception exception)
            {
                Debug.LogError($"[{nameof(WorkshopMapUploader)}] The upload failed: {exception}");
                EditorUtility.DisplayDialog(WindowTitle, $"The upload failed: {exception.Message}\n\nIs Steam running and signed in?", DialogOk);
            }
            finally
            {
                EditorApplication.update -= SteamClient.RunCallbacks;
                if (hasStartedSteam) SteamClient.Shutdown();
                EditorApplication.playModeStateChanged -= BlockPlayMode;
                EditorApplication.UnlockReloadAssemblies();
                _isUploading = false;
                // the window may have been closed during the upload
                if (this != null) Repaint();
            }
        }

        // static, so it still runs after the window closes mid-upload
        private static void BlockPlayMode(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.ExitingEditMode) return;

            EditorApplication.isPlaying = false;
            EditorUtility.DisplayDialog(WindowTitle, "Wait for the Workshop upload to finish before entering play mode.", DialogOk);
        }

        private UgcEditor CreateItemEditor(WorkshopItemInfo info, uint appId, string mapTag, string title, string contentFolder, string previewPath)
        {
            var item = info.ItemId == NoItemId
                ? UgcEditor.NewCommunityFile.ForAppId(appId)
                : new UgcEditor(new PublishedFileId { Value = info.ItemId });
            item = item
                .WithTitle(title)
                .WithContent(contentFolder)
                .WithTag(mapTag);
            // empty keeps the description already written on the item's Steam page
            if (!string.IsNullOrEmpty(info.Description)) item = item.WithDescription(info.Description);
            item = info.Visibility switch
            {
                WorkshopVisibility.Public => item.WithPublicVisibility(),
                WorkshopVisibility.FriendsOnly => item.WithFriendsOnlyVisibility(),
                _ => item.WithPrivateVisibility()
            };
            if (previewPath != null) item = item.WithPreviewFile(previewPath);
            if (!string.IsNullOrEmpty(_changeNote)) item = item.WithChangeLog(_changeNote);
            return item;
        }

        private void HandleUploadProgress(float progress)
        {
            _uploadProgress = progress;
            if (this != null) Repaint();
        }

        private void HandleResult(WorkshopItemInfo info, PublishResult result)
        {
            ulong itemId = result.FileId.Value;
            // a new item can exist even when its first upload failed, so the retry updates it instead of making another one
            if (itemId != NoItemId && itemId != info.ItemId)
            {
                info.SetItemId(itemId);
                EditorUtility.SetDirty(info);
                AssetDatabase.SaveAssetIfDirty(info);
            }

            if (!result.Success)
            {
                Debug.LogError($"[{nameof(WorkshopMapUploader)}] Steam refused the upload: {result.Result}.");
                EditorUtility.DisplayDialog(WindowTitle, $"Steam refused the upload: {result.Result}.", DialogOk);
                return;
            }

            if (this != null) _changeNote = "";
            Debug.Log($"[{nameof(WorkshopMapUploader)}] Uploaded Workshop item {itemId}.", info);
            if (!result.NeedsWorkshopAgreement)
            {
                EditorUtility.DisplayDialog(WindowTitle, $"Uploaded Workshop item {itemId}.", DialogOk);
                return;
            }

            // Steam keeps the item hidden until the uploader accepts the Workshop legal agreement
            string agreementMessage = $"Uploaded Workshop item {itemId}, but Steam keeps it hidden until you accept the Workshop agreement on its page.";
            if (EditorUtility.DisplayDialog(WindowTitle, agreementMessage, DialogOpenAgreement, DialogOk))
            {
                Application.OpenURL(string.Format(AgreementUrlFormat, itemId));
            }
        }

        private static WorkshopItemInfo CreateInfo(GameObject map)
        {
            var info = CreateInstance<WorkshopItemInfo>();
            AssetDatabase.CreateAsset(info, GetInfoPath(map));
            AssetDatabase.SaveAssets();
            return info;
        }

        private static string GetInfoPath(GameObject map)
        {
            string prefabPath = AssetDatabase.GetAssetPath(map);
            string folder = Path.GetDirectoryName(prefabPath).Replace('\\', '/');
            return $"{folder}/{map.name}{InfoNameSuffix}{InfoExtension}";
        }

        // editor code may search the AssetDatabase; the game gets these settings through Reflex
        private static bool TryFindAsset<T>(out T asset) where T : ScriptableObject
        {
            asset = null;
            string[] guids = AssetDatabase.FindAssets($"t:{typeof(T).Name}");
            if (guids.Length > 0) asset = AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guids[0]));
            if (asset != null) return true;

            EditorUtility.DisplayDialog(WindowTitle, $"There is no {typeof(T).Name} asset in the project.", DialogOk);
            return false;
        }

        private void OnDisable() => Selection.selectionChanged -= HandleSelectionChanged;
    }
}
