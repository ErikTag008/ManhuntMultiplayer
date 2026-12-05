using Project.Assets._Project._Scripts.Languages;
using Steamworks;

namespace Project.Assets._Project._Scripts.Networking
{
    // The language the player set for this game in Steam (e.g. "german"); null when Steam isn't running
    public class SteamPlatformLanguageSource : IPlatformLanguageSource
    {
        private readonly SteamPlatform _steamPlatform;

        public SteamPlatformLanguageSource(SteamPlatform steamPlatform) => _steamPlatform = steamPlatform;

        public string PlatformLanguage => _steamPlatform.IsReady ? SteamApps.GameLanguage : null;
    }
}
