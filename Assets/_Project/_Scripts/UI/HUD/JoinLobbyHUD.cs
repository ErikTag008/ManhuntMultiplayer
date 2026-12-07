using Cysharp.Threading.Tasks;
using Project.Assets._Project._Scripts.Languages;
using Project.Assets._Project._Scripts.Networking;
using Project.Assets._Project._Scripts.UI.Shared;
using Reflex.Attributes;
using System.Collections.Generic;
using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization;
using UnityEngine.UI;

namespace Project.Assets._Project._Scripts.UI.HUD
{
    // Join Lobby screen: a filtered, sorted list of the lobbies the directory finds (refreshed while open) and a join-by-address field
    public class JoinLobbyHUD : MonoBehaviour
    {
        [Inject] private readonly MainMenuState _state;
        [Inject] private readonly ILobbyDirectory _lobbyDirectory;
        [Inject] private readonly IMapCatalog _mapCatalog;
        [Inject] private readonly LobbyConfigData _lobbyConfigData;
        [Inject] private readonly ConnectionSettings _connectionSettings;
        [Inject] private readonly LanguageService _languageService;
        [SerializeField] private FadePanel _panel;
        [SerializeField] private Transform _filterContainer;
        [SerializeField] private Transform _listContainer;
        [SerializeField] private ChoiceRow _choiceRowPrefab;
        [SerializeField] private ToggleRow _toggleRowPrefab;
        [SerializeField] private LobbyListRow _lobbyRowPrefab;
        [SerializeField] private TextInputRow _addressRow;
        [SerializeField] private Button _joinButton;
        [SerializeField] private Button _refreshButton;
        [SerializeField] private Button _backButton;
        [SerializeField] private TMP_Text _listStatusText;
        [SerializeField, Min(0.5f)] private float _autoRefreshIntervalInSeconds = 5f;
        [SerializeField, Min(1)] private int _addressCharacterLimit = 64;
        [SerializeField] private LocalizedString _distanceLabel = new("UI_Menus", "JoinLobby.Distance");
        // in LobbySearchDistance order
        [SerializeField] private LocalizedString[] _distanceOptionLabels =
        {
            new("UI_Menus", "JoinLobby.Distance.Close"),
            new("UI_Menus", "JoinLobby.Distance.Nearby"),
            new("UI_Menus", "JoinLobby.Distance.Far"),
            new("UI_Menus", "JoinLobby.Distance.Worldwide")
        };
        [SerializeField] private LobbySearchDistance _defaultDistance = LobbySearchDistance.Default;
        [SerializeField] private LocalizedString _regionLabel = new("UI_Menus", "JoinLobby.Region");
        [SerializeField] private LocalizedString _mapLabel = new("UI_Menus", "JoinLobby.Map");
        [SerializeField] private LocalizedString _minLobbySizeLabel = new("UI_Menus", "JoinLobby.LobbySize");
        [SerializeField] private LocalizedString _visibilityLabel = new("UI_Menus", "HostLobby.Visibility");
        [SerializeField] private LocalizedString _sortLabel = new("UI_Menus", "JoinLobby.SortBy");
        [SerializeField] private LocalizedString _hideFullLabel = new("UI_Menus", "JoinLobby.HideFull");
        [SerializeField] private LocalizedString _hideInProgressLabel = new("UI_Menus", "JoinLobby.HideInProgress");
        [SerializeField] private LocalizedString _anyLabel = new("UI_Menus", "JoinLobby.Any");
        [SerializeField] private LocalizedString _publicLabel = new("UI_Menus", "Lobby.Visibility.Public");
        [SerializeField] private LocalizedString _friendsOnlyLabel = new("UI_Menus", "Lobby.Visibility.FriendsOnly");
        [SerializeField] private LocalizedString _sortByNameLabel = new("UI_Menus", "JoinLobby.Sort.Name");
        [SerializeField] private LocalizedString _sortByPlayersLabel = new("UI_Menus", "JoinLobby.Sort.Players");
        [SerializeField] private LocalizedString _sortByPingLabel = new("UI_Menus", "JoinLobby.Sort.Ping");
        // smart string, {count} is the max players
        [SerializeField] private LocalizedString _minLobbySizeFormat = new("UI_Menus", "JoinLobby.MinLobbySizeFormat");
        [SerializeField] private LocalizedString _addressLabel = new("UI_Menus", "JoinLobby.Address");
        // the join field's hint in Steam mode; Local mode shows the default address instead
        [SerializeField] private LocalizedString _lobbyCodeHint = new("UI_Menus", "JoinLobby.LobbyCodeHint");
        // {0} players, {1} max players
        [SerializeField] private string _playersFormat = "{0}/{1}";
        // smart string, {map} is the map name
        [SerializeField] private LocalizedString _inProgressMapFormat = new("UI_Menus", "JoinLobby.InProgressMapFormat");
        // smart string, {ping} in ms, {region}
        [SerializeField] private LocalizedString _pingFormat = new("UI_Menus", "JoinLobby.PingFormat");
        // {0} region, for lobbies without a ping
        [SerializeField] private string _unknownPingFormat = "{0}";
        [SerializeField] private LocalizedString _searchingText = new("UI_Menus", "JoinLobby.Searching");
        [SerializeField] private LocalizedString _noLobbiesText = new("UI_Menus", "JoinLobby.NoLobbies");
        // smart string, {shown} and {found} lobbies
        [SerializeField] private LocalizedString _lobbyCountFormat = new("UI_Menus", "JoinLobby.LobbyCountFormat");

