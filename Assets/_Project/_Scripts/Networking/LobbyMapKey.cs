using System;
using System.Globalization;

namespace Project.Assets._Project._Scripts.Networking
{
    // Names a lobby's map in its advert without words, so each browser shows a built-in map in its own language
    // and filters by the map itself rather than by the host's spelling of it. Adverts only reach the same game version,
    // so a built-in index means the same map on both sides.
    public static class LobbyMapKey
    {
        private const string BuiltInPrefix = "builtin:";
        private const string BundlePrefix = "bundle:";

        public static string From(in MapListing listing) => listing.IsBundle ? $"{BundlePrefix}{listing.Id}" : ForBuiltIn(listing.BuiltInIndex);

        public static string ForBuiltIn(int builtInIndex) => BuiltInPrefix + builtInIndex.ToString(CultureInfo.InvariantCulture);

        public static bool TryGetBuiltInIndex(string key, out int builtInIndex)
        {
            builtInIndex = MapListing.NotBuiltIn;
            if (string.IsNullOrEmpty(key) || !key.StartsWith(BuiltInPrefix, StringComparison.Ordinal)) return false;

            return int.TryParse(key.Substring(BuiltInPrefix.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out builtInIndex);
        }
    }
}
