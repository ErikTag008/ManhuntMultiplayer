using KBCore.Refs;
using Project.Assets._Project._Scripts.Cosmetics;
using Project.Assets._Project._Scripts.Languages;
using Project.Assets._Project._Scripts.Networking;
using Project.Assets._Project._Scripts.Player;
using Project.Assets._Project._Scripts.SceneFlow;
using Project.Assets._Project._Scripts.SceneFlow.Maps;
using Project.Assets._Project._Scripts.UI;
using Project.Assets._Project._Scripts.UI.HUD;
using Reflex.Attributes;
using Reflex.Extensions;
using Reflex.Injectors;
using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.SceneManagement;

namespace Project.Assets._Project._Scripts.Managers
{
    public class GameManager : NetworkBehaviour
    {
        [Inject] private readonly SceneLifecycleManager _sceneLifecycleManager;
        [Inject] private readonly IUIManager _uiManager;
        [Inject] private readonly ITeamAssignmentService _teamAssignmentService;
        [Inject] private readonly GameLobbySettings _gameLobbySettings;
        [Inject] private readonly GameScenes _gameScenes;
        [Inject] private readonly ActiveLobbyConfig _activeLobbyConfig;
        [Inject] private readonly IMapCatalog _mapCatalog;
        [Inject] private readonly IConnectionService _connectionService;
        [Inject] private readonly LobbyMenuState _lobbyMenuState;
        [Inject] private readonly CosmeticProfileService _cosmeticProfile;
        [Inject] private readonly PointRewards _pointRewards;
        [Inject] private readonly MapDownloadDirectory _mapDownloadDirectory;
        [Inject] private readonly LanguageService _languageService;
        [SerializeField, Self] private PlayerRegistry _playerRegistry;
        [SerializeField, Self] private GameStateMachine _gameStateMachine;
        [SerializeField] private LocalizedString _initializingLobbyText = new("UI_Lobby", "Lobby.Status.Initializing");
        // {required} is the minimum number of players
        [SerializeField] private LocalizedString _waitingForPlayersFormat = new("UI_Lobby", "Lobby.Status.WaitingForPlayers");
        [SerializeField] private LocalizedString _gameStartingText = new("UI_Lobby", "Lobby.Status.GameStarting");
        [SerializeField] private LocalizedString _assigningTeamsText = new("UI_Lobby", "Lobby.Status.AssigningTeams");
        // {count} is how many players are still downloading, {map} the map's name
        [SerializeField] private LocalizedString _downloadingMapFormat = new("UI_Lobby", "Lobby.Status.DownloadingMap");
        // {map} is the map that couldn't be downloaded, {fallbackMap} the map played instead
        [SerializeField] private LocalizedString _downloadFallbackFormat = new("UI_Lobby", "Lobby.Status.DownloadFallback");
        [SerializeField] private LocalizedString _catchersWinTitle = new("UI_HUD", "Results.CatchersWin");
        [SerializeField] private LocalizedString _runnersWinTitle = new("UI_HUD", "Results.RunnersWin");
        [SerializeField] private LocalizedString _practiceOverTitle = new("UI_HUD", "Results.PracticeOver");
        [SerializeField] private LocalizedString _localWinSubtitle = new("UI_HUD", "Results.LocalWin");
        [SerializeField] private LocalizedString _localLossSubtitle = new("UI_HUD", "Results.LocalLoss");
        // the local player's team on the gameplay HUD
        [SerializeField] private LocalizedString _catcherTeamName = new("UI_HUD", "Team.Catcher");
        [SerializeField] private LocalizedString _runnerTeamName = new("UI_HUD", "Team.Runner");
        [SerializeField] private LocalizedString _noTeamName = new("UI_HUD", "Team.None");
        // {joined}, {max} and {ready} player counts
        [SerializeField] private LocalizedString _playerCountFormat = new("UI_Lobby", "Lobby.PlayerCount");
        // {count} is how many names {names} lists
        [SerializeField] private LocalizedString _nextCatchersFormat = new("UI_Lobby", "Lobby.NextCatchers");
        [SerializeField] private LocalizedString _nextCatchersSeparator = new("UI_Lobby", "Lobby.NameSeparator");
        // {names} are the leaders, {value} their stat
        [SerializeField] private LocalizedString _mostCatchesFormat = new("UI_HUD", "Results.MostCatches");
        [SerializeField] private LocalizedString _mostRescuesFormat = new("UI_HUD", "Results.MostRescues");
        [SerializeField] private LocalizedString _mostStationsFormat = new("UI_HUD", "Results.MostStations");
        [SerializeField] private LocalizedString _longestChaseFormat = new("UI_HUD", "Results.LongestChase");
        [SerializeField] private LocalizedString _highlightNamesSeparator = new("UI_HUD", "Results.NameSeparator");
        // {total}, {base} round, {winBonus}, {catches}, {rescues}, {stations}, {chase} longest chase
        [SerializeField] private LocalizedString _roundPointsFormat = new("UI_HUD", "Results.RoundPoints");

