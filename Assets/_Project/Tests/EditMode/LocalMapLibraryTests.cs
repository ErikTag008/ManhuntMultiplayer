using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Project.Assets._Project._Scripts.Networking;
using Project.Assets._Project._Scripts.SceneFlow.Maps;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using UnityEditor;
using UnityEngine;

namespace Project.Assets._Project.Tests.EditMode
{
    public class LocalMapLibraryTests
    {
        private const string BundleText = "abc";
        private const int HashHexLength = 64;
        private const ulong WorkshopItemId = 3141592653;
        private const long WorkshopUpdated = 1764000000;

        private MapLibrarySettings _settings;
        private string _folderPath;
        // the bundle target this Editor loads, and one it doesn't
        private string _platform;
        private string _otherPlatform;

        [SetUp]
        public void SetUp()
        {
            _folderPath = Path.Combine(Path.GetTempPath(), $"{nameof(LocalMapLibraryTests)}_{Guid.NewGuid():N}");
            Directory.CreateDirectory(_folderPath);
            _settings = CreateSettings(_folderPath);
            Assert.IsTrue(_settings.TryGetBundleTarget(Application.platform, out var target), $"No bundle target covers {Application.platform}.");
            _platform = target.Name;
            _otherPlatform = _settings.BundleTargets.Find(candidate => candidate.Name != _platform).Name;
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_settings);
            if (Directory.Exists(_folderPath)) Directory.Delete(_folderPath, true);
        }

        public static MapLibrarySettings CreateSettings(string folderPath)
        {
            var settings = ScriptableObject.CreateInstance<MapLibrarySettings>();
            var serializedSettings = new SerializedObject(settings);
            serializedSettings.FindProperty("<FolderName>k__BackingField").stringValue = folderPath;
            serializedSettings.ApplyModifiedPropertiesWithoutUndo();
            return settings;
        }

        [Test]
        public void TryParseInfo_Valid()
        {
            Assert.IsTrue(LocalMapLibrary.TryParseInfo(ToJson("yard", "Yard", MapSdk.Version, Bundle(_platform, "yard.windows.mapbundle")), out var info, out string reason), reason);
            Assert.AreEqual("yard", info.Id);
            Assert.IsTrue(info.TryGetBundle(_platform, out var bundle));
            Assert.AreEqual("yard.windows.mapbundle", bundle.BundleFileName);
        }

        [Test]
        public void TryParseInfo_WrongVersion_Rejected() =>
            Assert.IsFalse(LocalMapLibrary.TryParseInfo(ToJson("yard", "Yard", MapSdk.Version + 1, Bundle(_platform, "yard.mapbundle")), out _, out _));

        [Test]
        public void TryParseInfo_BundleOutsideTheFolder_Rejected() =>
            Assert.IsFalse(LocalMapLibrary.TryParseInfo(ToJson("yard", "Yard", MapSdk.Version, Bundle(_platform, "../yard.mapbundle")), out _, out _));

        [Test]
        public void TryParseInfo_NoId_Rejected() =>
            Assert.IsFalse(LocalMapLibrary.TryParseInfo(ToJson(string.Empty, "Yard", MapSdk.Version, Bundle(_platform, "yard.mapbundle")), out _, out _));

        [Test]
        public void TryParseInfo_BrokenOrEmpty_Rejected()
        {
            Assert.IsFalse(LocalMapLibrary.TryParseInfo("{ not json", out _, out _));
            Assert.IsFalse(LocalMapLibrary.TryParseInfo(string.Empty, out _, out _));
        }

        // a sidecar from before per-platform bundles has only a single BundleFileName
        [Test]
        public void TryParseInfo_NoBundles_Rejected() =>
            Assert.IsFalse(LocalMapLibrary.TryParseInfo(
                $"{{\"Id\":\"yard\",\"DisplayName\":\"Yard\",\"SdkVersion\":{MapSdk.Version},\"BundleFileName\":\"yard.mapbundle\"}}", out _, out _));

