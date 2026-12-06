using Alchemy.Inspector;
using Cysharp.Threading.Tasks;
using Project.Assets._Project._Scripts.Networking;
using Project.Assets._Project._Scripts.SceneFlow;
using Project.Assets._Project._Scripts.SceneFlow.Maps;
using Project.Assets._Project._Scripts.UI;
using Project.Assets._Project._Scripts.UI.HUD;
using Reflex.Attributes;
using System.Collections.Generic;
using System.Threading;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Localization;

namespace Project.Assets._Project._Scripts.Managers
{
    // Hosts or joins from the main menu's requests; DevAutoConnect goes through IUIManager with the defaults
    public class MainMenuStarter : MonoBehaviour
    {
        [Inject] private readonly ServerStarterUI _serverStarterUI;
        [Inject] private readonly MainMenuState _mainMenuState;
        [Inject] private readonly SceneLifecycleManager _sceneLifecycleManager;
        [Inject] private readonly IUIManager _uiManager;
        [Inject] private readonly IConnectionService _connectionService;
        [Inject] private readonly ConnectionSettings _connectionSettings;
        [Inject] private readonly LobbyConfigData _lobbyConfigData;
        [Inject] private readonly ActiveLobbyConfig _activeLobbyConfig;
        [Inject] private readonly SessionEndHandler _sessionEndHandler;
        [Inject] private readonly SteamPlatform _steamPlatform;
        [Inject] private readonly SessionMapCatalog _mapCatalog;
        [Inject] private readonly IWorkshopMapService _workshopMapService;
        [SerializeField, AssetsOnly] private NetworkObject _gameSystemsPrefab;
        [SerializeField] private LocalizedString _hostingStatus = new("UI_Menus", "MainMenu.Status.Hosting");
        // smart string, {address} is the lobby code or address
        [SerializeField] private LocalizedString _joiningStatusFormat = new("UI_Menus", "MainMenu.Status.Joining");

        private readonly Dictionary<string, object> _statusArguments = new();

        // an invite accepted while another host or join was running; followed if that attempt fails
        private ulong _queuedLobbyId;
        // Workshop maps changed during a host or join attempt; the list catches up if that attempt fails
        private bool _hasPendingMapRescan;

        // before the host menu builds its map list in Start, so maps exported since the last visit show up
        private void Awake() => _mapCatalog.RefreshLocalListings();

        private void Start()
        {
            _sceneLifecycleManager.InitializeScene(SceneType.MainMenu);
            _serverStarterUI.ShowDisconnectReason(_sessionEndHandler.LastDisconnectReason);
            _uiManager.OnHostStart += HandleHostStart;
            _uiManager.OnClientStart += HandleClientStart;
            _mainMenuState.OnHostRequested += HandleHostRequested;
            _mainMenuState.OnJoinRequested += HandleJoinRequested;
            _steamPlatform.OnLobbyJoinRequested += HandleLobbyJoinRequested;
            _workshopMapService.OnInstalledMapsChanged += HandleInstalledMapsChanged;
            // the game was launched from a Steam invite
            if (_steamPlatform.TryTakePendingLobbyId(out var lobbyId)) HandleLobbyJoinRequested(lobbyId);
            RefreshWorkshopMaps(this.GetCancellationTokenOnDestroy()).Forget();
        }

        private void HandleHostStart() => HandleHostRequested(_lobbyConfigData.CreateDefault());

        // the dev quick join targets the local address, which means nothing to Steam
        private void HandleClientStart()
        {
            if (_connectionSettings.ResolvedMode == ConnectionMode.Steam)
            {
                EUtils.Logger.LogWarning("[MainMenuStarter] Quick join only works in Local mode.");
                return;
            }

            HandleJoinRequested(_connectionSettings.Address);
        }

        // App-lifetime token: a successful host or join replaces this scene
        private void HandleHostRequested(LobbyConfig config) => HostSession(config, Application.exitCancellationToken).Forget();

        private void HandleJoinRequested(string target) => JoinSession(target, Application.exitCancellationToken).Forget();

