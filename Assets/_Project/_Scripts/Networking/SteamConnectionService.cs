using Cysharp.Threading.Tasks;
using Steamworks;
using Steamworks.Data;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Localization;

namespace Project.Assets._Project._Scripts.Networking
{
    // Hosting creates a Steam lobby and a relay socket; joining enters the lobby and connects to its host's SteamId.
    // Friends join through the overlay invite or "Join Game", which SteamPlatform reports.
    public class SteamConnectionService : ConnectionServiceBase
    {
        // Steam avatars are RGBA, one byte per channel
        private const int SteamAvatarBytesPerPixel = 4;
        private const string LobbyIdArgumentName = "lobbyId";

        private readonly SteamPlatform _steamPlatform;

        public SteamConnectionService(ConnectionSettings settings, SteamPlatform steamPlatform) : base(settings)
        {
            _steamPlatform = steamPlatform;
        }

        public override bool CanInviteFriends => _steamPlatform.IsReady && _steamPlatform.CurrentLobby.HasValue && IsConnected;
        public override string JoinCode => CanInviteFriends ? SteamLobbyId.FormatCode(_steamPlatform.CurrentLobby.Value.Id.Value) : null;
        public override bool IsHiddenFromFriends => _steamPlatform.IsReady && SteamClient.State == FriendState.Invisible;
        public override bool CanBlockRejoin => true;

        public override async UniTask<bool> Host(LobbyConfig config, CancellationToken token)
        {
            ClearFailure();
            if (!_steamPlatform.IsReady) return Fail(_steamPlatform.FailureReason ?? _settings.SteamNotRunningReason.GetLocalizedString());

            var networkManager = await GetIdleNetworkManager(token);
            if (networkManager == null) return Fail(_settings.HostFailedReason);

            var createdLobby = await SteamMatchmaking.CreateLobbyAsync(config.MaxPlayers);
            if (!createdLobby.HasValue)
            {
                EUtils.Logger.LogError("[SteamConnectionService] Could not create the Steam lobby.");
                return Fail(_settings.HostFailedReason);
            }

            _steamPlatform.SetCurrentLobby(createdLobby);
            if (token.IsCancellationRequested || networkManager == null)
            {
                LeaveLobby();
                token.ThrowIfCancellationRequested();
                return Fail(_settings.HostFailedReason);
            }

            var lobby = createdLobby.Value;
            lobby.SetData(SteamLobbyData.HostSteamIdKey, SteamLobbyId.Format(_steamPlatform.LocalSteamId));
            lobby.SetData(SteamLobbyData.VersionKey, Application.version);
            lobby.SetData(SteamLobbyData.InProgressKey, SteamLobbyData.FalseValue);
            lobby.SetData(SteamLobbyData.GameKey, _settings.SteamLobbyGameId);
            lobby.SetData(SteamLobbyData.HostNameKey, _steamPlatform.LocalName);
            lobby.SetData(SteamLobbyData.CountryKey, SteamUtils.IpCountry ?? string.Empty);
            ApplyLobbyData(lobby, config);
            // nobody may enter until the relay socket is listening
            lobby.SetJoinable(false);

            UseSteamTransport(networkManager);
            StartApproving(networkManager, config.MaxPlayers);
            bool isHosting = false;
            try
            {
                isHosting = networkManager.StartHost();
            }
            finally
            {
                if (!isHosting)
                {
                    StopApproving();
                    LeaveLobby();
                    EUtils.Logger.LogError("[SteamConnectionService] StartHost failed.");
                }
            }
            if (!isHosting) return Fail(_settings.HostFailedReason);

            ApplyLobbyVisibility(lobby, config.Visibility);
            lobby.SetJoinable(true);
            BeginSession(networkManager);
            return true;
        }

        public override async UniTask<bool> Join(string target, CancellationToken token)
        {
            ClearFailure();
            if (!_steamPlatform.IsReady) return Fail(_steamPlatform.FailureReason ?? _settings.SteamNotRunningReason.GetLocalizedString());
            if (!SteamLobbyId.TryParse(target, out var lobbyId)) return Fail(_settings.InvalidLobbyIdReasonFormat, LobbyIdArgumentName, target);

            var networkManager = await GetIdleNetworkManager(token);
            if (networkManager == null) return Fail(_settings.JoinFailedReason);

            var lobby = new Lobby(lobbyId);
            var enterResult = await lobby.Join();
            if (enterResult != RoomEnter.Success)
            {
                EUtils.Logger.LogWarning($"[SteamConnectionService] Could not enter lobby {lobbyId}: {enterResult}");
                return Fail(GetRoomEnterReason(enterResult));
            }

            _steamPlatform.SetCurrentLobby(lobby);
            bool isJoined = false;
            try
            {
                token.ThrowIfCancellationRequested();
                ulong hostSteamId = GetHostSteamId(lobby);
                if (networkManager == null || hostSteamId == 0) return Fail(_settings.JoinFailedReason);

                UseSteamTransport(networkManager).SetHostSteamId(hostSteamId);
                isJoined = await ConnectClient(networkManager, SteamLobbyId.Format(lobbyId), token);
                return isJoined;
            }
            finally
            {
                if (!isJoined) LeaveLobby();
            }
        }

        public override void UpdateHostedLobby(LobbyConfig config)
        {
            base.UpdateHostedLobby(config);
            var lobby = _steamPlatform.CurrentLobby;
            if (!IsHosting || !lobby.HasValue || !_steamPlatform.IsReady) return;

            ApplyLobbyData(lobby.Value, config);
            ApplyLobbyVisibility(lobby.Value, config.Visibility);
        }

