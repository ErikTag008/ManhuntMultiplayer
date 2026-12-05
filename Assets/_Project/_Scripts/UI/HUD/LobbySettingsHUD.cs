using Project.Assets._Project._Scripts.Languages;
using Project.Assets._Project._Scripts.Networking;
using Project.Assets._Project._Scripts.UI.Shared;
using Reflex.Attributes;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization;
using UnityEngine.UI;

namespace Project.Assets._Project._Scripts.UI.HUD
{
    // Lobby menu: the session's LobbyConfig for everyone; the host can step the values while the lobby is still waiting
    public class LobbySettingsHUD : MonoBehaviour
    {
        [Inject] private readonly LobbyMenuState _state;
        [Inject] private readonly ActiveLobbyConfig _activeLobbyConfig;
        [Inject] private readonly LobbyConfigData _lobbyConfigData;
        [Inject] private readonly IMapCatalog _mapCatalog;
        [Inject] private readonly IUIManager _uiManager;
        [Inject] private readonly LanguageService _languageService;
        [SerializeField] private Transform _container;
        [SerializeField] private ChoiceRow _choiceRowPrefab;
        [SerializeField] private TMP_Text _lobbyNameText;
        // a gamepad steps left out of the rows into the ability list
        [SerializeField] private OptionList _leftNeighbourList;
        // the buttons under the rows (ready up, start game): a gamepad steps down from the last row onto the nearest
        // shown one, and they link to each other left to right
        [SerializeField] private List<Selectable> _belowNeighbours = new();
        [SerializeField] private LocalizedString _modeLabel = new("UI_Lobby", "LobbySettings.Mode");
        [SerializeField] private LocalizedString _mapLabel = new("UI_Lobby", "LobbySettings.DefaultMap");
        [SerializeField] private LocalizedString _maxPlayersLabel = new("UI_Lobby", "LobbySettings.MaxPlayers");
        [SerializeField] private LocalizedString _roundLengthLabel = new("UI_Lobby", "LobbySettings.RoundLength");
        [SerializeField] private LocalizedString _hideTimeLabel = new("UI_Lobby", "LobbySettings.HideTime");
        [SerializeField] private LocalizedString _visibilityLabel = new("UI_Lobby", "LobbySettings.Visibility");
        [SerializeField] private LocalizedString _classicLabel = new("UI_Lobby", "LobbySettings.Mode.Classic");
        [SerializeField] private LocalizedString _infectionLabel = new("UI_Lobby", "LobbySettings.Mode.Infection");
        [SerializeField] private LocalizedString _publicLabel = new("UI_Lobby", "LobbySettings.Visibility.Public");
        [SerializeField] private LocalizedString _friendsOnlyLabel = new("UI_Lobby", "LobbySettings.Visibility.FriendsOnly");
        [SerializeField] private LocalizedString _privateLabel = new("UI_Lobby", "LobbySettings.Visibility.Private");
        // {count} is the max player count
        [SerializeField] private LocalizedString _maxPlayersFormat = new("UI_Lobby", "LobbySettings.MaxPlayersValue");
        // {duration} is minutes:seconds
        [SerializeField] private LocalizedString _durationFormat = new("UI_Lobby", "LobbySettings.Duration");

        private readonly List<GameMode> _modeOptions = new() { GameMode.Classic, GameMode.Infection };
        private readonly List<LobbyVisibility> _visibilityOptions = new() { LobbyVisibility.Public, LobbyVisibility.FriendsOnly, LobbyVisibility.Private };
        private readonly List<int> _maxPlayerOptions = new();
        private readonly List<float> _hideDurationOptions = new();
        private readonly List<float> _roundDurationOptions = new();
        private readonly List<string> _labelBuffer = new();
        private readonly List<List<Selectable>> _navigationRows = new();
        private readonly List<Selectable> _shownBelowNeighbours = new();
        private readonly Dictionary<string, object> _textArguments = new();
        private ChoiceRow _modeRow;
        private ChoiceRow _mapRow;
        private ChoiceRow _maxPlayersRow;
        private ChoiceRow _roundLengthRow;
        private ChoiceRow _hideTimeRow;
        private ChoiceRow _visibilityRow;
        private bool _isNavigationDirty;
        private int _navigationDirtyFrame;

