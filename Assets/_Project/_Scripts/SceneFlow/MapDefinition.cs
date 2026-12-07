using Assets._Project._Scripts.SceneReference;
using UnityEngine;
using UnityEngine.Localization;

namespace Project.Assets._Project._Scripts.SceneFlow
{
    // A playable map; built-in scenes today, Workshop AssetBundle maps later
    [CreateAssetMenu(fileName = "MapDefinition", menuName = "ScriptableObjects/MapDefinition", order = 1)]
    public class MapDefinition : ScriptableObject
    {
        [field: SerializeField] public LocalizedString DisplayName { get; private set; }
        [field: SerializeField, SceneReference] public string Scene { get; private set; }
        // optional; shown on the map vote, ideally 16:9 (Tools/Maps/Capture Map Preview From Scene View makes one)
        [field: SerializeField] public Texture2D Preview { get; private set; }

        public string SceneName => System.IO.Path.GetFileNameWithoutExtension(Scene);

        // the scene name stands in until the map has a name in the Maps table
        public string GetDisplayName() => DisplayName.IsEmpty ? SceneName : DisplayName.GetLocalizedString();
    }
}
