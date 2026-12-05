namespace Project.Assets._Project._Scripts.Languages
{
    // The language the platform (Steam) runs the game in, as the platform names it; null when unknown
    public interface IPlatformLanguageSource
    {
        string PlatformLanguage { get; }
    }
}