        private void Start()
        {
            Build();
            _activeLobbyConfig.OnChanged += HandleConfigChanged;
            _mapCatalog.OnChanged += HandleMapCatalogChanged;
            _state.OnCanEditLobbySettingsChanged += HandleCanEditChanged;
            _state.OnOpenChanged += HandleOpenChanged;
            _state.OnChoiceChanged += MarkNavigationDirty;
            _state.OnAbilityOptionsChanged += MarkNavigationDirty;
            _state.OnMapOptionsChanged += MarkNavigationDirty;
            _uiManager.OnStartGameButtonVisibilityChanged += HandleStartGameButtonChanged;
            _uiManager.OnStartGameButtonAvailabilityChanged += HandleStartGameButtonChanged;
            _languageService.OnLanguageChanged += HandleLanguageChanged;
            ShowConfig(_activeLobbyConfig.Config);
            HandleCanEditChanged(_state.CanEditLobbySettings);
        }

        private void Build()
        {
            _lobbyConfigData.GetMaxPlayerOptions(_maxPlayerOptions);
            _lobbyConfigData.GetRoundDurationOptions(_roundDurationOptions);
            _lobbyConfigData.GetHideDurationOptions(_hideDurationOptions);

            FillModeLabels();
            _modeRow = CreateChoiceRow(_modeLabel.GetLocalizedString());

            FillMapLabels();
            _mapRow = CreateChoiceRow(_mapLabel.GetLocalizedString());

            FillMaxPlayersLabels();
            _maxPlayersRow = CreateChoiceRow(_maxPlayersLabel.GetLocalizedString());

            FillDurationLabels(_roundDurationOptions);
            _roundLengthRow = CreateChoiceRow(_roundLengthLabel.GetLocalizedString());
            FillDurationLabels(_hideDurationOptions);
            _hideTimeRow = CreateChoiceRow(_hideTimeLabel.GetLocalizedString());

            FillVisibilityLabels();
            _visibilityRow = CreateChoiceRow(_visibilityLabel.GetLocalizedString());
        }

        // the rows are set up again in place, so they keep their picked index and navigation
        private void HandleLanguageChanged()
        {
            FillModeLabels();
            _modeRow.Setup(_modeLabel.GetLocalizedString(), _labelBuffer);
            FillMapLabels();
            _mapRow.Setup(_mapLabel.GetLocalizedString(), _labelBuffer);
            FillMaxPlayersLabels();
            _maxPlayersRow.Setup(_maxPlayersLabel.GetLocalizedString(), _labelBuffer);
            FillDurationLabels(_roundDurationOptions);
            _roundLengthRow.Setup(_roundLengthLabel.GetLocalizedString(), _labelBuffer);
            FillDurationLabels(_hideDurationOptions);
            _hideTimeRow.Setup(_hideTimeLabel.GetLocalizedString(), _labelBuffer);
            FillVisibilityLabels();
            _visibilityRow.Setup(_visibilityLabel.GetLocalizedString(), _labelBuffer);
        }

        private void FillModeLabels()
        {
            _labelBuffer.Clear();
            foreach (var mode in _modeOptions) _labelBuffer.Add(GetModeLabel(mode));
        }

        private void FillMaxPlayersLabels()
        {
            _labelBuffer.Clear();
            foreach (var maxPlayers in _maxPlayerOptions)
            {
                _textArguments.Clear();
                _textArguments["count"] = maxPlayers;
                _labelBuffer.Add(_maxPlayersFormat.GetLocalizedString(_textArguments));
            }
        }

        private void FillDurationLabels(List<float> options)
        {
            _labelBuffer.Clear();
            foreach (var option in options)
            {
                _textArguments.Clear();
                _textArguments["duration"] = EUtils.Format.MinutesSeconds(option);
                _labelBuffer.Add(_durationFormat.GetLocalizedString(_textArguments));
            }
        }

        private void FillVisibilityLabels()
        {
            _labelBuffer.Clear();
            foreach (var visibility in _visibilityOptions) _labelBuffer.Add(GetVisibilityLabel(visibility));
        }

        private void FillMapLabels()
        {
            _labelBuffer.Clear();
            for (int i = 0; i < _mapCatalog.MapCount; i++) _labelBuffer.Add(_mapCatalog.GetMapDisplayName(i));
        }

