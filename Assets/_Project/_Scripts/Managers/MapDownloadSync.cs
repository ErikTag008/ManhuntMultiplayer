using Cysharp.Threading.Tasks;
using Project.Assets._Project._Scripts.Networking;
using Project.Assets._Project._Scripts.SceneFlow.Maps;
using Reflex.Attributes;
using System;
using System.Collections.Generic;
using System.Threading;
using Unity.Netcode;
using UnityEngine;

namespace Project.Assets._Project._Scripts.Managers
{
    // Clients download the session's Workshop maps they have no copy of, one at a time in the background, and report how it goes.
    // The server keeps every client's download state and syncs it to every instance's MapDownloadDirectory, so the lobby can show
    // the progress and a round can wait for a map that is still coming in. Sits on GameSystems next to MapListSync.
    public class MapDownloadSync : NetworkBehaviour
    {
        [Inject] private readonly SessionMapCatalog _mapCatalog;
        [Inject] private readonly LocalMapLibrary _mapLibrary;
        [Inject] private readonly IWorkshopMapService _workshopMapService;
        [Inject] private readonly MapDownloadDirectory _downloadDirectory;
        // a download's progress is only sent once it moved this many whole percent
        [SerializeField, Range(1, MapDownloadState.MaxPercent)] private int _progressReportStepInPercent = 1;

        private readonly NetworkList<MapDownloadState> _states = new();
        private readonly List<MapDownloadState> _stateBuffer = new();
        // Client only: the listings already queued this session, so a failed map isn't tried again until the host's copy changes
        private readonly List<MapListing> _queuedListings = new();
        private readonly Queue<(int mapIndex, MapListing listing)> _downloadQueue = new();
        private CancellationTokenSource _downloadCTS;
        private bool _isDownloading;
        private int _reportedPercent;

        // GameManager injects GameSystems in its own OnNetworkSpawn, so the injected services are only certain to be set here
        protected override void OnNetworkPostSpawn()
        {
            if (IsServer)
            {
                _states.Clear();
                NetworkManager.OnClientDisconnectCallback += HandleClientDisconnected;
                PushStates();
                return;
            }

            _states.OnListChanged += HandleStatesChanged;
            PushStates();
            _downloadCTS = new();
            _mapCatalog.OnChanged += HandleMapCatalogChanged;
            QueueMissingMaps();
        }

        private void HandleStatesChanged(NetworkListEvent<MapDownloadState> _) => PushStates();

        private void PushStates()
        {
            _stateBuffer.Clear();
            foreach (var state in _states) _stateBuffer.Add(state);
            _downloadDirectory.SetStates(_stateBuffer);
        }

        // the server's list arrives after the spawn, and a finished download rescans the library
        private void HandleMapCatalogChanged() => QueueMissingMaps();

        // Client only
        private void QueueMissingMaps()
        {
            if (!_mapCatalog.IsMirroringRemote) return;

            for (int mapIndex = 0; mapIndex < _mapCatalog.MapCount; mapIndex++)
            {
                var listing = _mapCatalog.GetListing(mapIndex);
                if (_queuedListings.Contains(listing)) continue;

                var plan = MapDownloadRules.Plan(listing, _mapCatalog.HasLocalCopy(mapIndex), _mapLibrary.Maps);
                if (plan == MapDownloadPlan.None) continue;

                _queuedListings.Add(listing);
                if (plan == MapDownloadPlan.HostOlder)
                {
                    EUtils.Logger.LogWarning($"[MapDownloadSync] The host has an older version of {listing.DisplayName} than this player; it isn't downloaded.");
                    ReportDownloadServerRpc(mapIndex, 0, MapDownloadStatus.HostOlder);
                    continue;
                }

                _downloadQueue.Enqueue((mapIndex, listing));
                // a queued map counts as coming in, so it can be voted for before its turn
                ReportDownloadServerRpc(mapIndex, 0, MapDownloadStatus.Downloading);
            }

            if (!_isDownloading && _downloadQueue.Count > 0) DownloadQueued(_downloadCTS.Token).Forget();
        }

        private async UniTaskVoid DownloadQueued(CancellationToken token)
        {
            _isDownloading = true;
            while (_downloadQueue.Count > 0 && !token.IsCancellationRequested)
            {
                var (mapIndex, listing) = _downloadQueue.Dequeue();
                // a changed listing is queued again under its new value
                if (!_mapCatalog.GetListing(mapIndex).Equals(listing)) continue;

                // anything a download throws only fails that map, so a round never waits on it and the queue goes on
                try
                {
                    if (await DownloadMap(mapIndex, listing, token).SuppressCancellationThrow()) return;
                }
                catch (Exception e)
                {
                    EUtils.Logger.LogError($"[MapDownloadSync] Workshop map {listing.DisplayName} ({listing.WorkshopItemId}) failed: {e}");
                    if (IsSpawned) ReportDownloadServerRpc(mapIndex, _reportedPercent, MapDownloadStatus.Failed);
                }
            }

            _isDownloading = false;
        }

