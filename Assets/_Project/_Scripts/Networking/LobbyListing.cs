using System;

namespace Project.Assets._Project._Scripts.Networking
{
    // One lobby as the browser shows it; also the JSON advert a local host writes (JsonUtility, so public fields)
    [Serializable]
    public class LobbyListing
    {
        public const int UnknownPing = -1;

        public string Id;
        public string Name;
        public string HostName;
        // the host's name for the map: a bundle map's title, or a built-in map in the host's language (browsers name those from MapKey)
        public string MapName;
        // LobbyMapKey; empty in an advert that names no map
        public string MapKey;
        public int PlayerCount;
        public int MaxPlayers;
        public bool IsInProgress;
        public LobbyVisibility Visibility;
        public string Region;
        public int PingInMilliseconds = UnknownPing;
        public string Address;
        public ushort Port;
        public long LastUpdatedUtcTicks;
        // what IConnectionService.Join takes for this lobby; set by the directory that found it, never written into adverts
        [NonSerialized] public string JoinTarget;

        public bool IsFull => PlayerCount >= MaxPlayers;
        public bool HasPing => PingInMilliseconds >= 0;
    }
}