        private readonly List<LobbyListing> _foundLobbies = new();
        private readonly List<LobbyListing> _shownLobbies = new();
        private readonly List<LobbyListRow> _rows = new();
        private readonly List<string> _regionOptions = new();
        // LobbyMapKey per filter option, and each option's name when it was built (a bundle map's title never changes with the language)
        private readonly List<string> _mapOptions = new();
        private readonly List<string> _mapOptionNames = new();
        private readonly List<int> _minLobbySizeOptions = new();
        private readonly List<string> _labelBuffer = new();
        // one per call site: the row formats run inside ShowLobbies, the status and option formats apart from it
        private readonly Dictionary<string, object> _rowArguments = new();
        private readonly Dictionary<string, object> _textArguments = new();
        private readonly List<List<Selectable>> _navigationRows = new();
        private ChoiceRow _distanceRow;
        private ChoiceRow _regionRow;
        private ChoiceRow _mapRow;
        private ChoiceRow _minLobbySizeRow;
        private ChoiceRow _visibilityRow;
        private ChoiceRow _sortRow;
        private ToggleRow _hideFullRow;
        private ToggleRow _hideInProgressRow;
        private LobbyListFilter _filter;
        private LobbySortOrder _sortOrder;
        private LobbySearchDistance _distance;
        private CancellationTokenSource _refreshCTS;
        private bool _isBuilt;
        private bool _hasFetched;

        private ChoiceRow FirstFilterRow => _distanceRow != null ? _distanceRow : _regionRow;

        private void Start()
        {
            _state.OnScreenChanged += HandleScreenChanged;
            _state.OnBusyChanged += HandleBusyChanged;
            _joinButton.onClick.AddListener(JoinByAddress);
            _refreshButton.onClick.AddListener(StartRefreshing);
            _backButton.onClick.AddListener(Back);
            _languageService.OnLanguageChanged += HandleLanguageChanged;
            RefreshAddressLabel();
            HandleScreenChanged(_state.CurrentScreen, _state.CurrentScreen);
        }

        private void HandleScreenChanged(MainMenuScreen previous, MainMenuScreen current)
        {
            bool isOpen = current == MainMenuScreen.JoinLobby;
            if (isOpen == _panel.IsShown) return;

            if (isOpen) Open();
            else Close();
        }

        private void Open()
        {
            if (!_isBuilt) Build();
            _panel.Show();
            _hasFetched = false;
            ShowLobbies();
            // a gamepad has no cursor, so navigation needs a focused row to start from
            FirstFilterRow.Selectable.Select();
            StartRefreshing();
        }

        private void Close()
        {
            StopRefreshing();
            _panel.Hide();
        }