        private readonly List<PlayerSession> _sessionBuffer = new();
        private readonly List<PlayerSession> _nextCatcherBuffer = new();
        private readonly List<string> _nextCatcherNameBuffer = new();
        private readonly List<PlayerSession> _highlightLeaderBuffer = new();
        private readonly List<string> _highlightNameBuffer = new();
        private readonly List<string> _highlightLineBuffer = new();
        private readonly Dictionary<string, object> _textArguments = new();
        // its own arguments: a language change can re-render the lobby status while its format waits for the new table
        private readonly Dictionary<string, object> _lobbyStatusArguments = new();
        // new for every session, because round numbers start over with a new host
        private RoundPointsLedger _pointsLedger = new();

        private void OnValidate() => this.ValidateRefs();

        private void Start()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode loadSceneMode) => _sceneLifecycleManager.InitializeScene(GetSceneType(scene));

        private void OnSceneUnloaded(Scene scene) => _sceneLifecycleManager.ClearScene(GetSceneType(scene));

        // Any scene that isn't the menu or lobby is a map, so maps don't need to be listed here
        private SceneType GetSceneType(Scene scene)
        {
            if (scene.name == _gameScenes.LobbySceneName) return SceneType.Lobby;
            if (scene.name == _gameScenes.MainMenuSceneName) return SceneType.MainMenu;
            return SceneType.Gameplay;
        }

        public override void OnNetworkSpawn()
        {
            // GameSystems' own scene may be DontDestroyOnLoad (no Reflex container) or a scene about to be replaced,
            // so every [Inject] dependency on GameSystems must stay project-scoped
            GameObjectInjector.InjectObject(gameObject, SceneManager.GetActiveScene().GetSceneContainer());
            EUtils.Logger.LogColorized($"[GameManager] Called OnNetworkSpawn for Client {NetworkManager.Singleton.LocalClientId}...", "yellow");
            EUtils.Logger.LogColorized($"[GameManager] IsHost = {IsHost}...", "yellow");
            EUtils.Logger.LogColorized($"[GameManager] IsClient = {IsClient}...", "yellow");
            _pointsLedger = new();
            // project-scoped events outlive this object, so every one is dropped again in OnNetworkDespawn
            _uiManager.OnRequestLobbyUIInitialization += HandleLobbyUIInitialization;
            _uiManager.OnRequestGameUIInitialization += HandleGameUIInitialization;
            _uiManager.OnRequestGameStart += HandleGameStartRequest;
            _lobbyMenuState.OnLobbyConfigChangeRequested += HandleLobbyConfigChangeRequested;
            SubscribeToServerChanges();
            EUtils.Logger.Log($"Spawn: State={_gameStateMachine.CurrentState}, PlayerCount={_playerRegistry.PlayerCount}");
            if (!IsServer) return;

            _gameStateMachine.StartGameLoop();
            EUtils.Logger.Log("[GameManager] Triggered Game Loop in State Machine");
        }

