using Project.Assets._Project._Scripts.Networking;

namespace Project.Assets._Project._Scripts.SceneFlow.Maps
{
    // A bundle map found in the local library folder or in an installed Workshop item's folder
    public class LocalMapEntry
    {
        public string Id { get; }
        public string DisplayName { get; }
        public string BundlePath { get; }
        // SHA-256 of the bundle file as lowercase hex; two machines only play together on the exact same file
        public string ContentHash { get; }
        public long SizeInBytes { get; }
        // null when the map has no usable preview image
        public string PreviewPath { get; }
        // MapListing.NotWorkshop for a map placed in the library folder by hand
        public ulong WorkshopItemId { get; }
        public long WorkshopUpdatedUnixSeconds { get; }

        public bool IsWorkshop => WorkshopItemId != MapListing.NotWorkshop;

        public LocalMapEntry(string id, string displayName, string bundlePath, string contentHash, long sizeInBytes, string previewPath,
            ulong workshopItemId = MapListing.NotWorkshop, long workshopUpdatedUnixSeconds = 0)
        {
            Id = id;
            DisplayName = displayName;
            BundlePath = bundlePath;
            ContentHash = contentHash;
            SizeInBytes = sizeInBytes;
            PreviewPath = previewPath;
            WorkshopItemId = workshopItemId;
            WorkshopUpdatedUnixSeconds = workshopUpdatedUnixSeconds;
        }
    }
}
