using Project.Assets._Project._Scripts.Languages;
using Project.Assets._Project._Scripts.Settings;
using Project.Assets._Project._Scripts.UI.Shared;
using Project.Assets._Project._Scripts.Voice;
using Reflex.Attributes;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Localization;

namespace Project.Assets._Project._Scripts.UI.HUD
{
    // Audio tab: master, music, SFX, UI and voice volume, shown in percent, the microphone and push-to-talk switches,
    // and a mute switch per player whose voice can be heard (none outside a session). Moving the Effects or Interface slider
    // plays a sample through that slider's mixer group, so the new level can be heard.
    public class AudioSettingsPage : MonoBehaviour
    {
        private const float PercentScale = 100f;

        [Inject] private readonly GameSettingsService _settings;
        [Inject] private readonly VoiceMuteList _muteList;
        [Inject] private readonly LanguageService _languageService;
        [SerializeField] private Transform _container;
        [SerializeField] private SliderRow _sliderRowPrefab;
        [SerializeField] private ToggleRow _toggleRowPrefab;
        [SerializeField] private VolumePreviewData _previewData;
        // routed to the SFX and UI mixer groups
        [SerializeField] private AudioSource _effectsPreviewSource;
        [SerializeField] private AudioSource _interfacePreviewSource;
        [SerializeField] private LocalizedString _masterLabel = new("UI_Menus", "Settings.Audio.Master");
        [SerializeField] private LocalizedString _musicLabel = new("UI_Menus", "Settings.Audio.Music");
        [SerializeField] private LocalizedString _sfxLabel = new("UI_Menus", "Settings.Audio.Effects");
        [SerializeField] private LocalizedString _uiLabel = new("UI_Menus", "Settings.Audio.Interface");
        [SerializeField] private LocalizedString _voiceLabel = new("UI_Menus", "Settings.Audio.Voice");
        [SerializeField] private LocalizedString _micLabel = new("UI_Menus", "Settings.Audio.Microphone");
        [SerializeField] private LocalizedString _pushToTalkLabel = new("UI_Menus", "Settings.Audio.PushToTalk");
        // {name} is the player's name
        [SerializeField] private LocalizedString _muteLabelFormat = new("UI_Menus", "Settings.Audio.Mute");
        [SerializeField] private string _percentFormat = "{0:0}%";

        private readonly List<ToggleRow> _muteRows = new();
        private readonly Dictionary<string, object> _textArguments = new();
        private SliderRow _masterRow;
        private SliderRow _musicRow;
        private SliderRow _sfxRow;
        private SliderRow _uiRow;
        private SliderRow _voiceRow;
        private ToggleRow _micRow;
        private ToggleRow _pushToTalkRow;
        private bool _isBuilt;
        private float _nextPreviewTime;

        private void OnEnable()
        {
            if (!_isBuilt) Build();
            _settings.OnChanged += HandleSettingsChanged;
            _muteList.OnPeersChanged += RebuildMuteRows;
            _languageService.OnLanguageChanged += HandleLanguageChanged;
            RefreshLabels();
            Refresh();
            RebuildMuteRows();
        }

        private void Build()
        {
            _isBuilt = true;
            _masterRow = CreateRow((values, volume) => values.MasterVolume = volume);
            _musicRow = CreateRow((values, volume) => values.MusicVolume = volume);
            _sfxRow = CreateRow((values, volume) => values.SfxVolume = volume);
            _sfxRow.OnValueChanged += _ => PlayPreview(_effectsPreviewSource, false);
            _uiRow = CreateRow((values, volume) => values.UiVolume = volume);
            _uiRow.OnValueChanged += _ => PlayPreview(_interfacePreviewSource, true);
            _voiceRow = CreateRow((values, volume) => values.VoiceVolume = volume);
            _micRow = CreateToggleRow((values, isOn) => values.IsMicOn = isOn);
            _pushToTalkRow = CreateToggleRow((values, isOn) => values.IsPushToTalk = isOn);
        }

