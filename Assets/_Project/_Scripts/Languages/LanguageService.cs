using Project.Assets._Project._Scripts.Settings;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Pseudo;
using UnityEngine.Localization.Settings;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Project.Assets._Project._Scripts.Languages
{
    // Owns the game's language: once Localization has loaded it lists the locales the player can pick and shows the saved
    // one, or with no choice saved Steam's game language, then the system language, then the fallback.
    // The choice is saved with the other settings (Game category).
    public class LanguageService : IDisposable
    {
        private readonly GameSettingsService _settings;
        private readonly LanguageSettings _languageSettings;
        private readonly IPlatformLanguageSource _platformLanguageSource;

        public event Action OnReady;
        // raised after any locale switch, so texts built from localized strings can render again
        public event Action OnLanguageChanged;

        private readonly List<Locale> _locales = new();
        private readonly List<string> _selectableCodes = new();
        private readonly List<string> _automaticCodes = new();
        private readonly List<string> _preferredCodes = new();
        private bool _isReady;
        private bool _isDisposed;

        // the locales the language picker offers, in the Localization Settings' order
        public IReadOnlyList<Locale> Locales => _locales;
        // empty when the game picks the language itself
        public string SavedCode => _settings.Values.LanguageCode;

        public LanguageService(GameSettingsService settings, LanguageSettings languageSettings, IPlatformLanguageSource platformLanguageSource)
        {
            _settings = settings;
            _languageSettings = languageSettings;
            _platformLanguageSource = platformLanguageSource;
            _settings.OnChanged += HandleSettingsChanged;
            LocalizationSettings.SelectedLocaleChanged += HandleSelectedLocaleChanged;

            var initialization = LocalizationSettings.InitializationOperation;
            if (initialization.IsDone)
            {
                HandleLocalizationInitialized(initialization);
                return;
            }

            initialization.Completed += HandleLocalizationInitialized;
        }

        // an empty code goes back to the automatic choice
        public void Select(string localeCode) => _settings.Change(SettingsCategory.Game, values => values.LanguageCode = localeCode ?? string.Empty);

        // the code a choice is saved under; the pseudo-locale shares English's code, so it gets its own
        public string GetCode(Locale locale) => locale is PseudoLocale ? _languageSettings.PseudoLocaleCode : locale.Identifier.Code;

        public string GetDisplayName(Locale locale)
        {
            if (locale is PseudoLocale) return locale.LocaleName;

            var culture = locale.Identifier.CultureInfo;
            if (culture == null || string.IsNullOrEmpty(culture.NativeName)) return locale.LocaleName;

            // some languages write their own name in lower case ("français"), which looks wrong as a menu option
            string nativeName = culture.NativeName;
            return char.ToUpper(nativeName[0], culture) + nativeName.Substring(1);
        }

        private void HandleLocalizationInitialized(AsyncOperationHandle<LocalizationSettings> initialization)
        {
            if (_isDisposed) return;
            if (initialization.Status != AsyncOperationStatus.Succeeded)
            {
                EUtils.Logger.LogWarning($"[LanguageService] Localization did not load, the language stays as it is. {initialization.OperationException?.Message}");
                return;
            }

            CollectLocales();
            CollectPreferredCodes();
            _isReady = true;
            ApplyLanguage();
            OnReady?.Invoke();
        }

        private void CollectLocales()
        {
            bool isPseudoLocaleListed = Debug.isDebugBuild || _languageSettings.IsPseudoLocaleInReleaseBuilds;
            foreach (var locale in LocalizationSettings.AvailableLocales.Locales)
            {
                if (locale == null) continue;

                bool isPseudoLocale = locale is PseudoLocale;
                if (isPseudoLocale && !isPseudoLocaleListed) continue;

                _locales.Add(locale);
                _selectableCodes.Add(GetCode(locale));
                // automatic picks never land on the pseudo-locale
                if (!isPseudoLocale) _automaticCodes.Add(GetCode(locale));
            }
        }

        private void CollectPreferredCodes()
        {
            if (_languageSettings.TryGetLocaleCode(_platformLanguageSource.PlatformLanguage, out string platformCode)) _preferredCodes.Add(platformCode);

            if (Application.systemLanguage == SystemLanguage.Unknown) return;

            string systemCode = new LocaleIdentifier(Application.systemLanguage).Code;
            if (!string.IsNullOrEmpty(systemCode)) _preferredCodes.Add(systemCode);
        }

        private void ApplyLanguage()
        {
            string code = LanguageResolver.Resolve(SavedCode, _preferredCodes, _selectableCodes, _automaticCodes, _languageSettings.FallbackLocaleCode);
            int index = _selectableCodes.IndexOf(code);
            if (index < 0) return;

            var locale = _locales[index];
            if (LocalizationSettings.SelectedLocale != locale) LocalizationSettings.SelectedLocale = locale;
        }

        private void HandleSelectedLocaleChanged(Locale locale) => OnLanguageChanged?.Invoke();

        private void HandleSettingsChanged(SettingsCategory category)
        {
            if (category == SettingsCategory.Game && _isReady) ApplyLanguage();
        }

        public void Dispose()
        {
            _isDisposed = true;
            _settings.OnChanged -= HandleSettingsChanged;
            LocalizationSettings.SelectedLocaleChanged -= HandleSelectedLocaleChanged;
        }
    }
}
