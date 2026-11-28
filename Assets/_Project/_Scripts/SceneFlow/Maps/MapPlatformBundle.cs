using System;

namespace Project.Assets._Project._Scripts.SceneFlow.Maps
{
    // One platform's bundle in a map's JSON sidecar
    [Serializable]
    public class MapPlatformBundle
    {
        // a MapBundleTarget name from MapLibrarySettings, e.g. "Windows"
        public string Platform;
        // a file name in the same folder as the sidecar, never a path
        public string BundleFileName;
    }
}
