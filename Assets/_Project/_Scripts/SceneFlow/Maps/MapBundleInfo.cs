using System;
using System.Collections.Generic;

namespace Project.Assets._Project._Scripts.SceneFlow.Maps
{
    // The JSON sidecar written next to a bundle map, so the library can list maps without loading their bundles
    [Serializable]
    public class MapBundleInfo
    {
        public string Id;
        public string DisplayName;
        public int SdkVersion;
        // one bundle per platform; every machine keeps them all, so the map's hash is the same on each platform
        public List<MapPlatformBundle> Bundles = new();
        // optional, like a bundle file name a plain file name next to the sidecar; also the Workshop item's preview image
        public string PreviewFileName;

        public bool TryGetBundle(string platform, out MapPlatformBundle bundle)
        {
            if (Bundles != null)
            {
                foreach (var candidate in Bundles)
                {
                    if (candidate == null || candidate.Platform != platform) continue;

                    bundle = candidate;
                    return true;
                }
            }

            bundle = null;
            return false;
        }
    }
}