        private void HandleGameUIInitialization()
        {
            EUtils.Logger.LogColorized($"[GameManager] Initializing Game UI for Client {NetworkManager.Singleton.LocalClientId}...", "yellow");
            EUtils.Logger.LogColorized($"[GameManager] IsHost = {IsHost}...", "yellow");
            EUtils.Logger.LogColorized($"[GameManager] IsClient = {IsClient}...", "yellow");
            ShowPlayerTeam();
        }

        private void ShowPlayerTeam()
        {
            var teamName = GetPlayerTeam(NetworkManager.LocalClientId) switch
            {
                Team.Catcher => _catcherTeamName,
                Team.Runner => _runnerTeamName,
                _ => _noTeamName
            };
            _uiManager.ChangePlayerTeamText(teamName.GetLocalizedString());
        }

        private Team GetPlayerTeam(ulong clientId)
        {
            // a player who joins mid-round reaches the map before their session does, and sits the round out without a team anyway
            return _playerRegistry.TryGetSession(clientId, out var session) ? session.Team : Team.None;
        }

        private void HandleLobbyUIInitialization()
        {
            EUtils.Logger.LogColorized($"[GameManager] Initializing Lobby UI for Client {NetworkManager.Singleton.LocalClientId}...", "yellow");
            EUtils.Logger.LogColorized($"[GameManager] IsHost = {IsHost}...", "yellow");
            EUtils.Logger.LogColorized($"[GameManager] IsClient = {IsClient}...", "yellow");

            RefreshLobbyUI();
        }

        private void HandleGameStartRequest()
        {
            if (!IsHost) return;
            _gameStateMachine.RequestGameStart();
        }

        // Host only: the lobby can still change the config until the countdown starts; the next round reads it
        private void HandleLobbyConfigChangeRequested(LobbyConfig config)
        {
            if (!IsHost || !IsLobbyConfigEditable(_gameStateMachine.CurrentState)) return;
            if (config.MapIndex < 0 || config.MapIndex >= _mapCatalog.MapCount) return;
            if (!Enum.IsDefined(typeof(GameMode), config.Mode)) return;
            if (config.MaxPlayers < Mathf.Max(NetworkManager.ConnectedClientsIds.Count, _connectionService.TakenSlotCount)) return;

            _activeLobbyConfig.Set(config);
            _connectionService.UpdateHostedLobby(config);
        }

        private static bool IsLobbyConfigEditable(GameState state) => state == GameState.Lobby || state == GameState.WaitingForPlayers;

        public override void OnNetworkDespawn()
        {
            UnsubscribeFromUI();
            UnsubscribeFromServerChanges();
            _lobbyMenuState.ToggleCanEditLobbySettings(false);
            if (IsServer)
            {
                _gameStateMachine.StopGameLoop();
            }
        }

        // the lobby UI is new on every lobby load, so it is filled from the current state
        private void RefreshLobbyUI()
        {
            EmptyLobbyUI();
            OnStateChanged(_gameStateMachine.CurrentState, _gameStateMachine.CurrentState);
            ShowPlayerCount();
        }

        // Kept for the whole spawn, so state changes (e.g. the results) reach every instance whichever scene is open
        private void SubscribeToServerChanges()
        {
            UnsubscribeFromServerChanges();
            _gameStateMachine.OnStateChanged += OnStateChanged;
            _gameStateMachine.OnLastRoundResultChanged += HandleLastRoundResultChanged;
            _playerRegistry.OnSessionsChanged += HandleSessionsChanged;
            _activeLobbyConfig.OnChanged += HandleLobbyConfigChanged;
            _gameStateMachine.OnMapDownloadWaitChanged += ShowMapDownloadStatus;
            _mapDownloadDirectory.OnChanged += ShowMapDownloadStatus;
            _languageService.OnLanguageChanged += HandleLanguageChanged;
        }

        private void UnsubscribeFromUI()
        {
            if (_uiManager != null)
            {
                _uiManager.OnRequestLobbyUIInitialization -= HandleLobbyUIInitialization;
                _uiManager.OnRequestGameUIInitialization -= HandleGameUIInitialization;
                _uiManager.OnRequestGameStart -= HandleGameStartRequest;
            }
            if (_lobbyMenuState != null) _lobbyMenuState.OnLobbyConfigChangeRequested -= HandleLobbyConfigChangeRequested;
        }