        // a client may get the host's map list after this menu was built
        private void HandleMapCatalogChanged()
        {
            FillMapLabels();
            _mapRow.Setup(_mapLabel.GetLocalizedString(), _labelBuffer);
            _mapRow.SetIndexWithoutNotify(_activeLobbyConfig.Config.MapIndex);
        }

        private ChoiceRow CreateChoiceRow(string label)
        {
            var row = Instantiate(_choiceRowPrefab, _container);
            row.Setup(label, _labelBuffer);
            row.OnIndexChanged += HandleRowChanged;
            return row;
        }

        private string GetModeLabel(GameMode mode) => mode switch
        {
            GameMode.Infection => _infectionLabel.GetLocalizedString(),
            _ => _classicLabel.GetLocalizedString()
        };

        private string GetVisibilityLabel(LobbyVisibility visibility) => visibility switch
        {
            LobbyVisibility.FriendsOnly => _friendsOnlyLabel.GetLocalizedString(),
            LobbyVisibility.Private => _privateLabel.GetLocalizedString(),
            _ => _publicLabel.GetLocalizedString()
        };

        private void HandleConfigChanged(LobbyConfig config) => ShowConfig(config);

        private void ShowConfig(LobbyConfig config)
        {
            _lobbyNameText.text = config.Name.ToString();
            _modeRow.SetIndexWithoutNotify(Mathf.Max(0, _modeOptions.IndexOf(config.Mode)));
            _mapRow.SetIndexWithoutNotify(config.MapIndex);
            _maxPlayersRow.SetIndexWithoutNotify(LobbyConfigData.FindClosestIndex(_maxPlayerOptions, config.MaxPlayers));
            _roundLengthRow.SetIndexWithoutNotify(LobbyConfigData.FindClosestIndex(_roundDurationOptions, config.RoundDurationInSeconds));
            _hideTimeRow.SetIndexWithoutNotify(LobbyConfigData.FindClosestIndex(_hideDurationOptions, config.HideDurationInSeconds));
            _visibilityRow.SetIndexWithoutNotify(Mathf.Max(0, _visibilityOptions.IndexOf(config.Visibility)));
        }

        // The host applies the change at once; a rejected one (e.g. fewer max players than joined) leaves the config as it was
        private void HandleRowChanged(int _)
        {
            var config = _activeLobbyConfig.Config;
            config.Mode = _modeOptions[_modeRow.Index];
            config.MapIndex = _mapRow.Index;
            config.MaxPlayers = _maxPlayerOptions[_maxPlayersRow.Index];
            config.RoundDurationInSeconds = _roundDurationOptions[_roundLengthRow.Index];
            config.HideDurationInSeconds = _hideDurationOptions[_hideTimeRow.Index];
            config.Visibility = _visibilityOptions[_visibilityRow.Index];
            _state.RequestLobbyConfigChange(config);
            ShowConfig(_activeLobbyConfig.Config);
        }

        private void HandleCanEditChanged(bool canEdit)
        {
            _modeRow.ToggleEditable(canEdit);
            _mapRow.ToggleEditable(canEdit);
            _maxPlayersRow.ToggleEditable(canEdit);
            _roundLengthRow.ToggleEditable(canEdit);
            _hideTimeRow.ToggleEditable(canEdit);
            _visibilityRow.ToggleEditable(canEdit);
            if (!canEdit) FocusAbilityListIfInRows();
            MarkNavigationDirty();
        }

        // the arrows the host had focused just disappeared, so a gamepad needs a target again
        private void FocusAbilityListIfInRows()
        {
            var eventSystem = EventSystem.current;
            if (eventSystem == null || eventSystem.currentSelectedGameObject == null) return;
            if (eventSystem.currentSelectedGameObject.transform.IsChildOf(_container)) _leftNeighbourList.FocusSelected();
        }

        private void HandleOpenChanged(bool isOpen)
        {
            if (isOpen) MarkNavigationDirty();
        }

        private void MarkNavigationDirty()
        {
            _isNavigationDirty = true;
            _navigationDirtyFrame = Time.frameCount;
        }

        private void HandleStartGameButtonChanged(bool _) => MarkNavigationDirty();

        // a frame after the change: rebuilt option lists have destroyed their old buttons and laid out the new ones by then,
        // so the links (and the map vote found above the bottom buttons) never point at a button that is going away
        private void LateUpdate()
        {
            if (!_isNavigationDirty || Time.frameCount == _navigationDirtyFrame) return;

            _isNavigationDirty = false;
            LinkNavigation();
        }

