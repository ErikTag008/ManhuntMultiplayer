using Project.Assets._Project._Scripts.Languages;
using Project.Assets._Project._Scripts.Settings;
using Reflex.Attributes;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Localization;

namespace Project.Assets._Project._Scripts.UI.Shared
{
    // A text that names an action's current key, e.g. "{0}: walk around"; follows rebinds and keyboard/gamepad switches
    public class KeyHintText : MonoBehaviour
    {
        [Inject] private readonly KeybindService _keybinds;
        [Inject] private readonly GameSettingsService _settings;
        [Inject] private readonly ControlSchemeState _controlScheme;
        [Inject] private readonly LanguageService _languageService;
        [SerializeField] private TMP_Text _text;
        [SerializeField] private InputActionReference _action;
        // {0} is the key
        [SerializeField] private string _format = "{0}";
        // optional: replaces the format above and follows the language; {0} is the key (not a smart string)
        [SerializeField] private LocalizedString _localizedFormat;

        private bool _hasStarted;
        // a format given through ChangeFormat wins over the localized one; its owner writes it again on a language change
        private bool _isFormatFromCode;

        private void Start()
        {
            _hasStarted = true;
            _settings.OnChanged += HandleSettingsChanged;
            _controlScheme.OnChanged += HandleControlSchemeChanged;
            _languageService.OnLanguageChanged += HandleLanguageChanged;
            ApplyLocalizedFormat();
            Refresh();
        }

        // e.g. the lobby hint flips between "walk around" and "open lobby menu"; before Start it only stores the format
        public void ChangeFormat(string format)
        {
            _isFormatFromCode = true;
            if (_format == format) return;

            _format = format;
            if (_hasStarted) Refresh();
        }

        private void HandleSettingsChanged(SettingsCategory category)
        {
            if (category == SettingsCategory.Controls) Refresh();
        }

        private void HandleControlSchemeChanged(bool _) => Refresh();

        private void HandleLanguageChanged()
        {
            if (!ApplyLocalizedFormat()) return;

            Refresh();
        }

        private bool ApplyLocalizedFormat()
        {
            if (_isFormatFromCode || _localizedFormat == null || _localizedFormat.IsEmpty) return false;

            _format = _localizedFormat.GetLocalizedString();
            return true;
        }

        private void Refresh() => _text.text = string.Format(_format, _keybinds.GetDisplayText(_action, _controlScheme.IsGamepad));

        private void OnDestroy()
        {
            _settings.OnChanged -= HandleSettingsChanged;
            _controlScheme.OnChanged -= HandleControlSchemeChanged;
            _languageService.OnLanguageChanged -= HandleLanguageChanged;
        }
    }
}