        [Test]
        public void TryParseInfo_TwoBundlesForOnePlatform_Rejected() =>
            Assert.IsFalse(LocalMapLibrary.TryParseInfo(
                ToJson("yard", "Yard", MapSdk.Version, Bundle(_platform, "a.mapbundle"), Bundle(_platform, "b.mapbundle")), out _, out _));

        [Test]
        public void TryParseInfo_BundleWithoutPlatform_Rejected() =>
            Assert.IsFalse(LocalMapLibrary.TryParseInfo(ToJson("yard", "Yard", MapSdk.Version, Bundle(string.Empty, "yard.mapbundle")), out _, out _));

        [Test]
        public void Rescan_FindsMapAndLoadsThisPlatformsBundle()
        {
            WriteMap("yard");
            File.WriteAllText(Path.Combine(_folderPath, _settings.GetBundleFileName("yard", _otherPlatform)), "a longer other bundle");
            var library = new LocalMapLibrary(_settings, new DisabledWorkshopMapService());

            Assert.AreEqual(1, library.Maps.Count);
            var entry = library.Maps[0];
            Assert.AreEqual(HashHexLength, entry.ContentHash.Length);
            Assert.IsTrue(library.TryFind("yard", entry.ContentHash, out _));
            Assert.AreEqual(Path.Combine(_folderPath, _settings.GetBundleFileName("yard", _platform)), entry.BundlePath);
            Assert.AreEqual(Encoding.ASCII.GetByteCount(BundleText), entry.SizeInBytes);
        }

        // two maps with the same bundle files, listed in opposite order, hash the same
        [Test]
        public void Rescan_HashIgnoresListingOrder()
        {
            WriteMapInFolder(_folderPath, "yard", null, _platform, _otherPlatform);
            WriteMapInFolder(_folderPath, "dock", null, _otherPlatform, _platform);

            var library = new LocalMapLibrary(_settings, new DisabledWorkshopMapService());

            Assert.AreEqual(2, library.Maps.Count);
            Assert.AreEqual(library.Maps[0].ContentHash, library.Maps[1].ContentHash);
        }

        [Test]
        public void Rescan_OtherPlatformsBundleChanged_HashChanges()
        {
            WriteMap("yard");
            var library = new LocalMapLibrary(_settings, new DisabledWorkshopMapService());
            string oldHash = library.Maps[0].ContentHash;

            File.WriteAllText(Path.Combine(_folderPath, _settings.GetBundleFileName("yard", _otherPlatform)), "changed");
            library.Rescan();

            Assert.AreNotEqual(oldHash, library.Maps[0].ContentHash);
        }

        [Test]
        public void Rescan_NoBundleForThisPlatform_Skipped()
        {
            WriteMapInFolder(_folderPath, "yard", null, _otherPlatform);

            Assert.AreEqual(0, new LocalMapLibrary(_settings, new DisabledWorkshopMapService()).Maps.Count);
        }

        [Test]
        public void Rescan_OtherPlatformsBundleMissing_Skipped()
        {
            WriteMap("yard");
            File.Delete(Path.Combine(_folderPath, _settings.GetBundleFileName("yard", _otherPlatform)));

            Assert.AreEqual(0, new LocalMapLibrary(_settings, new DisabledWorkshopMapService()).Maps.Count);
        }

        [Test]
        public void TryFind_DifferentHash_NotFoundButContained()
        {
            WriteMap("yard");
            var library = new LocalMapLibrary(_settings, new DisabledWorkshopMapService());

            Assert.IsFalse(library.TryFind("yard", "0000", out _));
            Assert.IsTrue(library.Contains("yard"));
        }

        [Test]
        public void Rescan_SkipsMissingBundleAndWrongVersion()
        {
            File.WriteAllText(Path.Combine(_folderPath, _settings.GetInfoFileName("ghost")), ToJson("ghost", "Ghost", MapSdk.Version, Bundle(_platform, "ghost.mapbundle")));
            File.WriteAllText(Path.Combine(_folderPath, _settings.GetInfoFileName("old")), ToJson("old", "Old", MapSdk.Version + 1, Bundle(_platform, "old.mapbundle")));
            File.WriteAllText(Path.Combine(_folderPath, "old.mapbundle"), BundleText);
            WriteMap("yard");

            var library = new LocalMapLibrary(_settings, new DisabledWorkshopMapService());

            Assert.AreEqual(1, library.Maps.Count);
            Assert.AreEqual("yard", library.Maps[0].Id);
        }

