using Assets._Project._Scripts.SceneReference;
using Project.Assets._Project._Scripts.Networking;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Project.Assets._Project._Scripts.SceneFlow
{
    [CreateAssetMenu(fileName = "GameScenes", menuName = "ScriptableObjects/GameScenes", order = 1)]
    public class GameScenes : ScriptableObject, IMapCatalog
    {
        [field: SerializeField, SceneReference] public string LobbyScene { get; private set; }
        [field: SerializeField, SceneReference] public string MainMenuScene { get; private set; }
        [field: SerializeField] public MapDefinition DefaultMap { get; private set; }
        // The maps a host can pick, by LobbyConfig.MapIndex; empty means DefaultMap is the only one
        [field: SerializeField] public List<MapDefinition> Maps { get; private set; } = new();
        // the generic scene every bundle map is loaded into
        [field: SerializeField, SceneReference] public string BundleMapScene { get; private set; }

        public string LobbySceneName => System.IO.Path.GetFileNameWithoutExtension(LobbyScene);
        public string MainMenuSceneName => System.IO.Path.GetFileNameWithoutExtension(MainMenuScene);
        public string BundleMapSceneName => System.IO.Path.GetFileNameWithoutExtension(BundleMapScene);

        // the built-in list is fixed while the game runs
        public event Action OnChanged { add { } remove { } }

        public int MapCount => Maps.Count > 0 ? Maps.Count : DefaultMap != null ? 1 : 0;

        // Out-of-range indices and empty entries fall back to DefaultMap
        public MapDefinition GetMap(int index)
        {
            if (index < 0 || index >= Maps.Count || Maps[index] == null) return DefaultMap;
            return Maps[index];
        }

        public string GetMapDisplayName(int index)
        {
            var map = GetMap(index);
            return map != null ? map.GetDisplayName() : string.Empty;
        }

        public string GetMapKey(int index) => LobbyMapKey.ForBuiltIn(index);

        public string GetBuiltInMapName(int builtInIndex) => GetMapDisplayName(builtInIndex);

        // null when the map has no preview
        public Texture2D GetMapPreview(int index)
        {
            var map = GetMap(index);
            return map != null ? map.Preview : null;
        }
    }
}
