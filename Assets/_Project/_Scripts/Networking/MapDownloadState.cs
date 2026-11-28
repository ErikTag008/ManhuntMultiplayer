using System;
using Unity.Netcode;

namespace Project.Assets._Project._Scripts.Networking
{
    // How one client's download of one of the session's Workshop maps (by map index) is going, as the server syncs it to everyone
    public struct MapDownloadState : INetworkSerializable, IEquatable<MapDownloadState>
    {
        public const int MaxPercent = 100;

        public ulong ClientId;
        public int MapIndex;
        public MapDownloadStatus Status;
        // 0 to MaxPercent while downloading
        public int Percent;

        public MapDownloadState(ulong clientId, int mapIndex, MapDownloadStatus status, int percent)
        {
            ClientId = clientId;
            MapIndex = mapIndex;
            Status = status;
            Percent = percent;
        }

        public readonly bool Equals(MapDownloadState other) =>
            ClientId == other.ClientId &&
            MapIndex == other.MapIndex &&
            Status == other.Status &&
            Percent == other.Percent;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref ClientId);
            serializer.SerializeValue(ref MapIndex);
            serializer.SerializeValue(ref Status);
            serializer.SerializeValue(ref Percent);
        }
    }

    public enum MapDownloadStatus : byte
    {
        Downloading,
        Done,
        Failed,
        // the client has a newer version of the Workshop item than the host's copy, so downloading can't give it the host's files
        HostOlder
    }
}
