using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Localization;

namespace Project.Assets._Project._Scripts.Player.Drops
{
    // One effect a drop box can give a runner. Its id is what PlayerDropEffects syncs, so it must be unique, at least 1, and never reused.
    [CreateAssetMenu(fileName = "DropEffectData", menuName = "ScriptableObjects/DropEffectData", order = 1)]
    public class DropEffectData : ScriptableObject
    {
        [field: SerializeField, Min(1)] public int Id { get; private set; } = 1;
        [field: SerializeField] public LocalizedString DisplayName { get; private set; }
        [field: SerializeField] public bool IsGood { get; private set; } = true;
        // relative chance against the other effects in the catalog; 0 never drops
        [field: SerializeField, Min(0f)] public float Weight { get; private set; } = 1f;
        [field: SerializeField, Min(0f)] public float DurationInSeconds { get; private set; } = 8f;
        // applied to the owner's movement for the duration
        [field: SerializeField] public List<StatModifier> Modifiers { get; private set; } = new();
        [field: SerializeField] public DropStatus Statuses { get; private set; }
        // one line for the pickup popup; a Smart String where {seconds} is the duration, e.g. "Run faster for {seconds:0} s"
        [field: SerializeField] public LocalizedString Description { get; private set; }

        private const string SecondsArgument = "seconds";

        [NonSerialized] private readonly Dictionary<string, object> _descriptionArguments = new();

        public string GetDisplayName() => DisplayName.IsEmpty ? string.Empty : DisplayName.GetLocalizedString();

        public string FormatDescription()
        {
            if (Description.IsEmpty) return string.Empty;

            _descriptionArguments[SecondsArgument] = DurationInSeconds;
            return Description.GetLocalizedString(_descriptionArguments);
        }

        public bool Has(DropStatus status) => (Statuses & status) != 0;
    }

    [Flags]
    public enum DropStatus
    {
        None = 0,
        Invisible = 1,
        Revealed = 2,
        Shielded = 4,
        // 8 was the retired Inverted Controls; never reuse it
        LoudFootsteps = 16,
        Trail = 32
    }
}
