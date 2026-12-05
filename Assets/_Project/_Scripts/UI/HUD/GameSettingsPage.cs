using Project.Assets._Project._Scripts.Languages;
using Project.Assets._Project._Scripts.Settings;
using Project.Assets._Project._Scripts.UI.Shared;
using Reflex.Attributes;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Localization;

namespace Project.Assets._Project._Scripts.UI.HUD
{
    // Game tab: language, mouse and gamepad look sensitivity per axis, invert Y and the crosshair
    public class GameSettingsPage : MonoBehaviour
    {
        private const int AutomaticLanguageIndex = 0;

        [Inject] private readonly GameSettingsService _settings;
        [Inject] private readonly LanguageService _languageService;
        [SerializeField] private Transform _container;
        [SerializeField] private ChoiceRow _choiceRowPrefab;
        [SerializeField] private SliderRow _sliderRowPrefab;
        [SerializeField] private ToggleRow _toggleRowPrefab;
        [SerializeField] private string _mouseXLabel = "Mouse sensitivity X";
        [SerializeField] private string _mouseYLabel = "Mouse sensitivity Y";
        [SerializeField] private string _gamepadXLabel = "Gamepad sensitivity X";
        [SerializeField] private string _gamepadYLabel = "Gamepad sensitivity Y";
        [SerializeField] private string _invertYLabel = "Invert look Y";
        [SerializeField] private string _crosshairLabel = "Show crosshair";
        [SerializeField] private string _sensitivityFormat = "{0:0.00}x";
        [SerializeField] private LocalizedString _languageLabel = new("UI_Menus", "Settings.Language");
        // the first language option: Steam's game language, then the system language
        [SerializeField] private LocalizedString _automaticLanguageText = new("UI_Menus", "Settings.Language.Automatic");

        private readonly List<string> _languageOptions = new();
        private ChoiceRow _languageRow;
        private string _languageLabelText = string.Empty;
        private string _automaticLanguageOption = string.Empty;
        private SliderRow _mouseXRow;
        private SliderRow _mouseYRow;
        private SliderRow _gamepadXRow;
        private SliderRow _gamepadYRow;
        private ToggleRow _invertYRow;
        private ToggleRow _crosshairRow;
        private bool _isBuilt;

        private void OnEnable()
        {
            if (!_isBuilt) Build();
            _settings.OnChanged += HandleSettingsChanged;
            _languageService.OnReady += HandleLanguagesReady;
            // both fire once at once with the current text, then again on every language change
            _languageLabel.StringChanged += HandleLanguageLabelChanged;
            _automaticLanguageText.StringChanged += HandleAutomaticLanguageTextChanged;
            // the locales may have loaded while the page was hidden
            RefreshLanguageOptions();
            Refresh();
        }

        private void Build()
        {
            _isBuilt = true;
            _languageRow = Instantiate(_choiceRowPrefab, _container);
            _languageRow.OnIndexChanged += HandleLanguageIndexChanged;

            _mouseXRow = CreateSensitivityRow(_mouseXLabel, (values, sensitivity) => values.MouseSensitivityX = sensitivity);
            _mouseYRow = CreateSensitivityRow(_mouseYLabel, (values, sensitivity) => values.MouseSensitivityY = sensitivity);
            _gamepadXRow = CreateSensitivityRow(_gamepadXLabel, (values, sensitivity) => values.GamepadSensitivityX = sensitivity);
            _gamepadYRow = CreateSensitivityRow(_gamepadYLabel, (values, sensitivity) => values.GamepadSensitivityY = sensitivity);

            _invertYRow = CreateToggleRow(_invertYLabel, (values, isOn) => values.IsLookYInverted = isOn);
            _crosshairRow = CreateToggleRow(_crosshairLabel, (values, isOn) => values.IsCrosshairShown = isOn);
        }

        private ToggleRow CreateToggleRow(string label, Action<GameSettingsValues, bool> apply)
        {
            var row = Instantiate(_toggleRowPrefab, _container);
            row.Setup(label);
            row.OnToggled += isOn => _settings.Change(SettingsCategory.Game, values => apply(values, isOn));
            return row;
        }

        private SliderRow CreateSensitivityRow(string label, Action<GameSettingsValues, float> apply)
        {
            var data = _settings.Data;
            var row = Instantiate(_sliderRowPrefab, _container);
            row.Setup(label, data.MinSensitivity, data.MaxSensitivity, false, sensitivity => string.Format(_sensitivityFormat, sensitivity));
            row.OnValueChanged += sensitivity => _settings.Change(SettingsCategory.Game, values => apply(values, sensitivity));
            return row;
        }

        private void RefreshLanguageOptions()
        {
            _languageOptions.Clear();
            _languageOptions.Add(_automaticLanguageOption);
            foreach (var locale in _languageService.Locales) _languageOptions.Add(_languageService.GetDisplayName(locale));

            _languageRow.Setup(_languageLabelText, _languageOptions);
            RefreshLanguageIndex();
        }

        private void RefreshLanguageIndex()
        {
            _languageRow.SetIndexWithoutNotify(FindSavedLanguageIndex());
        }

        // the automatic option when nothing is saved or the saved locale is gone
        private int FindSavedLanguageIndex()
        {
            string savedCode = _languageService.SavedCode;
            if (string.IsNullOrEmpty(savedCode)) return AutomaticLanguageIndex;

            var locales = _languageService.Locales;
            for (int i = 0; i < locales.Count; i++)
            {
                if (_languageService.GetCode(locales[i]) == savedCode) return i + 1;
            }

            return AutomaticLanguageIndex;
        }

        private void HandleLanguageIndexChanged(int index)
        {
            var locales = _languageService.Locales;
            if (index == AutomaticLanguageIndex || index > locales.Count)
            {
                _languageService.Select(string.Empty);
                return;
            }

            _languageService.Select(_languageService.GetCode(locales[index - 1]));
        }

        private void HandleLanguagesReady() => RefreshLanguageOptions();

        private void HandleLanguageLabelChanged(string text)
        {
            _languageLabelText = text;
            _languageRow.SetLabel(text);
        }

        private void HandleAutomaticLanguageTextChanged(string text)
        {
            _automaticLanguageOption = text;
            RefreshLanguageOptions();
        }

        private void HandleSettingsChanged(SettingsCategory category)
        {
            if (category == SettingsCategory.Game) Refresh();
        }

        private void Refresh()
        {
            var values = _settings.Values;
            RefreshLanguageIndex();
            _mouseXRow.SetValueWithoutNotify(values.MouseSensitivityX);
            _mouseYRow.SetValueWithoutNotify(values.MouseSensitivityY);
            _gamepadXRow.SetValueWithoutNotify(values.GamepadSensitivityX);
            _gamepadYRow.SetValueWithoutNotify(values.GamepadSensitivityY);
            _invertYRow.SetIsOnWithoutNotify(values.IsLookYInverted);
            _crosshairRow.SetIsOnWithoutNotify(values.IsCrosshairShown);
        }

        private void OnDisable()
        {
            _settings.OnChanged -= HandleSettingsChanged;
            _languageService.OnReady -= HandleLanguagesReady;
            _languageLabel.StringChanged -= HandleLanguageLabelChanged;
            _automaticLanguageText.StringChanged -= HandleAutomaticLanguageTextChanged;
        }
    }
}
