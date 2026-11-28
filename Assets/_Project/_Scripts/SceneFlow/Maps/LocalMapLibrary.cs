using Project.Assets._Project._Scripts.Networking;
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Project.Assets._Project._Scripts.SceneFlow.Maps
{
    // The bundle maps in this machine's library folder and in its installed Workshop items' folders, found through their JSON sidecars.
    // Broken, incomplete or wrong-version maps are skipped with a warning. Hashes are cached per file until its size or write time changes.
    // Each map loads the bundle for this player's platform, but its hash covers every platform's bundle, so all platforms agree on it.
    public class LocalMapLibrary
    {
        private const string HexByteFormat = "x2";
        private const int HexCharsPerByte = 2;
        private const char HashPartSeparator = ':';
        private const char HashLineSeparator = '\n';

        private readonly MapLibrarySettings _settings;
        private readonly IWorkshopMapService _workshopMapService;
        private readonly List<LocalMapEntry> _maps = new();
        private readonly Dictionary<string, CachedHash> _hashCache = new();
        private readonly List<MapPlatformBundle> _sortedBundles = new();
        // null when MapLibrarySettings has no bundle target for this player, which then lists no bundle maps
        private readonly string _platform;

        public IReadOnlyList<LocalMapEntry> Maps => _maps;

        public LocalMapLibrary(MapLibrarySettings settings, IWorkshopMapService workshopMapService)
        {
            _settings = settings;
            _workshopMapService = workshopMapService;
            if (settings.TryGetBundleTarget(Application.platform, out var target)) _platform = target.Name;
            else EUtils.Logger.LogWarning($"[LocalMapLibrary] No map bundle target covers {Application.platform}, so no bundle maps are listed.");

            Rescan();
        }

        // The library folder goes first, so a creator's local copy wins over the Workshop item with the same id
        public void Rescan()
        {
            _maps.Clear();
            if (_platform == null) return;

            ScanFolder(_settings.FolderPath, MapListing.NotWorkshop, 0);
            foreach (var workshopMap in _workshopMapService.InstalledMaps)
            {
                ScanFolder(workshopMap.FolderPath, workshopMap.ItemId, workshopMap.UpdatedUnixSeconds);
            }

            // the file system gives no order, and every machine should list the same maps the same way
            _maps.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        }

        public bool Contains(string mapId)
        {
            foreach (var map in _maps)
            {
                if (map.Id == mapId) return true;
            }

            return false;
        }

        // only the exact same bundle files, every platform's, count
        public bool TryFind(string mapId, string contentHash, out LocalMapEntry entry)
        {
            foreach (var map in _maps)
            {
                if (map.Id != mapId || !string.Equals(map.ContentHash, contentHash, StringComparison.OrdinalIgnoreCase)) continue;

                entry = map;
                return true;
            }

            entry = null;
            return false;
        }

        // What a sidecar says, or why it can't be used
        public static bool TryParseInfo(string json, out MapBundleInfo info, out string reason)
        {
            info = null;
            if (string.IsNullOrWhiteSpace(json))
            {
                reason = "the file is empty.";
                return false;
            }

            try
            {
                info = JsonUtility.FromJson<MapBundleInfo>(json);
            }
            catch (ArgumentException e)
            {
                reason = $"the JSON is broken ({e.Message}).";
                return false;
            }

            reason = GetInfoProblem(info);
            return reason == null;
        }

        public static string ComputeContentHash(string filePath)
        {
            using var stream = File.OpenRead(filePath);
            using var sha256 = SHA256.Create();
            return ToHex(sha256.ComputeHash(stream));
        }

        private void ScanFolder(string folderPath, ulong workshopItemId, long workshopUpdatedUnixSeconds)
        {
            if (!Directory.Exists(folderPath)) return;

            string[] infoPaths;
            try
            {
                infoPaths = Directory.GetFiles(folderPath, $"*{_settings.InfoExtension}");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                EUtils.Logger.LogWarning($"[LocalMapLibrary] Can't read the map folder {folderPath}: {e.Message}");
                return;
            }

            foreach (var infoPath in infoPaths)
            {
                if (!TryLoadEntry(folderPath, infoPath, workshopItemId, workshopUpdatedUnixSeconds, out var entry, out string reason))
                {
                    EUtils.Logger.LogWarning($"[LocalMapLibrary] Skipped {Path.GetFileName(infoPath)}: {reason}");
                    continue;
                }

                if (Contains(entry.Id))
                {
                    EUtils.Logger.LogWarning($"[LocalMapLibrary] Skipped {Path.GetFileName(infoPath)}: another map already uses the id {entry.Id}.");
                    continue;
                }

                _maps.Add(entry);
            }
        }

        // null when the info is usable
        private static string GetInfoProblem(MapBundleInfo info)
        {
            if (info == null) return "the file has no map info.";
            if (info.SdkVersion != MapSdk.Version) return $"it was made with map SDK {info.SdkVersion}; this game uses {MapSdk.Version}.";
            if (!MapValidator.IsValidId(info.Id)) return $"the id \"{info.Id}\" isn't valid.";
            if (string.IsNullOrWhiteSpace(info.DisplayName)) return "it has no display name.";
            if (info.Bundles == null || info.Bundles.Count == 0) return "it lists no bundles; export it again.";

            var platforms = new HashSet<string>();
            foreach (var bundle in info.Bundles)
            {
                if (bundle == null || string.IsNullOrWhiteSpace(bundle.Platform)) return "a bundle has no platform.";
                if (!platforms.Add(bundle.Platform)) return $"it lists two bundles for {bundle.Platform}.";
                // a bundle must sit next to its sidecar, so a sidecar can't point anywhere else on the machine
                if (string.IsNullOrWhiteSpace(bundle.BundleFileName) || Path.GetFileName(bundle.BundleFileName) != bundle.BundleFileName)
                {
                    return $"the bundle file name \"{bundle.BundleFileName}\" isn't a plain file name.";
                }
            }

            return null;
        }

        private bool TryLoadEntry(string folderPath, string infoPath, ulong workshopItemId, long workshopUpdatedUnixSeconds, out LocalMapEntry entry, out string reason)
        {
            entry = null;
            string json;
            try
            {
                json = File.ReadAllText(infoPath);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                reason = $"it can't be read ({e.Message}).";
                return false;
            }

            if (!TryParseInfo(json, out var info, out reason)) return false;

            if (!info.TryGetBundle(_platform, out var platformBundle))
            {
                reason = $"it has no bundle for {_platform}.";
                return false;
            }

            foreach (var bundle in info.Bundles)
            {
                if (File.Exists(Path.Combine(folderPath, bundle.BundleFileName))) continue;

                reason = $"its bundle {bundle.BundleFileName} is missing.";
                return false;
            }

            try
            {
                string bundlePath = Path.Combine(folderPath, platformBundle.BundleFileName);
                var bundleFile = new FileInfo(bundlePath);
                string contentHash = GetMapHash(folderPath, info);
                string previewPath = GetPreviewPath(folderPath, info);
                entry = new LocalMapEntry(info.Id, info.DisplayName, bundlePath, contentHash, bundleFile.Length, previewPath, workshopItemId, workshopUpdatedUnixSeconds);
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                reason = $"its bundle can't be read ({e.Message}).";
                return false;
            }
        }

        // a broken preview doesn't make the map unplayable; it only shows without one
        private string GetPreviewPath(string folderPath, MapBundleInfo info)
        {
            string fileName = info.PreviewFileName;
            if (string.IsNullOrWhiteSpace(fileName)) return null;

            string problem = GetPreviewProblem(folderPath, fileName);
            if (problem == null) return Path.Combine(folderPath, fileName);

            EUtils.Logger.LogWarning($"[LocalMapLibrary] {info.Id} shows without a preview: {problem}");
            return null;
        }

        // null when the preview file can be used
        private string GetPreviewProblem(string folderPath, string fileName)
        {
            if (Path.GetFileName(fileName) != fileName) return $"the preview file name \"{fileName}\" isn't a plain file name.";
            if (!_settings.IsPreviewExtension(Path.GetExtension(fileName))) return $"{fileName} isn't a PNG or JPG image.";

            var previewFile = new FileInfo(Path.Combine(folderPath, fileName));
            if (!previewFile.Exists) return $"{fileName} is missing.";
            if (previewFile.Length > _settings.MaxPreviewSizeInBytes) return $"{fileName} is larger than {_settings.MaxPreviewSizeInKilobytes} KB.";

            return null;
        }

        // a hash of every platform's bundle hash in platform order, so the listing order in the sidecar doesn't matter
        private string GetMapHash(string folderPath, MapBundleInfo info)
        {
            _sortedBundles.Clear();
            _sortedBundles.AddRange(info.Bundles);
            _sortedBundles.Sort((a, b) => string.CompareOrdinal(a.Platform, b.Platform));

            var lines = new StringBuilder();
            foreach (var bundle in _sortedBundles)
            {
                string fileHash = GetContentHash(new FileInfo(Path.Combine(folderPath, bundle.BundleFileName)));
                lines.Append(bundle.Platform).Append(HashPartSeparator).Append(fileHash).Append(HashLineSeparator);
            }

            using var sha256 = SHA256.Create();
            return ToHex(sha256.ComputeHash(Encoding.UTF8.GetBytes(lines.ToString())));
        }

        private static string ToHex(byte[] hash)
        {
            var builder = new StringBuilder(hash.Length * HexCharsPerByte);
            foreach (byte value in hash) builder.Append(value.ToString(HexByteFormat));
            return builder.ToString();
        }

        private string GetContentHash(FileInfo bundleFile)
        {
            string path = bundleFile.FullName;
            if (_hashCache.TryGetValue(path, out var cached) && cached.SizeInBytes == bundleFile.Length && cached.LastWriteTimeUtc == bundleFile.LastWriteTimeUtc)
            {
                return cached.ContentHash;
            }

            string contentHash = ComputeContentHash(path);
            _hashCache[path] = new CachedHash(bundleFile.Length, bundleFile.LastWriteTimeUtc, contentHash);
            return contentHash;
        }

        private readonly struct CachedHash
        {
            public readonly long SizeInBytes;
            public readonly DateTime LastWriteTimeUtc;
            public readonly string ContentHash;

            public CachedHash(long sizeInBytes, DateTime lastWriteTimeUtc, string contentHash)
            {
                SizeInBytes = sizeInBytes;
                LastWriteTimeUtc = lastWriteTimeUtc;
                ContentHash = contentHash;
            }
        }
    }
}
