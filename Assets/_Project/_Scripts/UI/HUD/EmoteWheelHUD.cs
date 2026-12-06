using Project.Assets._Project._Scripts.Languages;
using Project.Assets._Project._Scripts.UI.Shared;
using Reflex.Attributes;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;

namespace Project.Assets._Project._Scripts.UI.HUD
{
    // Draws the emote wheel while EmoteWheelState is open: one slice per emote around the centre, the aimed one highlighted,
    // and a centre label saying what letting go does.
    // Slices are pooled copies of an inactive template; extras are hidden.
    public class EmoteWheelHUD : MonoBehaviour
    {
        [Inject] private readonly EmoteWheelState _state;
        [Inject] private readonly LanguageService _languageService;
        [SerializeField] private FadePanel _panel;
        [SerializeField] private RectTransform _sliceArea;
        [SerializeField] private EmoteWheelSlice _sliceTemplate;
        [SerializeField] private float _radiusInPixels = 170f;
        [SerializeField] private TMP_Text _centreText;
        // {name} is the aimed emote's name
        [SerializeField] private LocalizedString _aimedFormat = new("UI_HUD", "Emote.Aimed");
        [SerializeField] private LocalizedString _cancelLabel = new("UI_HUD", "Emote.Cancel");

        private readonly List<EmoteWheelSlice> _slices = new();
        private readonly Dictionary<string, object> _textArguments = new();

        private void Start()
        {
            _state.OnOpenChanged += HandleOpenChanged;
            _state.OnHighlightChanged += HandleHighlightChanged;
            _languageService.OnLanguageChanged += HandleLanguageChanged;
            HandleOpenChanged(_state.IsOpen);
        }

        private void HandleOpenChanged(bool isOpen)
        {
            if (!isOpen)
            {
                _panel.Hide();
                return;
            }

            BuildSlices();
            HandleHighlightChanged(_state.HighlightedIndex);
            _panel.Show();
        }

        private void BuildSlices()
        {
            var options = _state.Options;
            for (int i = 0; i < options.Count; i++)
            {
                if (i == _slices.Count) _slices.Add(Instantiate(_sliceTemplate, _sliceArea));

                var slice = _slices[i];
                slice.gameObject.SetActive(true);
                slice.Show(options[i]);
                slice.RectTransform.anchoredPosition = EmoteWheelState.SliceDirection(i, options.Count) * _radiusInPixels;
            }

            for (int i = options.Count; i < _slices.Count; i++)
            {
                _slices[i].gameObject.SetActive(false);
            }
        }

        private void HandleHighlightChanged(int index)
        {
            for (int i = 0; i < _slices.Count; i++)
            {
                _slices[i].ToggleHighlight(i == index);
            }

            var options = _state.Options;
            bool isAimed = index >= 0 && index < options.Count;
            _centreText.text = isAimed ? FormatAimed(options[index].Label) : _cancelLabel.GetLocalizedString();
        }

        private string FormatAimed(string emoteName)
        {
            _textArguments.Clear();
            _textArguments["name"] = emoteName;
            return _aimedFormat.GetLocalizedString(_textArguments);
        }

        private void HandleLanguageChanged()
        {
            if (_state.IsOpen) HandleHighlightChanged(_state.HighlightedIndex);
        }

        private void OnDestroy()
        {
            _state.OnOpenChanged -= HandleOpenChanged;
            _state.OnHighlightChanged -= HandleHighlightChanged;
            _languageService.OnLanguageChanged -= HandleLanguageChanged;
        }
    }
}