        private void LinkNavigation()
        {
            _navigationRows.Clear();
            // the neighbours above the bottom buttons are found by position, so every rebuilt list must be laid out first
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)_container);
            EUtils.UI.AddNavigationRows(_container, _navigationRows);
            EUtils.UI.LinkNavigation(_navigationRows);

            var leftTarget = _leftNeighbourList.GetSelectedSelectable();
            foreach (var row in _navigationRows)
            {
                var navigation = row[0].navigation;
                navigation.selectOnLeft = leftTarget;
                row[0].navigation = navigation;
            }

            LinkBelowNeighbours(leftTarget, _navigationRows.Count > 0 ? _navigationRows[^1] : null);
        }

        // the rows link to each other explicitly, so without this the last row's arrows lead nowhere going down
        private void LinkBelowNeighbours(Selectable leftTarget, List<Selectable> lastRow)
        {
            _shownBelowNeighbours.Clear();
            foreach (var neighbour in _belowNeighbours)
            {
                if (neighbour != null && neighbour.gameObject.activeInHierarchy && neighbour.interactable) _shownBelowNeighbours.Add(neighbour);
            }

            _shownBelowNeighbours.Sort((a, b) => a.transform.position.x.CompareTo(b.transform.position.x));
            for (int i = 0; i < _shownBelowNeighbours.Count; i++)
            {
                var neighbour = _shownBelowNeighbours[i];
                neighbour.navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnLeft = i > 0 ? _shownBelowNeighbours[i - 1] : leftTarget,
                    selectOnRight = i < _shownBelowNeighbours.Count - 1 ? _shownBelowNeighbours[i + 1] : null,
                    selectOnUp = FindAbove(neighbour, leftTarget, lastRow)
                };
            }

            if (lastRow == null) return;

            foreach (var selectable in lastRow)
            {
                var navigation = selectable.navigation;
                navigation.selectOnDown = FindNearest(_shownBelowNeighbours, selectable);
                selectable.navigation = navigation;
            }
        }

        // whatever sits right above (the map vote over the middle buttons, the last row's arrows over ready up);
        // with nothing found, the last row, or the ability list for a guest, who has no arrows
        private static Selectable FindAbove(Selectable from, Selectable leftTarget, List<Selectable> lastRow)
        {
            var above = from.FindSelectable(Vector3.up);
            if (above != null) return above;

            return lastRow != null ? FindNearest(lastRow, from) : leftTarget;
        }

        private static Selectable FindNearest(List<Selectable> candidates, Selectable from)
        {
            Selectable nearest = null;
            float nearestDistance = float.MaxValue;
            foreach (var candidate in candidates)
            {
                float distance = Vector3.Distance(candidate.transform.position, from.transform.position);
                if (distance >= nearestDistance) continue;

                nearest = candidate;
                nearestDistance = distance;
            }

            return nearest;
        }

        private void OnDestroy()
        {
            _activeLobbyConfig.OnChanged -= HandleConfigChanged;
            _mapCatalog.OnChanged -= HandleMapCatalogChanged;
            _state.OnCanEditLobbySettingsChanged -= HandleCanEditChanged;
            _state.OnOpenChanged -= HandleOpenChanged;
            _state.OnChoiceChanged -= MarkNavigationDirty;
            _state.OnAbilityOptionsChanged -= MarkNavigationDirty;
            _state.OnMapOptionsChanged -= MarkNavigationDirty;
            _uiManager.OnStartGameButtonVisibilityChanged -= HandleStartGameButtonChanged;
            _uiManager.OnStartGameButtonAvailabilityChanged -= HandleStartGameButtonChanged;
            _languageService.OnLanguageChanged -= HandleLanguageChanged;
            if (_modeRow != null) _modeRow.OnIndexChanged -= HandleRowChanged;
            if (_mapRow != null) _mapRow.OnIndexChanged -= HandleRowChanged;
            if (_maxPlayersRow != null) _maxPlayersRow.OnIndexChanged -= HandleRowChanged;
            if (_roundLengthRow != null) _roundLengthRow.OnIndexChanged -= HandleRowChanged;
            if (_hideTimeRow != null) _hideTimeRow.OnIndexChanged -= HandleRowChanged;
            if (_visibilityRow != null) _visibilityRow.OnIndexChanged -= HandleRowChanged;
        }
    }
}