        public override bool TryOpenInviteDialog()
        {
            if (!CanInviteFriends || !SteamUtils.IsOverlayEnabled) return false;

            SteamFriends.OpenGameInviteOverlay(_steamPlatform.CurrentLobby.Value.Id);
            return true;
        }

        public override void GetInvitableFriends(List<InvitableFriend> results)
        {
            results.Clear();
            if (!CanInviteFriends) return;

            var lobby = _steamPlatform.CurrentLobby.Value;
            foreach (var friend in SteamFriends.GetFriends())
            {
                if (!friend.IsOnline || IsLobbyMember(lobby, friend.Id)) continue;
                results.Add(new InvitableFriend(friend.Id.Value, friend.Name, friend.IsPlayingThisGame));
            }

            results.Sort(InvitableFriend.CompareForInvite);
        }

        // a Steam chat invite: accepting it reaches SteamPlatform as a lobby join request, the same as an overlay invite
        public override bool TryInviteFriend(ulong friendId) => CanInviteFriends && _steamPlatform.CurrentLobby.Value.InviteFriend(friendId);

        public override async UniTask<Texture2D> LoadFriendAvatar(ulong friendId, CancellationToken token)
        {
            if (!_steamPlatform.IsReady) return null;

            var image = await SteamFriends.GetMediumAvatarAsync(friendId).AsUniTask();
            // textures are made on the main thread only
            await UniTask.SwitchToMainThread(token);
            return image.HasValue ? CreateAvatarTexture(image.Value) : null;
        }

        // Steam images are RGBA rows from the top; Unity textures start at the bottom row
        private static Texture2D CreateAvatarTexture(Steamworks.Data.Image image)
        {
            int width = (int)image.Width;
            int height = (int)image.Height;
            int rowLength = width * SteamAvatarBytesPerPixel;
            if (width <= 0 || height <= 0 || image.Data == null || image.Data.Length < rowLength * height) return null;

            var flipped = new byte[rowLength * height];
            for (int row = 0; row < height; row++)
            {
                Buffer.BlockCopy(image.Data, row * rowLength, flipped, (height - 1 - row) * rowLength, rowLength);
            }

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.LoadRawTextureData(flipped);
            texture.Apply(false, true);
            return texture;
        }

        protected override string GetPlayerKey(NetworkManager networkManager, ulong clientId)
        {
            if (!networkManager.TryGetComponent(out SteamRelayTransport transport)) return null;

            ulong transportClientId = networkManager.GetTransportIdFromClientId(clientId);
            return transport.TryGetSteamId(transportClientId, out ulong steamId) ? SteamLobbyId.Format(steamId) : null;
        }

        // Clients leave the lobby too once the host is gone, so a later invite doesn't find them still inside
        protected override void HandleSessionEnded() => LeaveLobby();

        private static void ApplyLobbyData(Lobby lobby, LobbyConfig config)
        {
            lobby.MaxMembers = config.MaxPlayers;
            lobby.SetData(SteamLobbyData.NameKey, config.Name.ToString());
            lobby.SetData(SteamLobbyData.MapIndexKey, config.MapIndex.ToString(CultureInfo.InvariantCulture));
            lobby.SetData(SteamLobbyData.ModeKey, config.Mode.ToString());
            lobby.SetData(SteamLobbyData.VisibilityKey, config.Visibility.ToString());
        }

        // private lobbies are never returned by searches; only invites get in
        private static void ApplyLobbyVisibility(Lobby lobby, LobbyVisibility visibility)
        {
            switch (visibility)
            {
                case LobbyVisibility.Public:
                    lobby.SetPublic();
                    break;
                case LobbyVisibility.FriendsOnly:
                    lobby.SetFriendsOnly();
                    break;
                default:
                    lobby.SetPrivate();
                    break;
            }
        }

        // The NetworkManager's own transport stays as it is in the scene; the Steam one is added next to it at runtime
        private SteamRelayTransport UseSteamTransport(NetworkManager networkManager)
        {
            if (!networkManager.TryGetComponent(out SteamRelayTransport transport)) transport = networkManager.gameObject.AddComponent<SteamRelayTransport>();

            networkManager.NetworkConfig.NetworkTransport = transport;
            networkManager.NetworkConfig.ConnectionData = PlayerNamePayload.Encode(_steamPlatform.LocalName);
            return transport;
        }

        // the host writes its id into the lobby; the owner can change hands when the host leaves first
        private static ulong GetHostSteamId(Lobby lobby) =>
            SteamLobbyId.TryParse(lobby.GetData(SteamLobbyData.HostSteamIdKey), out var hostSteamId) ? hostSteamId : lobby.Owner.Id.Value;

        private static bool IsLobbyMember(Lobby lobby, SteamId steamId)
        {
            foreach (var member in lobby.Members)
            {
                if (member.Id == steamId) return true;
            }

            return false;
        }

        private LocalizedString GetRoomEnterReason(RoomEnter result) => result switch
        {
            RoomEnter.DoesntExist => _settings.LobbyNotFoundReason,
            RoomEnter.Full => _settings.SteamLobbyFullReason,
            RoomEnter.NotAllowed or RoomEnter.Banned => _settings.JoinDeniedReason,
            _ => _settings.JoinFailedReason
        };

        private void LeaveLobby()
        {
            var lobby = _steamPlatform.CurrentLobby;
            if (!lobby.HasValue) return;

            if (_steamPlatform.IsReady) lobby.Value.Leave();
            _steamPlatform.SetCurrentLobby(null);
        }
    }
}
