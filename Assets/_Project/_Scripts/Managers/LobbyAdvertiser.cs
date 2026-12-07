using Cysharp.Threading.Tasks;
using KBCore.Refs;
using Project.Assets._Project._Scripts.Networking;
using Project.Assets._Project._Scripts.SceneFlow.Maps;
using Reflex.Attributes;
using System.Threading;
using Unity.Netcode;
using UnityEngine;

namespace Project.Assets._Project._Scripts.Managers
{
    // Server only: keeps this session's advert in the lobby directory up to date and closes joins while the next round starts.
    // Private lobbies are never listed
    public class LobbyAdvertiser : NetworkBehaviour
    {
        [Inject] private readonly ILobbyDirectory _lobbyDirectory;
        [Inject] private readonly IConnectionService _connectionService;
        [Inject] private readonly ActiveLobbyConfig _activeLobbyConfig;
        [Inject] private readonly SessionMapCatalog _mapCatalog;
        [Inject] private readonly ConnectionSettings _connectionSettings;
        [SerializeField, Self] private GameStateMachine _gameStateMachine;

        private readonly LobbyListing _listing = new();
        private CancellationTokenSource _advertCTS;
        private bool _isAdvertising;

        private void OnValidate() => this.ValidateRefs();

        // GameManager injects GameSystems in its own OnNetworkSpawn, so the injected services are only certain to be set here
        protected override void OnNetworkPostSpawn()
        {
            if (!IsServer) return;

            _gameStateMachine.OnStateChanged += HandleStateChanged;
            _connectionService.ToggleJoinsOpen(RoundProgress.AcceptsJoins(_gameStateMachine.CurrentState));
            StartAdvertising();
        }

        // browsers see a round start or end, and the voted map once it's picked, right away instead of on the next heartbeat
        private void HandleStateChanged(GameState previous, GameState current)
        {
            _connectionService.ToggleJoinsOpen(RoundProgress.AcceptsJoins(current));
            if (_isAdvertising) RefreshAdvert();
        }

        private void StartAdvertising()
        {
            StopAdvertising();
            _isAdvertising = true;
            _advertCTS = new();
            AdvertLoop(_advertCTS.Token).Forget();
        }

        private void StopAdvertising()
        {
            _advertCTS?.Cancel();
            _advertCTS?.Dispose();
            _advertCTS = null;
            if (!_isAdvertising) return;

            _isAdvertising = false;
            _lobbyDirectory.Unpublish();
        }

        // real time: browsers judge staleness by the wall clock, whatever the time scale is
        private async UniTaskVoid AdvertLoop(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                RefreshAdvert();
                await UniTask.WaitForSeconds(_connectionSettings.AdvertHeartbeatInSeconds, ignoreTimeScale: true, cancellationToken: token);
            }
        }

        // checked every heartbeat, so a lobby turned private later is taken down too
        private void RefreshAdvert()
        {
            var config = _activeLobbyConfig.Config;
            if (config.Visibility == LobbyVisibility.Private)
            {
                _lobbyDirectory.Unpublish();
                return;
            }

            _listing.Name = config.Name.ToString();
            _listing.HostName = SystemInfo.deviceName;
            bool isInProgress = RoundProgress.IsInProgress(_gameStateMachine.CurrentState);
            var advertisedMap = GetAdvertisedMap(config, isInProgress);
            _listing.MapName = _mapCatalog.GetDisplayName(advertisedMap);
            _listing.MapKey = LobbyMapKey.From(advertisedMap);
            _listing.PlayerCount = NetworkManager.ConnectedClientsIds.Count;
            _listing.MaxPlayers = config.MaxPlayers;
            _listing.IsInProgress = isInProgress;
            _listing.Visibility = config.Visibility;
            _listing.Region = _connectionSettings.LocalRegionLabel;
            _listing.PingInMilliseconds = LobbyListing.UnknownPing;
            _listing.Address = _connectionSettings.Address;
            _listing.Port = _connectionSettings.Port;
            _lobbyDirectory.Publish(_listing);
        }

        // in the lobby the vote is still open, so the host's map stands; during a round it's the map being played.
        // Assigning teams comes just before the vote's pick, so there the selection may be empty or last round's until loading starts
        private MapListing GetAdvertisedMap(LobbyConfig config, bool isInProgress)
        {
            var playedMap = _mapCatalog.SelectedMap;
            bool hasPlayedMap = playedMap.IsBundle || !playedMap.DisplayName.IsEmpty;
            return isInProgress && hasPlayedMap ? playedMap : _mapCatalog.GetListing(config.MapIndex);
        }

        public override void OnNetworkDespawn()
        {
            _gameStateMachine.OnStateChanged -= HandleStateChanged;
            StopAdvertising();
        }

        public override void OnDestroy()
        {
            StopAdvertising();
            base.OnDestroy();
        }
    }
}
