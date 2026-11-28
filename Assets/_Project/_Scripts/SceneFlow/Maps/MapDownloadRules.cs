using Project.Assets._Project._Scripts.Networking;
using System.Collections.Generic;

namespace Project.Assets._Project._Scripts.SceneFlow.Maps
{
    // What a client does about a session map it has no copy of, and how a download it tried ended
    public static class MapDownloadRules
    {
        // a copy whose Workshop version isn't known never counts as newer or older
        private const long UnknownUpdatedUnixSeconds = 0;

        public static MapDownloadPlan Plan(MapListing listing, bool hasLocalCopy, IReadOnlyList<LocalMapEntry> localMaps)
        {
            if (!listing.IsBundle || !listing.IsWorkshop || hasLocalCopy) return MapDownloadPlan.None;

            // Steam only hands out the item's latest version, which can't match the host's older files
            bool hasNewerCopy = TryGetWorkshopUpdate(localMaps, listing.WorkshopItemId, out long localUpdatedUnixSeconds)
                && IsHostOlder(localUpdatedUnixSeconds, listing.WorkshopUpdatedUnixSeconds);
            return hasNewerCopy ? MapDownloadPlan.HostOlder : MapDownloadPlan.Download;
        }

        // the library may hold the map from somewhere else, so having it is what counts, not whether Steam said it downloaded
        public static MapDownloadStatus GetResult(bool isDownloaded, bool hasLocalCopy, long downloadedUpdatedUnixSeconds, long listingUpdatedUnixSeconds)
        {
            if (hasLocalCopy) return MapDownloadStatus.Done;

            return isDownloaded && IsHostOlder(downloadedUpdatedUnixSeconds, listingUpdatedUnixSeconds) ? MapDownloadStatus.HostOlder : MapDownloadStatus.Failed;
        }

        public static bool IsHostOlder(long localUpdatedUnixSeconds, long listingUpdatedUnixSeconds) =>
            listingUpdatedUnixSeconds != UnknownUpdatedUnixSeconds && localUpdatedUnixSeconds > listingUpdatedUnixSeconds;

        // the version time of this machine's copy of the Workshop item, if it has one
        public static bool TryGetWorkshopUpdate(IReadOnlyList<LocalMapEntry> localMaps, ulong workshopItemId, out long updatedUnixSeconds)
        {
            foreach (var map in localMaps)
            {
                if (map.WorkshopItemId != workshopItemId) continue;

                updatedUnixSeconds = map.WorkshopUpdatedUnixSeconds;
                return true;
            }

            updatedUnixSeconds = UnknownUpdatedUnixSeconds;
            return false;
        }
    }

    public enum MapDownloadPlan
    {
        // a built-in map, a map already here, or a map that isn't on the Workshop
        None,
        Download,
        HostOlder
    }
}
