using System;

namespace Project.Assets._Project._Scripts.Networking
{
    // The playable maps by index, as LobbyConfig.MapIndex refers to them
    public interface IMapCatalog
    {
        // the list or its names changed, e.g. a client got the host's list
        event Action OnChanged;

        int MapCount { get; }
        string GetMapDisplayName(int index);
        // LobbyMapKey of the map at index, for lobby adverts and the browser's map filter
        string GetMapKey(int index);
        // a built-in map by its GameScenes index, whatever the list mirrors
        string GetBuiltInMapName(int builtInIndex);
    }
}