        private void UnsubscribeFromServerChanges()
        {
            _gameStateMachine.OnStateChanged -= OnStateChanged;
            _gameStateMachine.OnLastRoundResultChanged -= HandleLastRoundResultChanged;
            _playerRegistry.OnSessionsChanged -= HandleSessionsChanged;
            if (_activeLobbyConfig != null) _activeLobbyConfig.OnChanged -= HandleLobbyConfigChanged;
            _gameStateMachine.OnMapDownloadWaitChanged -= ShowMapDownloadStatus;
            if (_mapDownloadDirectory != null) _mapDownloadDirectory.OnChanged -= ShowMapDownloadStatus;
            if (_languageService != null) _languageService.OnLanguageChanged -= HandleLanguageChanged;
        }

        private void EmptyLobbyUI()
        {
            _uiManager.ChangeLobbyStatusText("");
            _uiManager.ChangeJoinedPlayerAmount("");
            _uiManager.ChangeCountdownText("");
            _uiManager.ChangeNextCatchersText("");
        }

        private void HandleLobbyConfigChanged(LobbyConfig _) => ShowPlayerCount();

        // the same paths as a state change, so only the texts the current state shows are written again
        private void HandleLanguageChanged()
        {
            var state = _gameStateMachine.CurrentState;
            OnStateChanged(state, state);
            ShowPlayerCount();
            ShowPlayerTeam();
        }

        // the stats can arrive after the results state on a client, so the highlights and points follow them
        private void HandleSessionsChanged()
        {
            ShowPlayerCount();
            if (_gameStateMachine.CurrentState != GameState.Results || _gameStateMachine.LastRoundResult == RoundResult.None) return;

            ShowRoundHighlights();
            AwardRoundPoints();
        }

        private void ShowPlayerCount()
        {
            RefreshStartAvailability();
            var state = _gameStateMachine.CurrentState;
            if (state == GameState.Lobby || state == GameState.WaitingForPlayers || state == GameState.Countdown || state == GameState.WaitingForMapDownload)
            {
                _playerRegistry.CopySessionsTo(_sessionBuffer);
                _textArguments.Clear();
                _textArguments["joined"] = _sessionBuffer.Count;
                _textArguments["max"] = _activeLobbyConfig.Config.MaxPlayers;
                _textArguments["ready"] = LobbyReadiness.CountReady(_sessionBuffer);
                _uiManager.ChangeJoinedPlayerAmount(_playerCountFormat.GetLocalizedString(_textArguments));
                ShowNextCatchers();
            }
        }

        // every instance works this out from the synced sessions, the same way the server picks at round start
        private void ShowNextCatchers()
        {
            CatcherQueue.CopyNextCatchers(_sessionBuffer, _gameLobbySettings.GetCatcherCount(_sessionBuffer.Count), _nextCatcherBuffer);
            if (_nextCatcherBuffer.Count == 0)
            {
                _uiManager.ChangeNextCatchersText("");
                return;
            }

            _nextCatcherNameBuffer.Clear();
            foreach (var session in _nextCatcherBuffer) _nextCatcherNameBuffer.Add(session.DisplayName.ToString());
            _textArguments.Clear();
            _textArguments["count"] = _nextCatcherNameBuffer.Count;
            _textArguments["names"] = string.Join(_nextCatchersSeparator.GetLocalizedString(), _nextCatcherNameBuffer);
            _uiManager.ChangeNextCatchersText(_nextCatchersFormat.GetLocalizedString(_textArguments));
        }

