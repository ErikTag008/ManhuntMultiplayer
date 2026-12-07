using Cysharp.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Threading;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Localization;

namespace Project.Assets._Project._Scripts.Networking
{
    // What every connection path shares: connection approval with lobby slots, the client connect wait and session tracking.
    // Subclasses pick the transport and how Host/Join reach the other side.
    public abstract class ConnectionServiceBase : IConnectionService
    {
        private const string TimeoutArgumentName = "seconds";
        private const string MapArgumentName = "map";

        protected readonly ConnectionSettings _settings;
        private readonly Action<NetworkManager.ConnectionApprovalRequest, NetworkManager.ConnectionApprovalResponse> _approvalCallback;
        // approved clients that haven't finished connecting yet still take a slot
        private readonly HashSet<ulong> _pendingClientIds = new();
        // names clients sent in their connection data, kept while they're connected
        private readonly Dictionary<ulong, string> _playerNames = new();
        // who each connected client is on the platform (GetPlayerKey), so a kick can keep them out of this hosted session
        private readonly Dictionary<ulong, string> _playerKeys = new();
        private readonly HashSet<string> _kickedPlayerKeys = new();
        private readonly Dictionary<string, object> _reasonArguments = new();

        public event Action<string> OnDisconnected;

        private NetworkManager _sessionNetworkManager;
        private NetworkManager _approvingNetworkManager;
        private int _hostedMaxPlayers;
        private bool _isLeaving;
        private bool _isJoiningOpen;
        private string _lastFailureReason;

        protected ConnectionServiceBase(ConnectionSettings settings)
        {
            _settings = settings;
            _approvalCallback = ApproveConnection;
        }

        public bool IsConnected => _sessionNetworkManager != null && _sessionNetworkManager.IsListening;
        public string LastFailureReason => _lastFailureReason;
        public int TakenSlotCount => _approvingNetworkManager != null ? CountTakenSlots() : 0;
        public virtual bool CanInviteFriends => false;
        public virtual string JoinCode => null;
        public virtual bool IsHiddenFromFriends => false;
        // a rejoin is only blocked when GetPlayerKey can name the player
        public virtual bool CanBlockRejoin => false;
        public bool IsHosting => _approvingNetworkManager != null;
        private string LogPrefix => $"[{GetType().Name}]";

        public abstract UniTask<bool> Host(LobbyConfig config, CancellationToken token);

        public abstract UniTask<bool> Join(string target, CancellationToken token);

        public virtual void UpdateHostedLobby(LobbyConfig config)
        {
            if (!IsHosting) return;
            _hostedMaxPlayers = config.MaxPlayers;
        }

        public void ToggleJoinsOpen(bool isOpen)
        {
            if (!IsHosting) return;
            _isJoiningOpen = isOpen;
        }

        public void Leave()
        {
            if (!IsConnected) return;

            _isLeaving = true;
            _sessionNetworkManager.Shutdown();
        }

        public bool TryKick(ulong clientId)
        {
            if (!IsHosting || clientId == NetworkManager.ServerClientId) return false;
            if (!IsConnectedClient(clientId)) return false;

            if (_playerKeys.TryGetValue(clientId, out var playerKey)) _kickedPlayerKeys.Add(playerKey);
            EUtils.Logger.Log($"{LogPrefix} Kicked client {clientId}.");
            _approvingNetworkManager.DisconnectClient(clientId, NetworkReasonCodec.Encode(NetworkReason.Kicked));
            return true;
        }

        public bool TryGetPlayerName(ulong clientId, out string name) => _playerNames.TryGetValue(clientId, out name);

        public virtual bool TryOpenInviteDialog() => false;

        public virtual void GetInvitableFriends(List<InvitableFriend> results) => results.Clear();

        public virtual bool TryInviteFriend(ulong friendId) => false;

        public virtual UniTask<Texture2D> LoadFriendAvatar(ulong friendId, CancellationToken token) => UniTask.FromResult<Texture2D>(null);

        protected void ClearFailure() => _lastFailureReason = null;

        // A stable id for the player behind a connecting client (Steam: their SteamId), used to keep kicked players out.
        // null when the platform can't tell players apart (local sessions), so a kick there only disconnects.
        protected virtual string GetPlayerKey(NetworkManager networkManager, ulong clientId) => null;

        protected bool Fail(string reason)
        {
            _lastFailureReason = reason;
            return false;
        }

