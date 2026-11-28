using UnityEngine;

namespace Project.Assets._Project._Scripts.Editor
{
    // A bundle map's Workshop page, kept next to its prefab as <PrefabName>Workshop.asset and never part of the bundle.
    // The upload window creates it and stores the item id Steam hands back, so later uploads update the same item.
    public class WorkshopItemInfo : ScriptableObject
    {
        // 0 = not uploaded yet; paste an existing item's id to update that item instead
        [field: SerializeField] public ulong ItemId { get; private set; }
        // empty = the map's display name
        [field: SerializeField] public string Title { get; private set; }
        [field: SerializeField, TextArea] public string Description { get; private set; }
        [field: SerializeField] public WorkshopVisibility Visibility { get; private set; } = WorkshopVisibility.Private;

        public void SetItemId(ulong itemId) => ItemId = itemId;
    }

    public enum WorkshopVisibility
    {
        Private,
        FriendsOnly,
        Public
    }
}