        // the rows' texts come from RefreshLabels, so they follow the language
        private void Build()
        {
            _isBuilt = true;

            // only directories that search by distance (Steam) get the row; a change needs a new search, not just a new filter
            _distance = _defaultDistance;
            if (_lobbyDirectory.HasSearchDistance)
            {
                _distanceRow = Instantiate(_choiceRowPrefab, _filterContainer);
                _distanceRow.OnIndexChanged += ChangeDistance;
            }

            _regionOptions.Clear();
            _regionOptions.Add(null);
            _regionRow = Instantiate(_choiceRowPrefab, _filterContainer);
            _regionRow.OnIndexChanged += index => ChangeFilter((ref LobbyListFilter filter) => filter.Region = _regionOptions[index]);

            _mapOptions.Clear();
            _mapOptionNames.Clear();
            _mapOptions.Add(null);
            _mapOptionNames.Add(null);
            for (int i = 0; i < _mapCatalog.MapCount; i++)
            {
                _mapOptions.Add(_mapCatalog.GetMapKey(i));
                _mapOptionNames.Add(_mapCatalog.GetMapDisplayName(i));
            }
            _mapRow = Instantiate(_choiceRowPrefab, _filterContainer);
            _mapRow.OnIndexChanged += index => ChangeFilter((ref LobbyListFilter filter) => filter.MapKey = _mapOptions[index]);

            _lobbyConfigData.GetMaxPlayerOptions(_minLobbySizeOptions);
            _minLobbySizeOptions.Insert(0, 0);
            _minLobbySizeRow = Instantiate(_choiceRowPrefab, _filterContainer);
            _minLobbySizeRow.OnIndexChanged += index => ChangeFilter((ref LobbyListFilter filter) => filter.MinLobbySize = _minLobbySizeOptions[index]);

            _visibilityRow = Instantiate(_choiceRowPrefab, _filterContainer);
            _visibilityRow.OnIndexChanged += index => ChangeFilter((ref LobbyListFilter filter) => filter.Visibility = (LobbyVisibilityFilter)index);

            _sortRow = Instantiate(_choiceRowPrefab, _filterContainer);
            _sortRow.OnIndexChanged += ChangeSortOrder;

            _hideFullRow = CreateToggleRow();
            _hideFullRow.OnToggled += isOn => ChangeFilter((ref LobbyListFilter filter) => filter.IsHidingFull = isOn);
            _hideInProgressRow = CreateToggleRow();
            _hideInProgressRow.OnToggled += isOn => ChangeFilter((ref LobbyListFilter filter) => filter.IsHidingInProgress = isOn);

            RefreshLabels();
            _distanceRow?.SetIndexWithoutNotify((int)_defaultDistance);
        }

        // ChoiceRow.Setup keeps the picked index, so a language change leaves every filter as it was
        private void RefreshLabels()
        {
            if (_distanceRow != null)
            {
                _labelBuffer.Clear();
                foreach (var label in _distanceOptionLabels) _labelBuffer.Add(label.GetLocalizedString());
                _distanceRow.Setup(_distanceLabel.GetLocalizedString(), _labelBuffer);
            }

            _regionRow.Setup(_regionLabel.GetLocalizedString(), BuildRegionLabels());

            var anyLabel = _anyLabel.GetLocalizedString();
            _labelBuffer.Clear();
            _labelBuffer.Add(anyLabel);
            // named from each option's own key, since the catalog may have changed since setup
            for (int i = 1; i < _mapOptions.Count; i++) _labelBuffer.Add(GetMapName(_mapOptions[i], _mapOptionNames[i]));
            _mapRow.Setup(_mapLabel.GetLocalizedString(), _labelBuffer);

            _labelBuffer.Clear();
            foreach (var size in _minLobbySizeOptions) _labelBuffer.Add(size > 0 ? FormatMinLobbySize(size) : anyLabel);
            _minLobbySizeRow.Setup(_minLobbySizeLabel.GetLocalizedString(), _labelBuffer);

            // in LobbyVisibilityFilter order
            _labelBuffer.Clear();
            _labelBuffer.Add(anyLabel);
            _labelBuffer.Add(_publicLabel.GetLocalizedString());
            _labelBuffer.Add(_friendsOnlyLabel.GetLocalizedString());
            _visibilityRow.Setup(_visibilityLabel.GetLocalizedString(), _labelBuffer);

            // in LobbySortOrder order
            _labelBuffer.Clear();
            _labelBuffer.Add(_sortByNameLabel.GetLocalizedString());
            _labelBuffer.Add(_sortByPlayersLabel.GetLocalizedString());
            _labelBuffer.Add(_sortByPingLabel.GetLocalizedString());
            _sortRow.Setup(_sortLabel.GetLocalizedString(), _labelBuffer);

            _hideFullRow.Setup(_hideFullLabel.GetLocalizedString());
            _hideInProgressRow.Setup(_hideInProgressLabel.GetLocalizedString());
        }