        [Test]
        public void Rescan_PicksUpNewMaps()
        {
            var library = new LocalMapLibrary(_settings, new DisabledWorkshopMapService());
            Assert.AreEqual(0, library.Maps.Count);

            WriteMap("yard");
            library.Rescan();

            Assert.AreEqual(1, library.Maps.Count);
        }

        [Test]
        public void NoFolder_Empty()
        {
            Directory.Delete(_folderPath, true);

            Assert.AreEqual(0, new LocalMapLibrary(_settings, new DisabledWorkshopMapService()).Maps.Count);
        }

        [Test]
        public void Rescan_PreviewNextToTheMap_Found()
        {
            WriteMap("yard", "yard.preview.png");
            File.WriteAllText(Path.Combine(_folderPath, "yard.preview.png"), "png");

            var library = new LocalMapLibrary(_settings, new DisabledWorkshopMapService());

            Assert.AreEqual(Path.Combine(_folderPath, "yard.preview.png"), library.Maps[0].PreviewPath);
        }

        [TestCase(null)]
        [TestCase("missing.png")]
        [TestCase("yard.preview.gif")]
        [TestCase("../yard.preview.png")]
        public void Rescan_NoOrUnusablePreview_MapStillListedWithoutOne(string previewFileName)
        {
            WriteMap("yard", previewFileName);
            File.WriteAllText(Path.Combine(_folderPath, "yard.preview.gif"), "gif");

            var library = new LocalMapLibrary(_settings, new DisabledWorkshopMapService());

            Assert.AreEqual(1, library.Maps.Count);
            Assert.IsNull(library.Maps[0].PreviewPath);
        }

        [Test]
        public void Rescan_PreviewTooLarge_MapStillListedWithoutOne()
        {
            WriteMap("yard", "yard.preview.png");
            File.WriteAllBytes(Path.Combine(_folderPath, "yard.preview.png"), new byte[_settings.MaxPreviewSizeInBytes + 1]);

            var library = new LocalMapLibrary(_settings, new DisabledWorkshopMapService());

            Assert.IsNull(library.Maps[0].PreviewPath);
        }

        [Test]
        public void Rescan_WorkshopFolder_MapCarriesItsItem()
        {
            string itemFolder = CreateWorkshopFolder();
            WriteMapInFolder(itemFolder, "dock");
            var workshop = new FakeWorkshopMapService(new WorkshopMapFolder(WorkshopItemId, itemFolder, WorkshopUpdated));

            var library = new LocalMapLibrary(_settings, workshop);

            Assert.AreEqual(1, library.Maps.Count);
            Assert.IsTrue(library.Maps[0].IsWorkshop);
            Assert.AreEqual(WorkshopItemId, library.Maps[0].WorkshopItemId);
            Assert.AreEqual(WorkshopUpdated, library.Maps[0].WorkshopUpdatedUnixSeconds);
            Assert.AreEqual(Path.Combine(itemFolder, _settings.GetBundleFileName("dock", _platform)), library.Maps[0].BundlePath);
        }

        [Test]
        public void Rescan_SameIdInLibraryAndWorkshop_LibraryCopyWins()
        {
            WriteMap("dock");
            string itemFolder = CreateWorkshopFolder();
            WriteMapInFolder(itemFolder, "dock");
            var workshop = new FakeWorkshopMapService(new WorkshopMapFolder(WorkshopItemId, itemFolder, WorkshopUpdated));

            var library = new LocalMapLibrary(_settings, workshop);

            Assert.AreEqual(1, library.Maps.Count);
            Assert.IsFalse(library.Maps[0].IsWorkshop);
        }