        private async UniTask DownloadMap(int mapIndex, MapListing listing, CancellationToken token)
        {
            EUtils.Logger.Log($"[MapDownloadSync] Downloading Workshop map {listing.DisplayName} ({listing.WorkshopItemId}).");
            _reportedPercent = 0;
            ReportDownloadServerRpc(mapIndex, _reportedPercent, MapDownloadStatus.Downloading);
            bool isDownloaded = await TryDownload(mapIndex, listing.WorkshopItemId, token);
            token.ThrowIfCancellationRequested();

            // the new copy joins the library; the catalog change re-reports the missing maps before the result goes out
            _mapCatalog.RefreshLocalListings();
            MapDownloadRules.TryGetWorkshopUpdate(_mapLibrary.Maps, listing.WorkshopItemId, out long downloadedUpdatedUnixSeconds);
            var status = MapDownloadRules.GetResult(isDownloaded, _mapCatalog.HasLocalCopy(mapIndex), downloadedUpdatedUnixSeconds, listing.WorkshopUpdatedUnixSeconds);
            if (status != MapDownloadStatus.Done) EUtils.Logger.LogWarning($"[MapDownloadSync] Workshop map {listing.DisplayName} ({listing.WorkshopItemId}) ended as {status}.");

            ReportDownloadServerRpc(mapIndex, status == MapDownloadStatus.Done ? MapDownloadState.MaxPercent : _reportedPercent, status);
        }

        // a Steam failure only fails this map, so the queue goes on with the next one
        private async UniTask<bool> TryDownload(int mapIndex, ulong itemId, CancellationToken token)
        {
            try
            {
                return await _workshopMapService.Download(itemId, progress => ReportProgress(mapIndex, progress), token);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                EUtils.Logger.LogWarning($"[MapDownloadSync] Workshop map {itemId} failed to download: {e.Message}");
                return false;
            }
        }

        private void ReportProgress(int mapIndex, float progress)
        {
            if (!IsSpawned) return;

            int percent = Mathf.Clamp(Mathf.FloorToInt(progress * MapDownloadState.MaxPercent), 0, MapDownloadState.MaxPercent);
            if (percent < _reportedPercent + _progressReportStepInPercent) return;

            _reportedPercent = percent;
            ReportDownloadServerRpc(mapIndex, percent, MapDownloadStatus.Downloading);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void ReportDownloadServerRpc(int mapIndex, int percent, MapDownloadStatus status, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            // the host plays its own maps, and a client that already left has nothing to report
            if (clientId == NetworkManager.ServerClientId || !NetworkManager.ConnectedClients.ContainsKey(clientId)) return;
            if (mapIndex < 0 || mapIndex >= _mapCatalog.MapCount || !_mapCatalog.GetListing(mapIndex).IsWorkshop) return;
            if (!Enum.IsDefined(typeof(MapDownloadStatus), status)) return;

            SetState(new MapDownloadState(clientId, mapIndex, status, Mathf.Clamp(percent, 0, MapDownloadState.MaxPercent)));
        }

        // Server only
        private void SetState(MapDownloadState state)
        {
            for (int i = 0; i < _states.Count; i++)
            {
                var current = _states[i];
                if (current.ClientId != state.ClientId || current.MapIndex != state.MapIndex) continue;
                if (current.Equals(state)) return;

                _states[i] = state;
                PushStates();
                return;
            }

            _states.Add(state);
            PushStates();
        }

        // Server only
        private void HandleClientDisconnected(ulong clientId)
        {
            bool hasRemoved = false;
            for (int i = _states.Count - 1; i >= 0; i--)
            {
                if (_states[i].ClientId != clientId) continue;

                _states.RemoveAt(i);
                hasRemoved = true;
            }

            if (hasRemoved) PushStates();
        }

        private void StopDownloads()
        {
            _downloadCTS?.Cancel();
            _downloadCTS?.Dispose();
            _downloadCTS = null;
            _downloadQueue.Clear();
            _queuedListings.Clear();
            _isDownloading = false;
        }

        public override void OnNetworkDespawn()
        {
            _states.OnListChanged -= HandleStatesChanged;
            if (_mapCatalog != null) _mapCatalog.OnChanged -= HandleMapCatalogChanged;
            if (NetworkManager != null) NetworkManager.OnClientDisconnectCallback -= HandleClientDisconnected;
            StopDownloads();
            // the next session starts without this one's downloads
            _downloadDirectory?.Clear();
        }

        public override void OnDestroy()
        {
            StopDownloads();
            base.OnDestroy();
        }
    }
}
