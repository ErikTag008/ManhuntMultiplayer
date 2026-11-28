using KBCore.Refs;
using Project.Assets._Project._Scripts.Input;
using Project.Assets._Project._Scripts.Networking;
using Project.Assets._Project._Scripts.Player.Abilities;
using Project.Assets._Project._Scripts.SceneFlow.Maps;
using Project.Assets._Project._Scripts.UI.HUD;
using Reflex.Attributes;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Project.Assets._Project._Scripts.Player
{
    // Owner: in the lobby, opens the menu, fills it with the abilities, the maps and their votes and this player's picks, and sends
    // picks, map votes and ready toggles. Server: accepts them only while the player has no team yet, which is only the case in the lobby.
    // The owner also reports which of the session's maps it has no copy of, so the server never picks one that would drop it.
    // Map labels show the Workshop downloads every instance gets synced (MapDownloadDirectory), updated without rebuilding the cards.
    [RequireComponent(typeof(PlayerTeam), typeof(InputReader))]
    public class PlayerLobbyChoices : NetworkBehaviour
    {
        [Inject] private readonly LobbyMenuState _lobbyMenuState;
        [Inject] private readonly AbilityCatalog _catalog;
        [Inject] private readonly PlayerSessionDirectory _sessionDirectory;
        [Inject] private readonly IPlayerRegistry _playerRegistry;
        [Inject] private readonly SessionMapCatalog _mapCatalog;
        [Inject] private readonly MapAvailability _mapAvailability;
        [Inject] private readonly MapDownloadDirectory _downloadDirectory;
        [SerializeField, Self] private PlayerTeam _team;
        [SerializeField, Self] private InputReader _inputReader;
        // {0} is the map's name; the status goes on its own line so the vote card never cuts it off
        [SerializeField] private string _notInstalledMapFormat = "{0}\n(not installed)";
        [SerializeField] private string _notEveryoneHasMapFormat = "{0}\n(not everyone has it)";
        // {1} is the percent downloaded
        [SerializeField] private string _downloadingMapFormat = "{0}\n(downloading {1}%)";
        [SerializeField] private string _downloadFailedMapFormat = "{0}\n(download failed)";
        [SerializeField] private string _hostOlderMapFormat = "{0}\n(host has an older version)";
        // {1} is how many other players are downloading the map, {2} the lowest percent among them
        [SerializeField] private string _othersDownloadingMapFormat = "{0}\n({1} downloading {2}%)";

        private readonly List<LobbyOption> _optionBuffer = new();
        private readonly List<PlayerSession> _sessionBuffer = new();
        private readonly List<int> _voteCountBuffer = new();
        private readonly List<int> _missingMapBuffer = new();
        private bool _isInLobby;

        private void OnValidate() => this.ValidateRefs();

        public override void OnNetworkSpawn()
        {
            if (!IsOwner) return;

            _lobbyMenuState.OnAbilityPickRequested += HandleAbilityPickRequested;
            _lobbyMenuState.OnReadyToggleRequested += HandleReadyToggleRequested;
            _lobbyMenuState.OnMapVoteRequested += HandleMapVoteRequested;
            _sessionDirectory.OnSessionChanged += HandleSessionChanged;
            _sessionDirectory.OnSessionRemoved += HandleSessionRemoved;
            _inputReader.OnToggleMenu += HandleToggleMenu;
            _mapCatalog.OnChanged += HandleMapCatalogChanged;
            _downloadDirectory.OnChanged += HandleDownloadsChanged;
            if (IsServer) _mapAvailability.OnChanged += HandleMapAvailabilityChanged;
            ReportMissingMaps();
        }

        // Owner only
        public void EnterLobby()
        {
            if (!IsOwner) return;

            _isInLobby = true;
            _optionBuffer.Clear();
            foreach (var ability in _catalog.Abilities)
            {
                if (ability != null) _optionBuffer.Add(new LobbyOption(ability.Id, ability.DisplayName, description: ability.FormatDescription()));
            }

            _lobbyMenuState.SetAbilityOptions(_optionBuffer);
            RefreshMapOptions();
            RefreshChoice();
            RefreshMapVotes();
            _lobbyMenuState.ToggleOpen(true);
        }

        // Owner only
        public void ExitLobby()
        {
            if (!IsOwner) return;

            _isInLobby = false;
            _lobbyMenuState.ToggleOpen(false);
        }

        private void HandleToggleMenu()
        {
            if (_isInLobby) _lobbyMenuState.ToggleOpen(!_lobbyMenuState.IsOpen);
        }

        private void HandleAbilityPickRequested(int abilityId) => PickAbilityServerRpc(abilityId);

        private void HandleReadyToggleRequested()
        {
            bool isReady = _sessionDirectory.TryGetSession(OwnerClientId, out var session) && session.IsReady;
            SetReadyServerRpc(!isReady);
        }

        private void HandleMapVoteRequested(int mapIndex) => VoteMapServerRpc(mapIndex);

        private void HandleSessionChanged(PlayerSession session)
        {
            if (session.ClientId == OwnerClientId) RefreshChoice();
            if (_isInLobby) RefreshMapVotes();
        }

        // a client gets the server's map list (bundle maps included) after it may already be in the lobby
        private void HandleMapCatalogChanged()
        {
            ReportMissingMaps();
            if (!_isInLobby) return;

            RefreshMapOptions();
            RefreshMapVotes();
        }

        // the host sees which maps a client can't play
        private void HandleMapAvailabilityChanged()
        {
            if (_isInLobby) RefreshMapOptions();
        }

        // progress arrives often, so only the labels that changed are updated
        private void HandleDownloadsChanged()
        {
            if (_isInLobby) RefreshMapLabels();
        }

        // a player who leaves takes their vote with them, and may have been the one missing a map
        private void HandleSessionRemoved(ulong _)
        {
            if (!_isInLobby) return;

            if (IsServer) RefreshMapOptions();
            RefreshMapVotes();
        }

        // a client only knows the session's maps once it mirrors the server's list
        private void ReportMissingMaps()
        {
            if (!IsServer && !_mapCatalog.IsMirroringRemote) return;

            _missingMapBuffer.Clear();
            for (int mapIndex = 0; mapIndex < _mapCatalog.MapCount; mapIndex++)
            {
                if (!_mapCatalog.HasLocalCopy(mapIndex)) _missingMapBuffer.Add(mapIndex);
            }

            ReportMissingMapsServerRpc(_missingMapBuffer.ToArray());
        }

        // no pick yet shows the default the player will get
        private void RefreshChoice()
        {
            bool hasSession = _sessionDirectory.TryGetSession(OwnerClientId, out var session);
            var ability = _catalog.Resolve(hasSession ? session.AbilityId : PlayerSession.NoAbility);
            _lobbyMenuState.SetChoice(ability != null ? ability.Id : PlayerSession.NoAbility, hasSession && session.IsReady);
        }

        private void RefreshMapOptions()
        {
            _optionBuffer.Clear();
            for (int mapIndex = 0; mapIndex < _mapCatalog.MapCount; mapIndex++)
            {
                _optionBuffer.Add(new LobbyOption(mapIndex, GetMapLabel(mapIndex), _mapCatalog.GetMapPreview(mapIndex)));
            }

            _lobbyMenuState.SetMapOptions(_optionBuffer);
        }

        private void RefreshMapLabels()
        {
            if (_lobbyMenuState.MapOptions.Count != _mapCatalog.MapCount)
            {
                RefreshMapOptions();
                return;
            }

            for (int mapIndex = 0; mapIndex < _mapCatalog.MapCount; mapIndex++)
            {
                _lobbyMenuState.ChangeMapLabel(mapIndex, GetMapLabel(mapIndex));
            }
        }

        // this player's own download says the most, then the others' downloads
        private string GetMapLabel(int mapIndex)
        {
            string displayName = _mapCatalog.GetMapDisplayName(mapIndex);
            if (_downloadDirectory.TryGetState(OwnerClientId, mapIndex, out var ownDownload))
            {
                switch (ownDownload.Status)
                {
                    case MapDownloadStatus.Downloading:
                        return string.Format(_downloadingMapFormat, displayName, ownDownload.Percent);
                    case MapDownloadStatus.Failed:
                        return string.Format(_downloadFailedMapFormat, displayName);
                    case MapDownloadStatus.HostOlder:
                        return string.Format(_hostOlderMapFormat, displayName);
                }
            }

            int othersDownloading = _downloadDirectory.CountOthersDownloading(mapIndex, OwnerClientId, out int lowestPercent);
            if (othersDownloading > 0) return string.Format(_othersDownloadingMapFormat, displayName, othersDownloading, lowestPercent);
            if (!_mapCatalog.HasLocalCopy(mapIndex)) return string.Format(_notInstalledMapFormat, displayName);
            if (IsServer && !_mapAvailability.IsPlayableByAll(mapIndex, NetworkManager.ConnectedClientsIds))
            {
                return string.Format(_notEveryoneHasMapFormat, displayName);
            }

            return displayName;
        }

        private void RefreshMapVotes()
        {
            _sessionBuffer.Clear();
            _sessionBuffer.AddRange(_sessionDirectory.Sessions);
            _voteCountBuffer.Clear();
            for (int mapIndex = 0; mapIndex < _mapCatalog.MapCount; mapIndex++)
            {
                _voteCountBuffer.Add(MapVoteTally.CountVotes(_sessionBuffer, mapIndex));
            }

            bool hasSession = _sessionDirectory.TryGetSession(OwnerClientId, out var session);
            int mapVote = hasSession && session.MapVote != PlayerSession.NoMapVote ? session.MapVote : LobbyMenuState.NoMapVote;
            _lobbyMenuState.SetMapVotes(_voteCountBuffer, mapVote);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void PickAbilityServerRpc(int abilityId)
        {
            if (_playerRegistry == null || _team.Team != Team.None || !_catalog.TryGet(abilityId, out _)) return;
            _playerRegistry.SetAbility(OwnerClientId, abilityId);
        }

        // any index outside the catalog, or a map someone is missing and not downloading, takes the vote back
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void VoteMapServerRpc(int mapIndex)
        {
            if (_playerRegistry == null || _team.Team != Team.None) return;

            bool isValidMap = mapIndex >= 0 && mapIndex < _mapCatalog.MapCount
                && _mapAvailability.IsPlayableOrDownloadingByAll(mapIndex, NetworkManager.ConnectedClientsIds);
            _playerRegistry.SetMapVote(OwnerClientId, isValidMap ? mapIndex : PlayerSession.NoMapVote);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void ReportMissingMapsServerRpc(int[] mapIndices) => _mapAvailability.SetMissingMaps(OwnerClientId, mapIndices);

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void SetReadyServerRpc(bool isReady)
        {
            if (_playerRegistry == null || _team.Team != Team.None) return;
            _playerRegistry.SetReady(OwnerClientId, isReady);
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer) _mapAvailability.RemoveClient(OwnerClientId);
            if (!IsOwner) return;

            _lobbyMenuState.OnAbilityPickRequested -= HandleAbilityPickRequested;
            _lobbyMenuState.OnReadyToggleRequested -= HandleReadyToggleRequested;
            _lobbyMenuState.OnMapVoteRequested -= HandleMapVoteRequested;
            _sessionDirectory.OnSessionChanged -= HandleSessionChanged;
            _sessionDirectory.OnSessionRemoved -= HandleSessionRemoved;
            _inputReader.OnToggleMenu -= HandleToggleMenu;
            _mapCatalog.OnChanged -= HandleMapCatalogChanged;
            _downloadDirectory.OnChanged -= HandleDownloadsChanged;
            if (IsServer) _mapAvailability.OnChanged -= HandleMapAvailabilityChanged;
            ExitLobby();
        }
    }
}