        // Host only: the countdown starts by itself, and the start button skips the rest of it; other players never see it
        private void RefreshStartAvailability()
        {
            _uiManager.ChangeStartGameButtonVisibility(IsHost);
            _lobbyMenuState.ToggleCanEditLobbySettings(IsHost && IsLobbyConfigEditable(_gameStateMachine.CurrentState));
            if (!IsHost)
            {
                _uiManager.ChangeStartGameButtonAvailability(false);
                return;
            }

            _playerRegistry.CopySessionsTo(_sessionBuffer);
            bool canStart = _gameStateMachine.CurrentState == GameState.Countdown && LobbyReadiness.CanStart(_sessionBuffer, _gameLobbySettings.MinRequiredPlayers);
            _uiManager.ChangeStartGameButtonAvailability(canStart);
        }

        private void OnStateChanged(GameState previous, GameState current)
        {
            RefreshStartAvailability();
            switch (current)
            {
                case GameState.Lobby:
                    _uiManager.ChangeLobbyStatusText(_initializingLobbyText.GetLocalizedString());
                    break;
                case GameState.WaitingForPlayers:
                    _lobbyStatusArguments.Clear();
                    _lobbyStatusArguments["required"] = _gameLobbySettings.MinRequiredPlayers;
                    _uiManager.ChangeLobbyStatusText(_waitingForPlayersFormat.GetLocalizedString(_lobbyStatusArguments));
                    break;
                case GameState.Countdown:
                    _uiManager.ChangeLobbyStatusText(_gameStartingText.GetLocalizedString());
                    break;
                case GameState.WaitingForMapDownload:
                    ShowMapDownloadStatus();
                    break;
                case GameState.AssigningTeams:
                    _uiManager.ChangeLobbyStatusText(_assigningTeamsText.GetLocalizedString());
                    break;
                case GameState.Results:
                    ShowResultsIfReady();
                    break;
            }
        }

        // the state, the waited-for map and the downloads are synced separately, so any of them can arrive first on a client
        private void ShowMapDownloadStatus()
        {
            if (_gameStateMachine.CurrentState != GameState.WaitingForMapDownload) return;

            int mapIndex = _gameStateMachine.DownloadWaitMapIndex;
            if (mapIndex == GameStateMachine.NoMap) return;

            _lobbyStatusArguments.Clear();
            _lobbyStatusArguments["map"] = _mapCatalog.GetMapDisplayName(mapIndex);
            int fallbackMapIndex = _gameStateMachine.DownloadFallbackMapIndex;
            if (fallbackMapIndex != GameStateMachine.NoMap)
            {
                _lobbyStatusArguments["fallbackMap"] = _mapCatalog.GetMapDisplayName(fallbackMapIndex);
                _uiManager.ChangeLobbyStatusText(_downloadFallbackFormat.GetLocalizedString(_lobbyStatusArguments));
                return;
            }

            _lobbyStatusArguments["count"] = _mapDownloadDirectory.CountDownloading(mapIndex, out _);
            _uiManager.ChangeLobbyStatusText(_downloadingMapFormat.GetLocalizedString(_lobbyStatusArguments));
        }

        // The state and the result are separate NetworkVariables, so either can arrive first on a client
        private void HandleLastRoundResultChanged(RoundResult result)
        {
            if (_gameStateMachine.CurrentState == GameState.Results) ShowResultsIfReady();
        }

        private void ShowResultsIfReady()
        {
            var result = _gameStateMachine.LastRoundResult;
            if (result == RoundResult.None) return;

            var localTeam = GetPlayerTeam(NetworkManager.LocalClientId);
            _uiManager.ShowResults(GetResultTitle(result), GetLocalResultSubtitle(localTeam, GetWinningTeam(result)));
            ShowRoundHighlights();
            AwardRoundPoints();
        }

        private string GetResultTitle(RoundResult result) => result switch
        {
            RoundResult.CatchersWin => _catchersWinTitle.GetLocalizedString(),
            RoundResult.RunnersWin => _runnersWinTitle.GetLocalizedString(),
            _ => _practiceOverTitle.GetLocalizedString()
        };

        // a practice round has no winning team
        private static Team GetWinningTeam(RoundResult result) => result switch
        {
            RoundResult.CatchersWin => Team.Catcher,
            RoundResult.RunnersWin => Team.Runner,
            _ => Team.None
        };

