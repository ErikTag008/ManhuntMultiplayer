using System;
using System.Collections.Generic;
using UnityEngine;

namespace Project.Assets._Project._Scripts.Languages
{
    // Which locale the game picks when the player hasn't chosen one, and how the pseudo-locale for layout tests is found
    [CreateAssetMenu(fileName = "LanguageSettings", menuName = "ScriptableObjects/LanguageSettings", order = 1)]
    public class LanguageSettings : ScriptableObject
    {
        [field: SerializeField] public string FallbackLocaleCode { get; private set; } = "en";
        // Steam's API language codes (partner.steamgames.com/doc/store/localization/languages)
        [field: SerializeField] public List<PlatformLanguage> PlatformLanguages { get; private set; } = new()
        {
            new("english", "en"),
            new("schinese", "zh-Hans"),
            new("russian", "ru"),
            new("spanish", "es"),
            new("brazilian", "pt-BR"),
            new("german", "de"),
            new("french", "fr"),
            new("japanese", "ja"),
            new("koreana", "ko"),
            new("polish", "pl"),
            new("turkish", "tr")
        };
        // the saved choice for the pseudo-locale: the locale itself keeps English's "en", which names the tables it reads
        [field: SerializeField] public string PseudoLocaleCode { get; private set; } = "en-XA";
        // the pseudo-locale is a layout test, so release builds hide it unless this is on
        [field: SerializeField] public bool IsPseudoLocaleInReleaseBuilds { get; private set; }

        public bool TryGetLocaleCode(string platformCode, out string localeCode)
        {
            localeCode = null;
            if (string.IsNullOrEmpty(platformCode)) return false;

            foreach (var language in PlatformLanguages)
            {
                if (!string.Equals(language.PlatformCode, platformCode, StringComparison.OrdinalIgnoreCase)) continue;

                localeCode = language.LocaleCode;
                return true;
            }

            return false;
        }
    }
}
