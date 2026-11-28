using System;
using System.Collections.Generic;
using UnityEngine;

namespace Project.Assets._Project._Scripts.SceneFlow.Maps
{
    // A platform every bundle map is exported for, and the players that load that platform's bundle
    [Serializable]
    public class MapBundleTarget
    {
        // also part of the bundle file name, so keep it short and stable
        [field: SerializeField] public string Name { get; private set; }
        // a UnityEditor.BuildTarget name; only the exporter reads it
        [field: SerializeField] public string BuildTargetName { get; private set; }
        [field: SerializeField] public List<RuntimePlatform> RuntimePlatforms { get; private set; } = new();

        public MapBundleTarget() { }

        public MapBundleTarget(string name, string buildTargetName, params RuntimePlatform[] runtimePlatforms)
        {
            Name = name;
            BuildTargetName = buildTargetName;
            RuntimePlatforms = new(runtimePlatforms);
        }
    }
}
