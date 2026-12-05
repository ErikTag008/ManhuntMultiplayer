using System;
using System.Collections.Generic;

namespace Project.Assets._Project._Scripts.Languages
{
    // Picks the locale to show: the player's saved choice, else the first preferred language the game has (exact code, then
    // the same language in another region, so system "pt" finds "pt-BR"), else the fallback
    public static class LanguageResolver
    {
        private const char RegionSeparator = '-';

        public static string Resolve(string savedCode, IReadOnlyList<string> preferredCodes, IReadOnlyList<string> selectableCodes,
            IReadOnlyList<string> automaticCodes, string fallbackCode)
        {
            if (TryFindExact(savedCode, selectableCodes, out string code)) return code;

            foreach (string preferredCode in preferredCodes)
            {
                if (TryFindExact(preferredCode, automaticCodes, out code)) return code;
                if (TryFindSameLanguage(preferredCode, automaticCodes, out code)) return code;
            }

            if (TryFindExact(fallbackCode, automaticCodes, out code)) return code;

            return automaticCodes.Count > 0 ? automaticCodes[0] : null;
        }

        private static bool TryFindExact(string wantedCode, IReadOnlyList<string> codes, out string code)
        {
            code = null;
            if (string.IsNullOrEmpty(wantedCode)) return false;

            foreach (string candidate in codes)
            {
                if (!string.Equals(candidate, wantedCode, StringComparison.OrdinalIgnoreCase)) continue;

                code = candidate;
                return true;
            }

            return false;
        }

        private static bool TryFindSameLanguage(string wantedCode, IReadOnlyList<string> codes, out string code)
        {
            code = null;
            if (string.IsNullOrEmpty(wantedCode)) return false;

            string wantedLanguage = GetLanguagePart(wantedCode);
            foreach (string candidate in codes)
            {
                if (!string.Equals(GetLanguagePart(candidate), wantedLanguage, StringComparison.OrdinalIgnoreCase)) continue;

                code = candidate;
                return true;
            }

            return false;
        }

        private static string GetLanguagePart(string code)
        {
            int separatorIndex = code.IndexOf(RegionSeparator);
            return separatorIndex < 0 ? code : code.Substring(0, separatorIndex);
        }
    }
}
