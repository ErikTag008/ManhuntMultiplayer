using System;
using UnityEngine;

namespace Project.Assets._Project._Scripts.Languages
{
    // One platform language name (Steam's API language code, e.g. "schinese") and the locale code it stands for
    [Serializable]
    public struct PlatformLanguage
    {
        [field: SerializeField] public string PlatformCode { get; private set; }
        [field: SerializeField] public string LocaleCode { get; private set; }

        public PlatformLanguage(string platformCode, string localeCode)
        {
            PlatformCode = platformCode;
            LocaleCode = localeCode;
        }
    }
}
