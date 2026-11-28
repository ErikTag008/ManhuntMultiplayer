using UnityEngine;

namespace Project.Assets._Project._Scripts.Networking
{
    // How the game finds and downloads Workshop maps
    [CreateAssetMenu(fileName = "WorkshopSettings", menuName = "ScriptableObjects/WorkshopSettings", order = 1)]
    public class WorkshopSettings : ScriptableObject
    {
        // every map item carries this tag, so other Workshop content never reaches the map library
        [field: SerializeField] public string MapTag { get; private set; } = "Map";
        // Steam returns 50 items per page
        [field: SerializeField, Min(1)] public int MaxSubscribedPages { get; private set; } = 20;
        // how often a running download checks its progress
        [field: SerializeField, Min(1)] public int DownloadPollIntervalInMilliseconds { get; private set; } = 60;
        // one map's download gives up after this, so an item that never installs can't hold up the rest
        [field: SerializeField, Min(1f)] public float DownloadTimeoutInSeconds { get; private set; } = 300f;
    }
}