        [Test]
        public void Rescan_WorkshopFolderGone_Skipped()
        {
            WriteMap("yard");
            string missingFolder = Path.Combine(_folderPath, "missing-item");
            var workshop = new FakeWorkshopMapService(new WorkshopMapFolder(WorkshopItemId, missingFolder, WorkshopUpdated));

            var library = new LocalMapLibrary(_settings, workshop);

            Assert.AreEqual(1, library.Maps.Count);
            Assert.AreEqual("yard", library.Maps[0].Id);
        }

        [Test]
        public void Rescan_LibraryAndWorkshopMaps_SortedById()
        {
            WriteMap("yard");
            string itemFolder = CreateWorkshopFolder();
            WriteMapInFolder(itemFolder, "dock");
            var workshop = new FakeWorkshopMapService(new WorkshopMapFolder(WorkshopItemId, itemFolder, WorkshopUpdated));

            var library = new LocalMapLibrary(_settings, workshop);

            Assert.AreEqual("dock", library.Maps[0].Id);
            Assert.AreEqual("yard", library.Maps[1].Id);
        }

        [Test]
        public void TryGetBundleTarget_PlayersMapToTheirPlatform()
        {
            Assert.IsTrue(_settings.TryGetBundleTarget(RuntimePlatform.WindowsPlayer, out var windows));
            Assert.IsTrue(_settings.TryGetBundleTarget(RuntimePlatform.LinuxPlayer, out var linux));
            Assert.AreNotEqual(windows.Name, linux.Name);
            Assert.IsFalse(_settings.TryGetBundleTarget(RuntimePlatform.IPhonePlayer, out _));
        }

        // inside the test folder, so TearDown removes it too
        private string CreateWorkshopFolder()
        {
            string itemFolder = Path.Combine(_folderPath, "workshop", WorkshopItemId.ToString());
            Directory.CreateDirectory(itemFolder);
            return itemFolder;
        }

        private void WriteMap(string id, string previewFileName = null) => WriteMapInFolder(_folderPath, id, previewFileName, _platform, _otherPlatform);

        private void WriteMapInFolder(string folderPath, string id, string previewFileName = null) =>
            WriteMapInFolder(folderPath, id, previewFileName, _platform, _otherPlatform);

        // writes one bundle per platform, listed in the given order
        private void WriteMapInFolder(string folderPath, string id, string previewFileName, params string[] platforms)
        {
            var bundles = new MapPlatformBundle[platforms.Length];
            for (int i = 0; i < platforms.Length; i++)
            {
                bundles[i] = Bundle(platforms[i], _settings.GetBundleFileName(id, platforms[i]));
                File.WriteAllText(Path.Combine(folderPath, bundles[i].BundleFileName), BundleText);
            }

            File.WriteAllText(Path.Combine(folderPath, _settings.GetInfoFileName(id)), ToJson(id, id, MapSdk.Version, previewFileName, bundles));
        }

        private static MapPlatformBundle Bundle(string platform, string bundleFileName) => new() { Platform = platform, BundleFileName = bundleFileName };

        private static string ToJson(string id, string displayName, int sdkVersion, params MapPlatformBundle[] bundles) =>
            ToJson(id, displayName, sdkVersion, null, bundles);

        private static string ToJson(string id, string displayName, int sdkVersion, string previewFileName, params MapPlatformBundle[] bundles) =>
            JsonUtility.ToJson(new MapBundleInfo
            {
                Id = id,
                DisplayName = displayName,
                SdkVersion = sdkVersion,
                Bundles = new List<MapPlatformBundle>(bundles),
                PreviewFileName = previewFileName
            });

        private class FakeWorkshopMapService : IWorkshopMapService
        {
            private readonly WorkshopMapFolder[] _installedMaps;

            public event Action OnInstalledMapsChanged { add { } remove { } }

            public FakeWorkshopMapService(params WorkshopMapFolder[] installedMaps) => _installedMaps = installedMaps;

            public bool IsAvailable => true;
            public IReadOnlyList<WorkshopMapFolder> InstalledMaps => _installedMaps;

            public UniTask RefreshSubscribed(CancellationToken token) => UniTask.CompletedTask;

            public UniTask<bool> Download(ulong itemId, Action<float> onProgress, CancellationToken token) => UniTask.FromResult(false);
        }
    }
}