        private string FormatMinLobbySize(int size)
        {
            _textArguments.Clear();
            _textArguments["count"] = size;
            return _minLobbySizeFormat.GetLocalizedString(_textArguments);
        }

        private void RefreshAddressLabel()
        {
            var hint = _connectionSettings.ResolvedMode == ConnectionMode.Steam ? _lobbyCodeHint.GetLocalizedString() : _connectionSettings.Address;
            _addressRow.Setup(_addressLabel.GetLocalizedString(), hint, _addressCharacterLimit);
        }

        private void HandleLanguageChanged()
        {
            RefreshAddressLabel();
            if (!_isBuilt) return;

            RefreshLabels();
            ShowLobbies();
        }

        private ToggleRow CreateToggleRow()
        {
            var row = Instantiate(_toggleRowPrefab, _filterContainer);
            row.SetIsOnWithoutNotify(false);
            return row;
        }

        private delegate void FilterChange(ref LobbyListFilter filter);

        private void ChangeFilter(FilterChange change)
        {
            change(ref _filter);
            ShowLobbies();
        }

        private void ChangeDistance(int index)
        {
            _distance = (LobbySearchDistance)index;
            StartRefreshing();
        }

        private void ChangeSortOrder(int index)
        {
            _sortOrder = (LobbySortOrder)index;
            ShowLobbies();
        }

        private void StartRefreshing()
        {
            StopRefreshing();
            _refreshCTS = new();
            RefreshLoop(_refreshCTS.Token).Forget();
        }

        private void StopRefreshing()
        {
            _refreshCTS?.Cancel();
            _refreshCTS?.Dispose();
            _refreshCTS = null;
        }

        // the menu runs in real time
        private async UniTaskVoid RefreshLoop(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                await _lobbyDirectory.FetchLobbies(_distance, _foundLobbies, token);
                _hasFetched = true;
                RefreshRegionOptions();
                ShowLobbies();
                await UniTask.WaitForSeconds(_autoRefreshIntervalInSeconds, ignoreTimeScale: true, cancellationToken: token);
            }
        }

        // Any, then every region seen; the picked one stays listed while no lobby reports it, so the filter never changes by itself
        private void RefreshRegionOptions()
        {
            var selectedRegion = _regionOptions[_regionRow.Index];
            _regionOptions.Clear();
            _regionOptions.Add(null);
            foreach (var lobby in _foundLobbies)
            {
                if (!string.IsNullOrEmpty(lobby.Region) && !_regionOptions.Contains(lobby.Region)) _regionOptions.Add(lobby.Region);
            }
            if (selectedRegion != null && !_regionOptions.Contains(selectedRegion)) _regionOptions.Add(selectedRegion);

            _regionRow.Setup(_regionLabel.GetLocalizedString(), BuildRegionLabels());
            _regionRow.SetIndexWithoutNotify(_regionOptions.IndexOf(selectedRegion));
        }

        private List<string> BuildRegionLabels()
        {
            var anyLabel = _anyLabel.GetLocalizedString();
            _labelBuffer.Clear();
            foreach (var region in _regionOptions) _labelBuffer.Add(region ?? anyLabel);
            return _labelBuffer;
        }

        private void ShowLobbies()
        {
            LobbyListFilter.Apply(_foundLobbies, _filter, _sortOrder, _shownLobbies);
            for (int i = 0; i < _shownLobbies.Count; i++)
            {
                var row = i < _rows.Count ? _rows[i] : CreateLobbyRow();
                ShowLobby(row, i, _shownLobbies[i]);
            }
            for (int i = _shownLobbies.Count; i < _rows.Count; i++) _rows[i].gameObject.SetActive(false);

            _listStatusText.text = GetListStatus();
            LinkNavigation();
            RestoreFocusIfLost();
        }

        // a refresh can hide or fill the focused row, and a failed join can leave nothing focused; a gamepad needs a target again
        private void RestoreFocusIfLost()
        {
            if (!_panel.IsShown || _state.IsBusy) return;

            var eventSystem = EventSystem.current;
            if (eventSystem == null || IsUsable(eventSystem.currentSelectedGameObject)) return;

            var firstRow = _rows.Find(row => row.gameObject.activeInHierarchy && row.Selectable.interactable);
            if (firstRow != null) firstRow.Selectable.Select();
            else FirstFilterRow.Selectable.Select();
        }

