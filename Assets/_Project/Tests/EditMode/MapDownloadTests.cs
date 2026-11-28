using NUnit.Framework;
using Project.Assets._Project._Scripts.Networking;
using Project.Assets._Project._Scripts.Player;
using Project.Assets._Project._Scripts.SceneFlow;
using Project.Assets._Project._Scripts.SceneFlow.Maps;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Project.Assets._Project.Tests.EditMode
{
    public class MapDownloadTests
    {
        private const ulong HostId = 0;
        private const ulong ClientA = 1;
        private const ulong ClientB = 2;
        private const ulong DockItemId = 42;
        private const long HostVersion = 1764000000;
        private const int BuiltInIndex = 0;
        private const int DockIndex = 1;
        private const int PierIndex = 2;

        private readonly List<UnityEngine.Object> _created = new();
        private readonly List<int> _tiedMapBuffer = new();
        private static readonly MapListing DockListing = MapListing.Bundle("dock", "Dock", "abcd", DockItemId, HostVersion);
        private static readonly ulong[] Clients = { HostId, ClientA, ClientB };

        private MapDownloadDirectory _directory;
        private MapAvailability _availability;
        private SessionMapCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            // a folder that doesn't exist, so the real library never leaks into the tests
            string folderPath = Path.Combine(Path.GetTempPath(), $"{nameof(MapDownloadTests)}_{Guid.NewGuid():N}");
            var settings = LocalMapLibraryTests.CreateSettings(folderPath);
            var gameScenes = ScriptableObject.CreateInstance<GameScenes>();
            _created.Add(settings);
            _created.Add(gameScenes);

            _catalog = new SessionMapCatalog(gameScenes, new LocalMapLibrary(settings, new DisabledWorkshopMapService()));
            _catalog.SetRemoteListings(new List<MapListing>
            {
                MapListing.BuiltIn(0, "Default"),
                DockListing,
                MapListing.Bundle("pier", "Pier", "ef01", 43, HostVersion)
            });
            _directory = new MapDownloadDirectory();
            _availability = new MapAvailability(_catalog, _directory);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var created in _created)
            {
                if (created != null) UnityEngine.Object.DestroyImmediate(created);
            }

            _created.Clear();
        }

        private static LocalMapEntry WorkshopEntry(ulong itemId, long updatedUnixSeconds) =>
            new("dock", "Dock", "dock.mapbundle", "other", 1, null, itemId, updatedUnixSeconds);

        private static MapDownloadState State(ulong clientId, int mapIndex, MapDownloadStatus status, int percent = 0) =>
            new(clientId, mapIndex, status, percent);

        private static PlayerSession Session(ulong clientId, int mapVote) => new() { ClientId = clientId, MapVote = mapVote };

        // everyone has every map but ClientA, who is missing the two bundle maps
        private void ReportClientAMissingBundles()
        {
            _availability.SetMissingMaps(HostId, Array.Empty<int>());
            _availability.SetMissingMaps(ClientA, new[] { DockIndex, PierIndex });
            _availability.SetMissingMaps(ClientB, Array.Empty<int>());
        }

        [Test]
        public void Plan_MissingWorkshopMap_Downloads() =>
            Assert.AreEqual(MapDownloadPlan.Download, MapDownloadRules.Plan(DockListing, false, new List<LocalMapEntry>()));

        [Test]
        public void Plan_MapAlreadyHere_DoesNothing() =>
            Assert.AreEqual(MapDownloadPlan.None, MapDownloadRules.Plan(DockListing, true, new List<LocalMapEntry>()));

        [Test]
        public void Plan_BuiltInOrHandPlacedMap_DoesNothing()
        {
            var noMaps = new List<LocalMapEntry>();

            Assert.AreEqual(MapDownloadPlan.None, MapDownloadRules.Plan(MapListing.BuiltIn(0, "Default"), false, noMaps));
            Assert.AreEqual(MapDownloadPlan.None, MapDownloadRules.Plan(MapListing.Bundle("dock", "Dock", "abcd"), false, noMaps));
        }

        [Test]
        public void Plan_NewerLocalCopyOfTheItem_HostOlder()
        {
            var localMaps = new List<LocalMapEntry> { WorkshopEntry(DockItemId, HostVersion + 1) };
            Assert.AreEqual(MapDownloadPlan.HostOlder, MapDownloadRules.Plan(DockListing, false, localMaps));
        }

        [Test]
        public void Plan_OlderLocalCopyOrOtherItem_Downloads()
        {
            Assert.AreEqual(MapDownloadPlan.Download, MapDownloadRules.Plan(DockListing, false, new List<LocalMapEntry> { WorkshopEntry(DockItemId, HostVersion - 1) }));
            Assert.AreEqual(MapDownloadPlan.Download, MapDownloadRules.Plan(DockListing, false, new List<LocalMapEntry> { WorkshopEntry(DockItemId + 1, HostVersion + 1) }));
        }

        [Test]
        public void Plan_HostVersionUnknown_NeverHostOlder()
        {
            var unknownVersion = MapListing.Bundle("dock", "Dock", "abcd", DockItemId, 0);
            var localMaps = new List<LocalMapEntry> { WorkshopEntry(DockItemId, HostVersion) };

            Assert.AreEqual(MapDownloadPlan.Download, MapDownloadRules.Plan(unknownVersion, false, localMaps));
        }

        [Test]
        public void GetResult_SameCopyAfterwards_Done()
        {
            Assert.AreEqual(MapDownloadStatus.Done, MapDownloadRules.GetResult(true, true, HostVersion, HostVersion));
            Assert.AreEqual(MapDownloadStatus.Done, MapDownloadRules.GetResult(false, true, 0, HostVersion));
        }

        [Test]
        public void GetResult_DownloadedNewerVersion_HostOlder() =>
            Assert.AreEqual(MapDownloadStatus.HostOlder, MapDownloadRules.GetResult(true, false, HostVersion + 1, HostVersion));

        [Test]
        public void GetResult_StillDifferentOrNotDownloaded_Failed()
        {
            Assert.AreEqual(MapDownloadStatus.Failed, MapDownloadRules.GetResult(true, false, HostVersion, HostVersion));
            Assert.AreEqual(MapDownloadStatus.Failed, MapDownloadRules.GetResult(false, false, HostVersion + 1, HostVersion));
        }

        [Test]
        public void TryGetWorkshopUpdate_FindsTheItemsVersion()
        {
            var localMaps = new List<LocalMapEntry> { WorkshopEntry(DockItemId, HostVersion) };

            Assert.IsTrue(MapDownloadRules.TryGetWorkshopUpdate(localMaps, DockItemId, out long updated));
            Assert.AreEqual(HostVersion, updated);
            Assert.IsFalse(MapDownloadRules.TryGetWorkshopUpdate(localMaps, DockItemId + 1, out _));
        }

        [Test]
        public void Directory_CountDownloading_LowestPercentOfDownloadersOnly()
        {
            _directory.SetStates(new[]
            {
                State(ClientA, DockIndex, MapDownloadStatus.Downloading, 70),
                State(ClientB, DockIndex, MapDownloadStatus.Downloading, 30),
                State(HostId, DockIndex, MapDownloadStatus.Done, MapDownloadState.MaxPercent),
                State(ClientB, PierIndex, MapDownloadStatus.Downloading, 10)
            });

            Assert.AreEqual(2, _directory.CountDownloading(DockIndex, out int lowestPercent));
            Assert.AreEqual(30, lowestPercent);
            Assert.AreEqual(1, _directory.CountOthersDownloading(DockIndex, ClientB, out int othersLowestPercent));
            Assert.AreEqual(70, othersLowestPercent);
            Assert.AreEqual(0, _directory.CountDownloading(BuiltInIndex, out int noneLowestPercent));
            Assert.AreEqual(0, noneLowestPercent);
        }

        [Test]
        public void Directory_TryGetState_ByClientAndMap()
        {
            _directory.SetStates(new[] { State(ClientA, DockIndex, MapDownloadStatus.Failed) });

            Assert.IsTrue(_directory.TryGetState(ClientA, DockIndex, out var state));
            Assert.AreEqual(MapDownloadStatus.Failed, state.Status);
            Assert.IsFalse(_directory.TryGetState(ClientB, DockIndex, out _));
            Assert.IsFalse(_directory.IsDownloading(ClientA, DockIndex));
        }

        [Test]
        public void Directory_Clear_NotifiesOnlyWhenSomethingWasThere()
        {
            int changeCount = 0;
            _directory.OnChanged += () => changeCount++;

            _directory.Clear();
            _directory.SetStates(new[] { State(ClientA, DockIndex, MapDownloadStatus.Downloading) });
            _directory.Clear();

            Assert.AreEqual(2, changeCount);
            Assert.AreEqual(0, _directory.States.Count);
        }

        [Test]
        public void Availability_DownloadingClient_PlayableOnlyLeniently()
        {
            ReportClientAMissingBundles();
            _directory.SetStates(new[] { State(ClientA, DockIndex, MapDownloadStatus.Downloading, 50) });

            Assert.IsFalse(_availability.IsPlayableByAll(DockIndex, Clients));
            Assert.IsTrue(_availability.IsPlayableOrDownloadingByAll(DockIndex, Clients));
            Assert.IsTrue(_availability.IsDownloadingByAny(DockIndex, Clients));
            Assert.IsFalse(_availability.IsPlayableOrDownloadingByAll(PierIndex, Clients));
        }

        [Test]
        public void Availability_FailedOrHostOlder_NotPlayable()
        {
            ReportClientAMissingBundles();
            _directory.SetStates(new[]
            {
                State(ClientA, DockIndex, MapDownloadStatus.Failed),
                State(ClientA, PierIndex, MapDownloadStatus.HostOlder)
            });

            Assert.IsFalse(_availability.IsPlayableOrDownloadingByAll(DockIndex, Clients));
            Assert.IsFalse(_availability.IsPlayableOrDownloadingByAll(PierIndex, Clients));
            Assert.IsFalse(_availability.IsDownloadingByAny(DockIndex, Clients));
        }

        [Test]
        public void Availability_BuiltInAlwaysPlayable()
        {
            Assert.IsTrue(_availability.IsPlayableByAll(BuiltInIndex, Clients));
            Assert.IsTrue(_availability.IsPlayableOrDownloadingByAll(BuiltInIndex, Clients));
        }

        [Test]
        public void Availability_UnreportedClientDownloading_LenientlyPlayable()
        {
            _availability.SetMissingMaps(HostId, Array.Empty<int>());
            _directory.SetStates(new[] { State(ClientA, DockIndex, MapDownloadStatus.Downloading) });
            var clients = new[] { HostId, ClientA };

            Assert.IsFalse(_availability.IsPlayableByAll(DockIndex, clients));
            Assert.IsTrue(_availability.IsPlayableOrDownloadingByAll(DockIndex, clients));
        }

        [Test]
        public void Availability_DownloadsOfClientsNotListed_Ignored()
        {
            _directory.SetStates(new[] { State(ClientB, DockIndex, MapDownloadStatus.Downloading) });
            Assert.IsFalse(_availability.IsDownloadingByAny(DockIndex, new[] { HostId, ClientA }));
        }

        [Test]
        public void Fallback_StrictPick_SkipsTheMapNotEveryoneGot()
        {
            ReportClientAMissingBundles();
            _availability.SetMissingMaps(ClientA, new[] { DockIndex });
            _directory.SetStates(new[] { State(ClientA, DockIndex, MapDownloadStatus.Failed) });
            var sessions = new List<PlayerSession> { Session(HostId, DockIndex), Session(ClientA, DockIndex), Session(ClientB, PierIndex) };

            int pick = MapVoteTally.PickMap(sessions, _catalog.MapCount, DockIndex, mapIndex => _availability.IsPlayableByAll(mapIndex, Clients), _ => 0, _tiedMapBuffer);

            Assert.AreEqual(PierIndex, pick);
        }

        [Test]
        public void Fallback_NoOtherVotesAndHostMapMissing_FirstPlayableMap()
        {
            ReportClientAMissingBundles();
            var sessions = new List<PlayerSession> { Session(HostId, DockIndex), Session(ClientA, DockIndex) };

            int pick = MapVoteTally.PickMap(sessions, _catalog.MapCount, PierIndex, mapIndex => _availability.IsPlayableByAll(mapIndex, Clients), _ => 0, _tiedMapBuffer);

            Assert.AreEqual(BuiltInIndex, pick);
        }

        [Test]
        public void Catalog_RefreshWhileMirroring_StillNotifies()
        {
            bool hasChanged = false;
            _catalog.OnChanged += () => hasChanged = true;

            _catalog.RefreshLocalListings();

            Assert.IsTrue(hasChanged);
            Assert.IsTrue(_catalog.IsMirroringRemote);
            Assert.AreEqual(3, _catalog.MapCount);
        }
    }
}
