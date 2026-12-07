using Project.Assets._Project._Scripts.Languages;
using Project.Assets._Project._Scripts.Networking;
using Project.Assets._Project._Scripts.UI.Shared;
using Reflex.Attributes;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.UI;

namespace Project.Assets._Project._Scripts.UI.HUD
{
    // Host Lobby screen: the lobby options, then Create and Join hosts with them
    public class HostLobbyHUD : MonoBehaviour
    {
        [Inject] private readonly MainMenuState _state;
        [Inject] private readonly LobbyConfigData _lobbyConfigData;
        [Inject] private readonly IMapCatalog _mapCatalog;
        [Inject] private readonly LanguageService _languageService;
        [SerializeField] private FadePanel _panel;
        [SerializeField] private Transform _container;
        [SerializeField] private TextInputRow _textInputRowPrefab;
        [SerializeField] private ChoiceRow _choiceRowPrefab;
        [SerializeField] private Button _createButton;
        [SerializeField] private Button _backButton;
        [SerializeField] private LocalizedString _nameLabel = new("UI_Menus", "HostLobby.Name");
        [SerializeField] private LocalizedString _modeLabel = new("UI_Menus", "HostLobby.Mode");
        [SerializeField] private LocalizedString _visibilityLabel = new("UI_Menus", "HostLobby.Visibility");
        [SerializeField] private LocalizedString _maxPlayersLabel = new("UI_Menus", "HostLobby.MaxPlayers");
        [SerializeField] private LocalizedString _mapLabel = new("UI_Menus", "HostLobby.DefaultMap");
        [SerializeField] private LocalizedString _roundLengthLabel = new("UI_Menus", "HostLobby.RoundLength");
        [SerializeField] private LocalizedString _hideTimeLabel = new("UI_Menus", "HostLobby.HideTime");
        [SerializeField] private LocalizedString _classicLabel = new("UI_Menus", "Lobby.Mode.Classic");
        [SerializeField] private LocalizedString _infectionLabel = new("UI_Menus", "Lobby.Mode.Infection");
        [SerializeField] private LocalizedString _publicLabel = new("UI_Menus", "Lobby.Visibility.Public");
        [SerializeField] private LocalizedString _friendsOnlyLabel = new("UI_Menus", "Lobby.Visibility.FriendsOnly");
        [SerializeField] private LocalizedString _privateLabel = new("UI_Menus", "Lobby.Visibility.Private");
        // smart string, {count} is the max players
        [SerializeField] private LocalizedString _maxPlayersFormat = new("UI_Menus", "HostLobby.MaxPlayersFormat");
        // {0} is minutes:seconds
        [SerializeField] private string _durationFormat = "{0}";

        private readonly List<GameMode> _modeOptions = new() { GameMode.Classic, GameMode.Infection };
        private readonly List<LobbyVisibility> _visibilityOptions = new() { LobbyVisibility.Public, LobbyVisibility.FriendsOnly, LobbyVisibility.Private };
        private readonly List<int> _maxPlayerOptions = new();
        private readonly List<float> _hideDurationOptions = new();
        private readonly List<float> _roundDurationOptions = new();
        private readonly List<string> _labelBuffer = new();
        private readonly Dictionary<string, object> _formatArguments = new();
        // kept apart from _labelBuffer, so the picked map's name is known when the list changes
        private readonly List<string> _mapLabels = new();
        private readonly List<List<Selectable>> _navigationRows = new();
        private TextInputRow _nameRow;
        private ChoiceRow _modeRow;
        private ChoiceRow _visibilityRow;
        private ChoiceRow _maxPlayersRow;
        private ChoiceRow _mapRow;
        private ChoiceRow _roundLengthRow;
        private ChoiceRow _hideTimeRow;
        private bool _isBuilt;
        // the default name as last shown, so a language change only replaces a name the player hasn't edited
        private string _shownDefaultName;

