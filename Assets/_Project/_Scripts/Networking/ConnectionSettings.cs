using UnityEngine;
using UnityEngine.Localization;

namespace Project.Assets._Project._Scripts.Networking
{
    [CreateAssetMenu(fileName = "ConnectionSettings", menuName = "ScriptableObjects/ConnectionSettings", order = 1)]
    public class ConnectionSettings : ScriptableObject
    {
        [field: SerializeField] public ConnectionMode Mode { get; private set; } = ConnectionMode.Auto;
        // 480 is Valve's Spacewar test app
        [field: SerializeField] public uint SteamAppId { get; private set; } = 480;
        // written into every hosted Steam lobby and required by searches, since other games share the test app id
        [field: SerializeField] public string SteamLobbyGameId { get; private set; } = "ManhuntMultiplayer";
        [field: SerializeField, Min(1)] public int SteamLobbySearchMaxResults { get; private set; } = 50;
        // friends' lobbies aren't in the search; their data is requested and waited for this long
        [field: SerializeField, Min(0.1f)] public float FriendLobbyDataTimeoutInSeconds { get; private set; } = 2f;
        // the join field's placeholder in Steam mode, where an empty field joins nothing
        [field: SerializeField] public string SteamJoinFieldHint { get; private set; } = "Lobby code";

        [field: SerializeField] public string Address { get; private set; } = "127.0.0.1";
        [field: SerializeField] public ushort Port { get; private set; } = 7777;
        [field: SerializeField] public string ServerListenAddress { get; private set; } = "127.0.0.1";
        [field: SerializeField] public float ConnectTimeoutInSeconds { get; private set; } = 10f;

        [field: SerializeField] public string LobbyFolderName { get; private set; } = "Lobbies";
        [field: SerializeField, Min(0.1f)] public float AdvertHeartbeatInSeconds { get; private set; } = 2f;
        // Adverts not rewritten for this long belong to a host that crashed
        [field: SerializeField, Min(0.1f)] public float AdvertStaleAgeInSeconds { get; private set; } = 8f;
        [field: SerializeField] public string LocalRegionLabel { get; private set; } = "Local";

        // Reasons the host sends as a NetworkReason code; each player translates them (GetNetworkReason)
        [field: SerializeField] public LocalizedString NetworkLobbyFullReason { get; private set; } = new("Errors", "Connection.LobbyFull");
        [field: SerializeField] public LocalizedString NetworkRoundStartingReason { get; private set; } = new("Errors", "Connection.RoundStarting");
        // shown to a player the host kicks, and again when they try to rejoin the same hosted session
        [field: SerializeField] public LocalizedString NetworkKickedReason { get; private set; } = new("Errors", "Connection.Kicked");
        [field: SerializeField] public LocalizedString NetworkKickedRejoinReason { get; private set; } = new("Errors", "Connection.KickedRejoin");
        // {map} is the bundle map's title, as its maker wrote it
        [field: SerializeField] public LocalizedString MapMissingReasonFormat { get; private set; } = new("Errors", "Connection.MapMissing");
        [field: SerializeField] public LocalizedString MapDifferentReasonFormat { get; private set; } = new("Errors", "Connection.MapDifferent");
        [field: SerializeField] public LocalizedString MapBrokenReasonFormat { get; private set; } = new("Errors", "Connection.MapBroken");
        [field: SerializeField] public LocalizedString MapTimedOutReasonFormat { get; private set; } = new("Errors", "Connection.MapTimedOut");
        [field: SerializeField] public LocalizedString HostFailedReason { get; private set; } = new("Errors", "Connection.HostFailed");
        [field: SerializeField] public LocalizedString JoinFailedReason { get; private set; } = new("Errors", "Connection.JoinFailed");
        // {seconds} is the timeout
        [field: SerializeField] public LocalizedString JoinTimedOutReasonFormat { get; private set; } = new("Errors", "Connection.JoinTimedOut");
        // {address} is what the player typed
        [field: SerializeField] public LocalizedString InvalidAddressReasonFormat { get; private set; } = new("Errors", "Connection.InvalidAddress");
        [field: SerializeField] public LocalizedString SteamNotRunningReason { get; private set; } = new("Errors", "Connection.SteamNotRunning");
        [field: SerializeField] public LocalizedString LobbyNotFoundReason { get; private set; } = new("Errors", "Connection.LobbyNotFound");
        // Steam itself turned the join down because the lobby is full, so the text is made on this machine
        [field: SerializeField] public LocalizedString SteamLobbyFullReason { get; private set; } = new("Errors", "Connection.LobbyFull");
        [field: SerializeField] public LocalizedString JoinDeniedReason { get; private set; } = new("Errors", "Connection.JoinDenied");
        // {lobbyId} is the lobby id that was asked for
        [field: SerializeField] public LocalizedString InvalidLobbyIdReasonFormat { get; private set; } = new("Errors", "Connection.InvalidLobbyId");
        [field: SerializeField] public LocalizedString LeftReason { get; private set; } = new("Errors", "Connection.Left");
        // the session ended without a reason from the host
        [field: SerializeField] public LocalizedString ConnectionClosedReason { get; private set; } = new("Errors", "Connection.Closed");

        public LocalizedString GetNetworkReason(NetworkReason reason) => reason switch
        {
            NetworkReason.LobbyFull => NetworkLobbyFullReason,
            NetworkReason.RoundStarting => NetworkRoundStartingReason,
            NetworkReason.Kicked => NetworkKickedReason,
            NetworkReason.KickedRejoin => NetworkKickedRejoinReason,
            NetworkReason.MapMissing => MapMissingReasonFormat,
            NetworkReason.MapDifferent => MapDifferentReasonFormat,
            NetworkReason.MapBroken => MapBrokenReasonFormat,
            NetworkReason.MapTimedOut => MapTimedOutReasonFormat,
            _ => ConnectionClosedReason
        };

        public ConnectionMode ResolvedMode => ResolveMode(Mode, Application.isEditor);
        // Local: an empty join field joins the default address, so that is the hint
        public string JoinFieldHint => ResolvedMode == ConnectionMode.Steam ? SteamJoinFieldHint : Address;

        public static ConnectionMode ResolveMode(ConnectionMode mode, bool isEditor) => mode switch
        {
            ConnectionMode.Auto => isEditor ? ConnectionMode.Local : ConnectionMode.Steam,
            _ => mode
        };
    }
}