        // Translated now, in the language chosen when the attempt failed
        protected bool Fail(LocalizedString reason) => Fail(reason.GetLocalizedString());

        protected bool Fail(LocalizedString reasonFormat, string argumentName, object argument) =>
            Fail(FormatReason(reasonFormat, argumentName, argument));

        // Shutdown() only completes on Netcode's next network update, so a Host/Join right after a failed join or Leave() waits for it
        protected async UniTask<NetworkManager> GetIdleNetworkManager(CancellationToken token)
        {
            var networkManager = NetworkManager.Singleton;
            if (networkManager == null)
            {
                EUtils.Logger.LogError($"{LogPrefix} No NetworkManager in the scene.");
                return null;
            }

            if (networkManager.ShutdownInProgress)
            {
                await UniTask.WaitWhile(() => networkManager != null && networkManager.ShutdownInProgress, cancellationToken: token);
                if (networkManager == null) return null;
            }

            if (networkManager.IsListening)
            {
                EUtils.Logger.LogWarning($"{LogPrefix} Already in a session.");
                return null;
            }

            return networkManager;
        }

        // Needs NetworkConfig.ConnectionApproval on; Netcode warns at StartHost when it's off
        protected void StartApproving(NetworkManager networkManager, int maxPlayers)
        {
            StopApproving();
            _approvingNetworkManager = networkManager;
            _hostedMaxPlayers = maxPlayers;
            _isJoiningOpen = true;
            _approvingNetworkManager.ConnectionApprovalCallback = _approvalCallback;
            _approvingNetworkManager.OnClientConnectedCallback += HandleClientSettled;
            _approvingNetworkManager.OnClientDisconnectCallback += HandleClientDisconnected;
        }

        protected void StopApproving()
        {
            if (_approvingNetworkManager != null)
            {
                if (_approvingNetworkManager.ConnectionApprovalCallback == _approvalCallback) _approvingNetworkManager.ConnectionApprovalCallback = null;
                _approvingNetworkManager.OnClientConnectedCallback -= HandleClientSettled;
                _approvingNetworkManager.OnClientDisconnectCallback -= HandleClientDisconnected;
            }
            _approvingNetworkManager = null;
            _pendingClientIds.Clear();
            _playerNames.Clear();
            _playerKeys.Clear();
            _kickedPlayerKeys.Clear();
        }

        // Starts the client on the already configured transport and waits until it connects, is rejected or times out.
        // target only goes into the log.
        protected async UniTask<bool> ConnectClient(NetworkManager networkManager, string target, CancellationToken token)
        {
            var connectResult = new UniTaskCompletionSource<bool>();
            void HandleConnected(ulong clientId)
            {
                if (clientId == networkManager.LocalClientId) connectResult.TrySetResult(true);
            }
            void HandleStopped(bool wasHost) => connectResult.TrySetResult(false);

            networkManager.OnClientConnectedCallback += HandleConnected;
            networkManager.OnClientStopped += HandleStopped;
            using var timeoutCTS = CancellationTokenSource.CreateLinkedTokenSource(token);
            try
            {
                if (!networkManager.StartClient())
                {
                    EUtils.Logger.LogError($"{LogPrefix} StartClient failed.");
                    return Fail(_settings.JoinFailedReason);
                }

                var timeout = UniTask.WaitForSeconds(_settings.ConnectTimeoutInSeconds, ignoreTimeScale: true, cancellationToken: timeoutCTS.Token)
                    .SuppressCancellationThrow();
                var (winnerIndex, isConnected, _) = await UniTask.WhenAny(connectResult.Task, timeout);

                if (winnerIndex == 0 && isConnected)
                {
                    BeginSession(networkManager);
                    return true;
                }

                if (networkManager.IsListening) networkManager.Shutdown();
                token.ThrowIfCancellationRequested();

                // a rejected approval (e.g. a full lobby) arrives as the disconnect reason
                var reason = winnerIndex == 0
                    ? GetDisconnectReason(networkManager)
                    : FormatReason(_settings.JoinTimedOutReasonFormat, TimeoutArgumentName, _settings.ConnectTimeoutInSeconds);
                EUtils.Logger.LogWarning($"{LogPrefix} Could not join {target}. {reason}");
                return Fail(reason);
            }
            finally
            {
                timeoutCTS.Cancel();
                networkManager.OnClientConnectedCallback -= HandleConnected;
                networkManager.OnClientStopped -= HandleStopped;
            }
        }