        private void Start()
        {
            _state.OnScreenChanged += HandleScreenChanged;
            _mapCatalog.OnChanged += HandleMapCatalogChanged;
            _languageService.OnLanguageChanged += HandleLanguageChanged;
            _createButton.onClick.AddListener(Create);
            _backButton.onClick.AddListener(Back);
            HandleScreenChanged(_state.CurrentScreen, _state.CurrentScreen);
        }

        private void HandleScreenChanged(MainMenuScreen previous, MainMenuScreen current)
        {
            bool isOpen = current == MainMenuScreen.HostLobby;
            if (isOpen == _panel.IsShown) return;

            if (isOpen) Open();
            else _panel.Hide();
        }

        // Workshop maps can arrive after the rows were built; the picked map stays picked while it's still listed
        private void HandleMapCatalogChanged()
        {
            if (!_isBuilt) return;

            string pickedMapName = _mapRow.Index < _mapLabels.Count ? _mapLabels[_mapRow.Index] : null;
            FillMapLabels();
            _mapRow.Setup(_mapLabel.GetLocalizedString(), _mapLabels);
            _mapRow.SetIndexWithoutNotify(Mathf.Max(0, _mapLabels.IndexOf(pickedMapName)));
        }

        private void HandleLanguageChanged()
        {
            if (!_isBuilt) return;

            FillMapLabels();
            RefreshLabels();
        }

        private void Open()
        {
            if (!_isBuilt) Build();
            _panel.Show();
            LinkNavigation();
            // a gamepad has no cursor, so navigation needs a focused row to start from
            _nameRow.Selectable.Select();
        }

        // Rows are built once, so edits stay while the player goes back and forth; their texts come from RefreshLabels
        private void Build()
        {
            _isBuilt = true;
            var defaults = _lobbyConfigData.CreateDefault();
            _lobbyConfigData.GetMaxPlayerOptions(_maxPlayerOptions);
            _lobbyConfigData.GetRoundDurationOptions(_roundDurationOptions);
            _lobbyConfigData.GetHideDurationOptions(_hideDurationOptions);
            FillMapLabels();

            _nameRow = Instantiate(_textInputRowPrefab, _container);
            _modeRow = Instantiate(_choiceRowPrefab, _container);
            _visibilityRow = Instantiate(_choiceRowPrefab, _container);
            _maxPlayersRow = Instantiate(_choiceRowPrefab, _container);
            _mapRow = Instantiate(_choiceRowPrefab, _container);
            _roundLengthRow = Instantiate(_choiceRowPrefab, _container);
            _hideTimeRow = Instantiate(_choiceRowPrefab, _container);
            RefreshLabels();

            _nameRow.SetTextWithoutNotify(_shownDefaultName);
            // the field may cut a long translation, so what it holds is what counts as unedited
            _shownDefaultName = _nameRow.Text;
            _modeRow.SetIndexWithoutNotify(Mathf.Max(0, _modeOptions.IndexOf(defaults.Mode)));
            _visibilityRow.SetIndexWithoutNotify(_visibilityOptions.IndexOf(defaults.Visibility));
            _maxPlayersRow.SetIndexWithoutNotify(LobbyConfigData.FindClosestIndex(_maxPlayerOptions, defaults.MaxPlayers));
            _mapRow.SetIndexWithoutNotify(defaults.MapIndex);
            _roundLengthRow.SetIndexWithoutNotify(LobbyConfigData.FindClosestIndex(_roundDurationOptions, defaults.RoundDurationInSeconds));
            _hideTimeRow.SetIndexWithoutNotify(LobbyConfigData.FindClosestIndex(_hideDurationOptions, defaults.HideDurationInSeconds));
        }