        // Steam overlay invite or "Join Game"; never leaves a session to follow one
        private void HandleLobbyJoinRequested(ulong lobbyId)
        {
            if (_connectionService.IsConnected)
            {
                EUtils.Logger.Log($"[MainMenuStarter] Ignored the request to join lobby {lobbyId}: already in a session.");
                return;
            }
            if (_mainMenuState.IsBusy)
            {
                EUtils.Logger.Log($"[MainMenuStarter] Queued the request to join lobby {lobbyId}: another host or join is running.");
                _queuedLobbyId = lobbyId;
                return;
            }

            HandleJoinRequested(SteamLobbyId.Format(lobbyId));
        }

        // Subscribed maps that are new or outdated are only on disk once Steam has downloaded them; each change rescans the list
        private async UniTaskVoid RefreshWorkshopMaps(CancellationToken token)
        {
            if (!_workshopMapService.IsAvailable) return;

            await _workshopMapService.RefreshSubscribed(token).SuppressCancellationThrow();
        }

        // hosting freezes the map indices, and a join takes the host's list instead
        private void HandleInstalledMapsChanged()
        {
            if (_mainMenuState.IsBusy || _connectionService.IsConnected)
            {
                _hasPendingMapRescan = true;
                return;
            }

            _hasPendingMapRescan = false;
            _mapCatalog.RefreshLocalListings();
        }

        private async UniTaskVoid HostSession(LobbyConfig config, CancellationToken token)
        {
            if (_mainMenuState.IsBusy) return;

            BeginAttempt(_hostingStatus.GetLocalizedString());
            // set before hosting, so GameSystems copies it into LobbyConfigSync when it spawns
            _activeLobbyConfig.Set(config);
            var isHosting = await _connectionService.Host(config, token);
            if (this == null) return;

            if (!isHosting)
            {
                EndFailedAttempt();
                return;
            }

            // the game loop on GameSystems loads the lobby in Single mode, which replaces this scene
            SpawnGameSystems();
        }

        private async UniTaskVoid JoinSession(string target, CancellationToken token)
        {
            if (_mainMenuState.IsBusy) return;

            var address = string.IsNullOrWhiteSpace(target) ? _connectionSettings.Address : target.Trim();
            _statusArguments["address"] = address;
            BeginAttempt(_joiningStatusFormat.GetLocalizedString(_statusArguments));
            var isJoined = await _connectionService.Join(target, token);
            if (this == null || isJoined) return;

            EndFailedAttempt();
        }

        private void BeginAttempt(string status)
        {
            _sessionEndHandler.ClearDisconnectReason();
            _serverStarterUI.ShowDisconnectReason(null);
            _mainMenuState.SetStatus(status);
            _mainMenuState.ToggleBusy(true);
        }

        private void EndFailedAttempt()
        {
            _mainMenuState.ToggleBusy(false);
            _mainMenuState.SetStatus(_connectionService.LastFailureReason);
            if (_hasPendingMapRescan) HandleInstalledMapsChanged();
            if (_queuedLobbyId == 0) return;

            ulong lobbyId = _queuedLobbyId;
            _queuedLobbyId = 0;
            HandleLobbyJoinRequested(lobbyId);
        }

        // destroyWithScene: false keeps GameSystems alive across Single-mode scene loads
        private void SpawnGameSystems()
        {
            if (!NetworkManager.Singleton.IsServer) return;
            NetworkManager.Singleton.SpawnManager.InstantiateAndSpawn(_gameSystemsPrefab, destroyWithScene: false);
        }

        private void OnDestroy()
        {
            _uiManager.OnHostStart -= HandleHostStart;
            _uiManager.OnClientStart -= HandleClientStart;
            _mainMenuState.OnHostRequested -= HandleHostRequested;
            _mainMenuState.OnJoinRequested -= HandleJoinRequested;
            _steamPlatform.OnLobbyJoinRequested -= HandleLobbyJoinRequested;
            _workshopMapService.OnInstalledMapsChanged -= HandleInstalledMapsChanged;
        }
    }
}
