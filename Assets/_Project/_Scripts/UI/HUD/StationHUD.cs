using DG.Tweening;
using Project.Assets._Project._Scripts.Languages;
using Project.Assets._Project._Scripts.UI.Shared;
using Reflex.Attributes;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;

namespace Project.Assets._Project._Scripts.UI.HUD
{
    // Objective stations on the gameplay HUD: the done/total count and a short message when one completes, for everyone;
    // markers over unfinished stations; and the local runner's hold hint when one is in reach.
    // The hold progress itself shows on GameHUD's rescue ring.
    public class StationHUD : MonoBehaviour
    {
        [Inject] private readonly GameHUDState _state;
        [Inject] private readonly LanguageService _languageService;
        [SerializeField] private FadePanel _countPanel;
        [SerializeField] private TMP_Text _countText;
        // {completed} of {total} stations
        [SerializeField] private LocalizedString _countFormat = new("UI_HUD", "Station.Count");
        [SerializeField] private FadePanel _completedPanel;
        [SerializeField] private TMP_Text _completedText;
        // {seconds} is the whole seconds taken off the round
        [SerializeField] private LocalizedString _completedFormat = new("UI_HUD", "Station.Completed");
        // when the round was already at its minimum and nothing was taken off
        [SerializeField] private LocalizedString _completedWithoutCutText = new("UI_HUD", "Station.CompletedNoCut");
        [SerializeField, Min(0f)] private float _completedShownDurationInSeconds = 2.5f;
        // holds a KeyHintText, so the key follows the live binding
        [SerializeField] private FadePanel _hintPanel;
        [SerializeField] private RevealMarkerLayer _markers;

        private readonly Dictionary<string, object> _textArguments = new();
        private Tween _completedHideTween;

        private void Start()
        {
            _state.OnStationCountsChanged += HandleStationCountsChanged;
            _state.OnStationHintChanged += HandleStationHintChanged;
            _state.OnStationMarkersChanged += HandleStationMarkersChanged;
            _state.OnStationCompleted += HandleStationCompleted;
            _languageService.OnLanguageChanged += HandleStationCountsChanged;
            // values set before this scene's UI started
            HandleStationCountsChanged();
            HandleStationHintChanged();
            HandleStationMarkersChanged();
        }

        private void HandleStationCountsChanged()
        {
            TogglePanel(_countPanel, _state.IsStationCountShown);
            if (!_state.IsStationCountShown) return;

            _textArguments.Clear();
            _textArguments["completed"] = _state.StationsCompleted;
            _textArguments["total"] = _state.StationsTotal;
            _countText.text = _countFormat.GetLocalizedString(_textArguments);
        }

        private void HandleStationHintChanged() => TogglePanel(_hintPanel, _state.IsStationHintShown);

        private void HandleStationMarkersChanged() => _markers.ShowMarkers(_state.StationMarkerPositions);

        private void HandleStationCompleted(float appliedCutInSeconds)
        {
            int seconds = Mathf.RoundToInt(appliedCutInSeconds);
            _completedText.text = seconds > 0 ? FormatCompleted(seconds) : _completedWithoutCutText.GetLocalizedString();
            _completedPanel.Show();

            _completedHideTween?.Kill();
            _completedHideTween = DOVirtual.DelayedCall(_completedShownDurationInSeconds, _completedPanel.Hide);
        }

        private string FormatCompleted(int seconds)
        {
            _textArguments.Clear();
            _textArguments["seconds"] = seconds;
            return _completedFormat.GetLocalizedString(_textArguments);
        }

        private static void TogglePanel(FadePanel panel, bool isShown)
        {
            if (panel.IsShown == isShown) return;

            if (isShown) panel.Show();
            else panel.Hide();
        }

        private void OnDestroy()
        {
            _state.OnStationCountsChanged -= HandleStationCountsChanged;
            _state.OnStationHintChanged -= HandleStationHintChanged;
            _state.OnStationMarkersChanged -= HandleStationMarkersChanged;
            _state.OnStationCompleted -= HandleStationCompleted;
            _languageService.OnLanguageChanged -= HandleStationCountsChanged;
            _completedHideTween?.Kill();
        }
    }
}
