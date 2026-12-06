using DG.Tweening;
using Project.Assets._Project._Scripts.Languages;
using Project.Assets._Project._Scripts.Settings;
using Project.Assets._Project._Scripts.UI.Shared;
using Reflex.Attributes;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Localization;

namespace Project.Assets._Project._Scripts.UI.HUD
{
    // Role control hints on the gameplay HUD, in a bottom-centre stack: what the runner's ability does during the hide phase,
    // what a knocked runner can do, the spectator's switch keys, and the emote key for a moment when the hunt starts
    public class ControlHintsHUD : MonoBehaviour
    {
        [Inject] private readonly GameHUDState _state;
        [Inject] private readonly KeybindService _keybinds;
        [Inject] private readonly GameSettingsService _settings;
        [Inject] private readonly ControlSchemeState _controlScheme;
        [Inject] private readonly LanguageService _languageService;
        [SerializeField] private FadePanel _abilityHintPanel;
        [SerializeField] private TMP_Text _abilityHintText;
        // {name} is the ability's name, {description} what it does
        [SerializeField] private LocalizedString _abilityHintFormat = new("UI_HUD", "Hints.Ability");
        [SerializeField] private FadePanel _knockedHintPanel;
        [SerializeField] private TMP_Text _knockedHintText;
        [SerializeField] private LocalizedString _knockedHint = new("UI_HUD", "Hints.Knocked");
        [SerializeField] private FadePanel _spectateHintPanel;
        [SerializeField] private TMP_Text _spectateHintText;
        // {previous} and {next} are the keys
        [SerializeField] private LocalizedString _spectateHintFormat = new("UI_HUD", "Hints.Spectate");
        [SerializeField] private InputActionReference _spectatePreviousAction;
        [SerializeField] private InputActionReference _spectateNextAction;
        // holds a KeyHintText, so the key follows the live binding
        [SerializeField] private FadePanel _emoteHintPanel;
        [SerializeField, Min(0f)] private float _emoteHintShownDurationInSeconds = 5f;

        private readonly Dictionary<string, object> _textArguments = new();
        private RoundPhase _shownPhase;
        private Tween _emoteHintHideTween;
        private string _shownAbilityName;

        private void Start()
        {
            _state.OnAbilityChanged += RefreshAbilityHint;
            _state.OnRoundPhaseChanged += HandleRoundPhaseChanged;
            _state.OnBleedOutChanged += HandleBleedOutChanged;
            _state.OnSpectatingChanged += HandleSpectatingChanged;
            _state.OnGhostChanged += HideEmoteHintIfUnavailable;
            _settings.OnChanged += HandleSettingsChanged;
            _controlScheme.OnChanged += HandleControlSchemeChanged;
            _languageService.OnLanguageChanged += HandleLanguageChanged;
            RefreshStaticHintTexts();
            // values set before this scene's UI started; a hunt already running doesn't replay the emote hint
            _shownPhase = _state.RoundPhase;
            RefreshAbilityHint();
            RefreshKnockedHint();
            HandleSpectatingChanged();
        }

        private void HandleRoundPhaseChanged()
        {
            RefreshAbilityHint();
            var phase = _state.RoundPhase;
            if (phase == _shownPhase) return;

            _shownPhase = phase;
            if (phase == RoundPhase.Hunt) ShowEmoteHint();
            else HideEmoteHint();
        }

        // the ability is explained while there is time to read it, before the hunt; the slot keeps its name and key after
        private void RefreshAbilityHint()
        {
            bool isShown = _state.IsAbilityShown && _state.RoundPhase == RoundPhase.Hide && !_state.IsBleedOutShown
                && !string.IsNullOrEmpty(_state.AbilityDescription);
            // the ability updates every frame while it cools down; the text only needs a new string for a new ability
            if (isShown && _shownAbilityName != _state.AbilityName)
            {
                _shownAbilityName = _state.AbilityName;
                _textArguments.Clear();
                _textArguments["name"] = _state.AbilityName;
                _textArguments["description"] = _state.AbilityDescription;
                _abilityHintText.text = _abilityHintFormat.GetLocalizedString(_textArguments);
            }

            TogglePanel(_abilityHintPanel, isShown);
        }

        private void HandleBleedOutChanged()
        {
            RefreshKnockedHint();
            RefreshAbilityHint();
        }

        private void RefreshKnockedHint() => TogglePanel(_knockedHintPanel, _state.IsBleedOutShown);

        private void HandleSpectatingChanged()
        {
            TogglePanel(_spectateHintPanel, _state.IsSpectating);
            HideEmoteHintIfUnavailable();
        }

        private void ShowEmoteHint()
        {
            if (!CanEmote()) return;

            _emoteHintPanel.Show();
            _emoteHintHideTween?.Kill();
            _emoteHintHideTween = DOVirtual.DelayedCall(_emoteHintShownDurationInSeconds, HideEmoteHint);
        }

        private void HideEmoteHint()
        {
            _emoteHintHideTween?.Kill();
            if (_emoteHintPanel.IsShown) _emoteHintPanel.Hide();
        }

        // a player who turns ghost or starts spectating while the emote hint shows loses it
        private void HideEmoteHintIfUnavailable()
        {
            if (!CanEmote()) HideEmoteHint();
        }

        private bool CanEmote() => !_state.IsGhost && !_state.IsSpectating;

        private void RefreshSpectateHintText()
        {
            bool isGamepad = _controlScheme.IsGamepad;
            _textArguments.Clear();
            _textArguments["previous"] = _keybinds.GetDisplayText(_spectatePreviousAction, isGamepad);
            _textArguments["next"] = _keybinds.GetDisplayText(_spectateNextAction, isGamepad);
            _spectateHintText.text = _spectateHintFormat.GetLocalizedString(_textArguments);
        }

        private void RefreshStaticHintTexts()
        {
            _knockedHintText.text = _knockedHint.GetLocalizedString();
            RefreshSpectateHintText();
        }

        // forgets the shown ability so its hint is written again in the new language
        private void HandleLanguageChanged()
        {
            RefreshStaticHintTexts();
            _shownAbilityName = null;
            RefreshAbilityHint();
        }

        private void HandleSettingsChanged(SettingsCategory category)
        {
            if (category == SettingsCategory.Controls) RefreshSpectateHintText();
        }

        private void HandleControlSchemeChanged(bool _) => RefreshSpectateHintText();

        private static void TogglePanel(FadePanel panel, bool isShown)
        {
            if (panel.IsShown == isShown) return;

            if (isShown) panel.Show();
            else panel.Hide();
        }

        private void OnDestroy()
        {
            _state.OnAbilityChanged -= RefreshAbilityHint;
            _state.OnRoundPhaseChanged -= HandleRoundPhaseChanged;
            _state.OnBleedOutChanged -= HandleBleedOutChanged;
            _state.OnSpectatingChanged -= HandleSpectatingChanged;
            _state.OnGhostChanged -= HideEmoteHintIfUnavailable;
            _settings.OnChanged -= HandleSettingsChanged;
            _controlScheme.OnChanged -= HandleControlSchemeChanged;
            _languageService.OnLanguageChanged -= HandleLanguageChanged;
            _emoteHintHideTween?.Kill();
        }
    }
}
