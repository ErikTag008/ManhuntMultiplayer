using Project.Assets._Project._Scripts.Languages;
using Project.Assets._Project._Scripts.Settings;
using Reflex.Attributes;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;

namespace Project.Assets._Project._Scripts.UI.Shared
{
    // Says how to turn a DragRotateArea: drag with the mouse, or its turn axis' current gamepad binding
    public class DragRotateHintText : MonoBehaviour
    {
        [Inject] private readonly ControlSchemeState _controlScheme;
        [Inject] private readonly LanguageService _languageService;
        [SerializeField] private TMP_Text _text;
        [SerializeField] private DragRotateArea _rotateArea;
        [SerializeField] private LocalizedString _pointerHint = new("UI_Lobby", "Customize.DragRotate.Pointer");
        // {0} is the turn binding, e.g. "LT/RT" (not a smart string)
        [SerializeField] private LocalizedString _gamepadHintFormat = new("UI_Lobby", "Customize.DragRotate.Gamepad");

        private void Start()
        {
            _controlScheme.OnChanged += HandleControlSchemeChanged;
            _languageService.OnLanguageChanged += Refresh;
            Refresh();
        }

        private void HandleControlSchemeChanged(bool _) => Refresh();

        private void Refresh() =>
            _text.text = _controlScheme.IsGamepad ? string.Format(_gamepadHintFormat.GetLocalizedString(), _rotateArea.TurnBindingText) : _pointerHint.GetLocalizedString();

        private void OnDestroy()
        {
            _controlScheme.OnChanged -= HandleControlSchemeChanged;
            _languageService.OnLanguageChanged -= Refresh;
        }
    }
}