        // ChoiceRow.Setup keeps the picked index, so a language change leaves every choice as it was
        private void RefreshLabels()
        {
            string defaultName = _lobbyConfigData.GetDefaultName();
            _nameRow.Setup(_nameLabel.GetLocalizedString(), defaultName, _lobbyConfigData.MaxNameLength);
            if (_shownDefaultName == null) _shownDefaultName = defaultName;
            else if (_nameRow.Text == _shownDefaultName)
            {
                _nameRow.SetTextWithoutNotify(defaultName);
                _shownDefaultName = _nameRow.Text;
            }

            _labelBuffer.Clear();
            foreach (var mode in _modeOptions) _labelBuffer.Add(GetModeLabel(mode).GetLocalizedString());
            _modeRow.Setup(_modeLabel.GetLocalizedString(), _labelBuffer);

            _labelBuffer.Clear();
            foreach (var visibility in _visibilityOptions) _labelBuffer.Add(GetVisibilityLabel(visibility).GetLocalizedString());
            _visibilityRow.Setup(_visibilityLabel.GetLocalizedString(), _labelBuffer);

            _labelBuffer.Clear();
            foreach (var maxPlayers in _maxPlayerOptions)
            {
                _formatArguments["count"] = maxPlayers;
                _labelBuffer.Add(_maxPlayersFormat.GetLocalizedString(_formatArguments));
            }
            _maxPlayersRow.Setup(_maxPlayersLabel.GetLocalizedString(), _labelBuffer);

            _mapRow.Setup(_mapLabel.GetLocalizedString(), _mapLabels);
            SetupDurationRow(_roundLengthRow, _roundLengthLabel, _roundDurationOptions);
            SetupDurationRow(_hideTimeRow, _hideTimeLabel, _hideDurationOptions);
        }

        private void FillMapLabels()
        {
            _mapLabels.Clear();
            for (int i = 0; i < _mapCatalog.MapCount; i++) _mapLabels.Add(_mapCatalog.GetMapDisplayName(i));
        }

        private void SetupDurationRow(ChoiceRow row, LocalizedString label, List<float> options)
        {
            _labelBuffer.Clear();
            foreach (var option in options) _labelBuffer.Add(string.Format(_durationFormat, EUtils.Format.MinutesSeconds(option)));
            row.Setup(label.GetLocalizedString(), _labelBuffer);
        }

        private LocalizedString GetModeLabel(GameMode mode) => mode switch
        {
            GameMode.Infection => _infectionLabel,
            _ => _classicLabel
        };

        private LocalizedString GetVisibilityLabel(LobbyVisibility visibility) => visibility switch
        {
            LobbyVisibility.FriendsOnly => _friendsOnlyLabel,
            LobbyVisibility.Private => _privateLabel,
            _ => _publicLabel
        };

        // the option rows, then create and back
        private void LinkNavigation()
        {
            _navigationRows.Clear();
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)_container);
            EUtils.UI.AddNavigationRows(_container, _navigationRows);
            _navigationRows.Add(new List<Selectable> { _createButton, _backButton });
            EUtils.UI.LinkNavigation(_navigationRows);
        }

        // The option lists are never empty (a range always holds its min), so the row indices are valid
        private void Create()
        {
            var config = new LobbyConfig
            {
                Name = LobbyConfig.ToName(_lobbyConfigData.SanitizeName(_nameRow.Text)),
                Visibility = _visibilityOptions[_visibilityRow.Index],
                Mode = _modeOptions[_modeRow.Index],
                MaxPlayers = _maxPlayerOptions[_maxPlayersRow.Index],
                MapIndex = _mapRow.Index,
                RoundDurationInSeconds = _roundDurationOptions[_roundLengthRow.Index],
                HideDurationInSeconds = _hideDurationOptions[_hideTimeRow.Index]
            };
            _state.RequestHost(config);
        }

        private void Back() => _state.ShowScreen(MainMenuScreen.Main);

        private void OnDestroy()
        {
            _state.OnScreenChanged -= HandleScreenChanged;
            _mapCatalog.OnChanged -= HandleMapCatalogChanged;
            _languageService.OnLanguageChanged -= HandleLanguageChanged;
            _createButton.onClick.RemoveListener(Create);
            _backButton.onClick.RemoveListener(Back);
        }
    }
}