        protected void BeginSession(NetworkManager networkManager)
        {
            _sessionNetworkManager = networkManager;
            _isLeaving = false;
            _sessionNetworkManager.OnClientStopped += HandleSessionStopped;
            EUtils.Logger.Log($"{LogPrefix} Session started as {(networkManager.IsHost ? "host" : "client")} (client id {networkManager.LocalClientId}).");
        }

        // Runs once the session's NetworkManager has stopped, before OnDisconnected is raised
        protected virtual void HandleSessionEnded() { }

        private void HandleClientSettled(ulong clientId) => _pendingClientIds.Remove(clientId);

        private void HandleClientDisconnected(ulong clientId)
        {
            _pendingClientIds.Remove(clientId);
            _playerNames.Remove(clientId);
            _playerKeys.Remove(clientId);
        }

        private bool IsConnectedClient(ulong clientId)
        {
            foreach (var connectedClientId in _approvingNetworkManager.ConnectedClientsIds)
            {
                if (connectedClientId == clientId) return true;
            }

            return false;
        }

        private int CountTakenSlots()
        {
            var connectedClientIds = _approvingNetworkManager.ConnectedClientsIds;
            int pendingCount = _pendingClientIds.Count;
            foreach (var clientId in connectedClientIds)
            {
                if (_pendingClientIds.Contains(clientId)) pendingCount--;
            }

            return connectedClientIds.Count + pendingCount;
        }

        // Netcode also runs this for the host's own client during StartHost (and always approves it), so the host is let through first
        private void ApproveConnection(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            bool isHostClient = request.ClientNetworkId == NetworkManager.ServerClientId;
            var playerKey = isHostClient ? null : GetPlayerKey(_approvingNetworkManager, request.ClientNetworkId);
            bool isKicked = playerKey != null && _kickedPlayerKeys.Contains(playerKey);
            var rejection = JoinAdmission.Evaluate(isHostClient, isKicked, _isJoiningOpen, CountTakenSlots(), _hostedMaxPlayers);
            bool isApproved = rejection == JoinRejection.None;
            if (!isHostClient && isApproved) _pendingClientIds.Add(request.ClientNetworkId);
            if (isApproved && playerKey != null) _playerKeys[request.ClientNetworkId] = playerKey;
            if (isApproved && PlayerNamePayload.TryDecode(request.Payload, out var name)) _playerNames[request.ClientNetworkId] = name;

            response.Approved = isApproved;
            response.Reason = GetRejectionReason(rejection);
            response.CreatePlayerObject = false;
            response.Pending = false;
        }

        private static string GetRejectionReason(JoinRejection rejection) => rejection switch
        {
            JoinRejection.LobbyFull => NetworkReasonCodec.Encode(NetworkReason.LobbyFull),
            JoinRejection.RoundStarting => NetworkReasonCodec.Encode(NetworkReason.RoundStarting),
            JoinRejection.Kicked => NetworkReasonCodec.Encode(NetworkReason.KickedRejoin),
            _ => string.Empty
        };

        private void HandleSessionStopped(bool wasHost)
        {
            var reason = _isLeaving ? _settings.LeftReason.GetLocalizedString() : GetDisconnectReason(_sessionNetworkManager);

            _sessionNetworkManager.OnClientStopped -= HandleSessionStopped;
            _sessionNetworkManager = null;
            _isLeaving = false;
            StopApproving();
            HandleSessionEnded();

            EUtils.Logger.Log($"{LogPrefix} Session ended: {reason}");
            OnDisconnected?.Invoke(reason);
        }

        // the host sends a NetworkReason code, translated here in this player's language; other text (e.g. Netcode's own) is shown as it came
        private string GetDisconnectReason(NetworkManager networkManager)
        {
            var reason = networkManager.DisconnectReason;
            if (string.IsNullOrEmpty(reason)) return _settings.ConnectionClosedReason.GetLocalizedString();
            if (!NetworkReasonCodec.TryDecode(reason, out var networkReason, out var argument)) return reason;

            var text = _settings.GetNetworkReason(networkReason);
            return argument == null ? text.GetLocalizedString() : FormatReason(text, MapArgumentName, argument);
        }

        private string FormatReason(LocalizedString reasonFormat, string argumentName, object argument)
        {
            _reasonArguments.Clear();
            _reasonArguments[argumentName] = argument;
            return reasonFormat.GetLocalizedString(_reasonArguments);
        }
    }
}