        // Every instance pays its own local player into the local save. Called again whenever the result or the stats
        // arrive; the ledger pays only what this round still owes, so its total is paid once whatever the order.
        private void AwardRoundPoints()
        {
            var result = _gameStateMachine.LastRoundResult;
            if (result == RoundResult.None) return;

            bool hasSession = _playerRegistry.TryGetSession(NetworkManager.LocalClientId, out var session);
            // practice pays nothing, so a lone player can't farm points
            bool hasPlayed = hasSession && session.Team != Team.None && result != RoundResult.PracticeOver;
            var points = PointsCalculator.Calculate(_pointRewards, hasPlayed, hasPlayed && session.Team == GetWinningTeam(result),
                session.Catches, session.Rescues, session.StationsCompleted, session.LongestChaseInSeconds);

            int owed = _pointsLedger.TakeOwed(_gameStateMachine.RoundNumber, points.Total);
            if (owed > 0) _cosmeticProfile.AddPoints(owed);

            if (!hasPlayed)
            {
                _uiManager.ShowRoundPoints(string.Empty);
                return;
            }

            // stats that went back down (the next round's reset arriving first) don't change what is shown
            if (points.Total != _pointsLedger.AwardedPoints) return;
            _textArguments.Clear();
            _textArguments["total"] = points.Total;
            _textArguments["base"] = points.Base;
            _textArguments["winBonus"] = points.WinBonus;
            _textArguments["catches"] = points.Catches;
            _textArguments["rescues"] = points.Rescues;
            _textArguments["stations"] = points.Stations;
            _textArguments["chase"] = points.Chase;
            _uiManager.ShowRoundPoints(_roundPointsFormat.GetLocalizedString(_textArguments));
        }

        private void ShowRoundHighlights()
        {
            _playerRegistry.CopySessionsTo(_sessionBuffer);
            _highlightLineBuffer.Clear();
            AddHighlight(_mostCatchesFormat, session => session.Catches);
            AddHighlight(_mostRescuesFormat, session => session.Rescues);
            AddHighlight(_mostStationsFormat, session => session.StationsCompleted);
            AddHighlight(_longestChaseFormat, session => session.LongestChaseInSeconds);
            _uiManager.ShowRoundHighlights(string.Join(Environment.NewLine, _highlightLineBuffer));
        }

        private void AddHighlight(LocalizedString format, Func<PlayerSession, float> getValue)
        {
            float bestValue = RoundHighlights.CopyLeaders(_sessionBuffer, getValue, _highlightLeaderBuffer);
            if (_highlightLeaderBuffer.Count == 0) return;

            _highlightNameBuffer.Clear();
            foreach (var session in _highlightLeaderBuffer) _highlightNameBuffer.Add(session.DisplayName.ToString());
            _textArguments.Clear();
            _textArguments["names"] = string.Join(_highlightNamesSeparator.GetLocalizedString(), _highlightNameBuffer);
            _textArguments["value"] = bestValue;
            _highlightLineBuffer.Add(format.GetLocalizedString(_textArguments));
        }

        private string GetLocalResultSubtitle(Team localTeam, Team winningTeam)
        {
            if (localTeam == Team.None || winningTeam == Team.None) return string.Empty;
            return localTeam == winningTeam ? _localWinSubtitle.GetLocalizedString() : _localLossSubtitle.GetLocalizedString();
        }

        public override void OnDestroy()
        {
            base.OnDestroy();
            UnsubscribeFromUI();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
        }

    }

    public enum GameState
    {
        Lobby = 1 << 0,
        WaitingForPlayers = 1<<1,
        Countdown = 1<<2,
        AssigningTeams = 1<<3,
        LoadingGameplay = 1 << 4,
        WaitForRunnerHide = 1 << 5,
        Playing = 1 << 6,
        DeterminingWinner = 1 << 7,
        Results = 1 << 8,
        // after the countdown, while players download the picked Workshop map; teams aren't assigned yet
        WaitingForMapDownload = 1 << 9
    }
}