        // labels come from RefreshLabels, so they follow the language
        private SliderRow CreateRow(Action<GameSettingsValues, float> apply)
        {
            var row = Instantiate(_sliderRowPrefab, _container);
            row.Setup(string.Empty, 0f, 1f, false, volume => string.Format(_percentFormat, volume * PercentScale));
            row.OnValueChanged += volume => _settings.Change(SettingsCategory.Audio, values => apply(values, volume));
            return row;
        }

        private ToggleRow CreateToggleRow(Action<GameSettingsValues, bool> apply)
        {
            var row = Instantiate(_toggleRowPrefab, _container);
            row.OnToggled += isOn => _settings.Change(SettingsCategory.Audio, values => apply(values, isOn));
            return row;
        }

        private void RefreshLabels()
        {
            _masterRow.SetLabel(_masterLabel.GetLocalizedString());
            _musicRow.SetLabel(_musicLabel.GetLocalizedString());
            _sfxRow.SetLabel(_sfxLabel.GetLocalizedString());
            _uiRow.SetLabel(_uiLabel.GetLocalizedString());
            _voiceRow.SetLabel(_voiceLabel.GetLocalizedString());
            _micRow.Setup(_micLabel.GetLocalizedString());
            _pushToTalkRow.Setup(_pushToTalkLabel.GetLocalizedString());
        }

        private void HandleLanguageChanged()
        {
            RefreshLabels();
            RebuildMuteRows();
        }

        // after the row's own handler, so the mixer already has the new level; rate-limited so a drag doesn't stack samples
        private void PlayPreview(AudioSource source, bool isInterface)
        {
            if (_previewData == null || source == null || Time.unscaledTime < _nextPreviewTime) return;

            var clip = isInterface ? _previewData.InterfaceSFX : _previewData.EffectsSFX;
            if (clip == null) return;

            _nextPreviewTime = Time.unscaledTime + _previewData.MinIntervalInSeconds;
            source.PlayOneShot(clip, isInterface ? _previewData.InterfaceSFXVolume : _previewData.EffectsSFXVolume);
        }

        // the mute rows always sit last, after the rows built once
        private void RebuildMuteRows()
        {
            foreach (var row in _muteRows) Destroy(row.gameObject);
            _muteRows.Clear();

            foreach (var peer in _muteList.Peers)
            {
                ulong clientId = peer.ClientId;
                var row = Instantiate(_toggleRowPrefab, _container);
                row.Setup(FormatMuteLabel(peer.DisplayName));
                row.SetIsOnWithoutNotify(_muteList.IsMuted(clientId));
                row.OnToggled += isMuted => _muteList.SetMuted(clientId, isMuted);
                _muteRows.Add(row);
            }
        }

        private string FormatMuteLabel(string playerName)
        {
            _textArguments.Clear();
            _textArguments["name"] = playerName;
            return _muteLabelFormat.GetLocalizedString(_textArguments);
        }

        private void HandleSettingsChanged(SettingsCategory category)
        {
            if (category == SettingsCategory.Audio) Refresh();
        }

        private void Refresh()
        {
            var values = _settings.Values;
            _masterRow.SetValueWithoutNotify(values.MasterVolume);
            _musicRow.SetValueWithoutNotify(values.MusicVolume);
            _sfxRow.SetValueWithoutNotify(values.SfxVolume);
            _uiRow.SetValueWithoutNotify(values.UiVolume);
            _voiceRow.SetValueWithoutNotify(values.VoiceVolume);
            _micRow.SetIsOnWithoutNotify(values.IsMicOn);
            _pushToTalkRow.SetIsOnWithoutNotify(values.IsPushToTalk);
        }

        private void OnDisable()
        {
            _settings.OnChanged -= HandleSettingsChanged;
            _muteList.OnPeersChanged -= RebuildMuteRows;
            _languageService.OnLanguageChanged -= HandleLanguageChanged;
        }
    }
}