        // the selectable's own flag, not IsInteractable: the busy overlay turns the whole menu off for a moment, which isn't lost focus
        private static bool IsUsable(GameObject target) =>
            target != null && target.activeInHierarchy && (!target.TryGetComponent(out Selectable selectable) || selectable.interactable);

        private void HandleBusyChanged(bool isBusy)
        {
            if (!isBusy) RestoreFocusIfLost();
        }

        private LobbyListRow CreateLobbyRow()
        {
            var row = Instantiate(_lobbyRowPrefab, _listContainer);
            row.OnClicked += JoinListedLobby;
            _rows.Add(row);
            return row;
        }

        // full lobbies stay visible but can't be picked (the host would turn the player away); joining one in progress watches its round
        private void ShowLobby(LobbyListRow row, int index, LobbyListing lobby)
        {
            var lobbyMapName = GetMapName(lobby);
            var mapName = lobby.IsInProgress ? FormatInProgressMap(lobbyMapName) : lobbyMapName;
            var ping = lobby.HasPing ? FormatPing(lobby.PingInMilliseconds, lobby.Region) : string.Format(_unknownPingFormat, lobby.Region);
            row.gameObject.SetActive(true);
            row.Setup(index, lobby.Name, lobby.HostName, mapName, string.Format(_playersFormat, lobby.PlayerCount, lobby.MaxPlayers), ping);
            row.ToggleInteractable(!lobby.IsFull);
        }

        // a built-in map in this player's language; a bundle map (or an advert without a key) as the host named it
        private string GetMapName(LobbyListing lobby) => GetMapName(lobby.MapKey, lobby.MapName);

        private string GetMapName(string mapKey, string fallbackName) =>
            LobbyMapKey.TryGetBuiltInIndex(mapKey, out int builtInIndex) ? _mapCatalog.GetBuiltInMapName(builtInIndex) : fallbackName;

        private string FormatInProgressMap(string mapName)
        {
            _rowArguments.Clear();
            _rowArguments["map"] = mapName;
            return _inProgressMapFormat.GetLocalizedString(_rowArguments);
        }

        private string FormatPing(int pingInMilliseconds, string region)
        {
            _rowArguments.Clear();
            _rowArguments["ping"] = pingInMilliseconds;
            _rowArguments["region"] = region;
            return _pingFormat.GetLocalizedString(_rowArguments);
        }

        private string GetListStatus()
        {
            if (!_hasFetched) return _searchingText.GetLocalizedString();
            if (_shownLobbies.Count == 0) return _noLobbiesText.GetLocalizedString();

            _textArguments.Clear();
            _textArguments["shown"] = _shownLobbies.Count;
            _textArguments["found"] = _foundLobbies.Count;
            return _lobbyCountFormat.GetLocalizedString(_textArguments);
        }

        // filters, then the lobby list, then the address row, then refresh and back
        private void LinkNavigation()
        {
            _navigationRows.Clear();
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)_filterContainer);
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)_listContainer);
            EUtils.UI.AddNavigationRows(_filterContainer, _navigationRows);
            EUtils.UI.AddNavigationRows(_listContainer, _navigationRows);
            _navigationRows.Add(new List<Selectable> { _addressRow.Selectable, _joinButton });
            _navigationRows.Add(new List<Selectable> { _refreshButton, _backButton });
            EUtils.UI.LinkNavigation(_navigationRows);
        }

        private void JoinListedLobby(int index)
        {
            if (index < 0 || index >= _shownLobbies.Count) return;
            var lobby = _shownLobbies[index];
            _state.RequestJoin(lobby.JoinTarget);
        }

        private void JoinByAddress() => _state.RequestJoin(_addressRow.Text);

        private void Back() => _state.ShowScreen(MainMenuScreen.Main);

        private void OnDestroy()
        {
            StopRefreshing();
            _state.OnScreenChanged -= HandleScreenChanged;
            _state.OnBusyChanged -= HandleBusyChanged;
            _languageService.OnLanguageChanged -= HandleLanguageChanged;
            _joinButton.onClick.RemoveListener(JoinByAddress);
            _refreshButton.onClick.RemoveListener(StartRefreshing);
            _backButton.onClick.RemoveListener(Back);
            foreach (var row in _rows) row.OnClicked -= JoinListedLobby;
        }
    }
}
