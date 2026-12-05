using Project.Assets._Project._Scripts.Languages;
using Project.Assets._Project._Scripts.UI.Shared;
using Reflex.Attributes;
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization;
using UnityEngine.UI;

namespace Project.Assets._Project._Scripts.UI.HUD
{
    // Host-only page of the pause menu: the other players, each with a Kick button behind a confirm.
    // The confirm is the pause menu's own dialog, so it has to sit above this page in the hierarchy.
    public class PlayersMenuHUD : MonoBehaviour
    {
        [Inject] private readonly PlayersMenuState _state;
        [Inject] private readonly LanguageService _languageService;
        [SerializeField] private FadePanel _panel;
        [SerializeField] private Transform _listContainer;
        [SerializeField] private FriendInviteRow _rowPrefab;
        [SerializeField] private Button _closeButton;
        [SerializeField] private TMP_Text _listStatusText;
        [SerializeField] private ConfirmDialog _confirmDialog;
        [SerializeField] private LocalizedString _kickLabel = new("UI_Lobby", "Players.Kick");
        [SerializeField] private LocalizedString _noPlayersText = new("UI_Lobby", "Players.NoPlayers");
        // {name} is the player's name; the first when the kick also blocks a rejoin, the second when it only disconnects
        [SerializeField] private LocalizedString _kickMessageFormat = new("UI_Lobby", "Players.KickMessage");
        [SerializeField] private LocalizedString _kickWithoutBlockMessageFormat = new("UI_Lobby", "Players.KickMessageWithoutBlock");
        [SerializeField] private LocalizedString _kickConfirmLabel = new("UI_Lobby", "Players.KickConfirm");
        [SerializeField] private LocalizedString _kickCancelLabel = new("UI_Lobby", "Players.KickCancel");

        public event Action OnClosed;

        private readonly List<FriendInviteRow> _rows = new();
        private readonly List<List<Selectable>> _navigationRows = new();
        private readonly Dictionary<string, object> _textArguments = new();
        // a player picked in the confirm, by client id, so the list changing under the dialog can't kick someone else
        private ulong _pendingKickClientId;

        public bool IsOpen => _panel.IsShown;

        private void Start()
        {
            _state.OnPlayersChanged += HandlePlayersChanged;
            _confirmDialog.OnClosed += HandleConfirmClosed;
            _closeButton.onClick.AddListener(Close);
            _languageService.OnLanguageChanged += HandleLanguageChanged;
        }

        public void Open()
        {
            if (_panel.IsShown) return;

            _panel.Show();
            ShowPlayers();
            // a gamepad has no cursor, so navigation needs a focused button to start from
            FocusFirst();
        }

        public void Close()
        {
            if (!_panel.IsShown) return;

            _confirmDialog.Close();
            _panel.Hide();
            OnClosed?.Invoke();
        }

        // the confirm sits on top of this page; back closes it before the page
        public void Back()
        {
            if (_confirmDialog.IsOpen) _confirmDialog.Close();
            else Close();
        }

        private void HandlePlayersChanged()
        {
            if (!_panel.IsShown) return;

            // hosting ended (e.g. the session closed) while the page was open
            if (!_state.CanKick)
            {
                Close();
                return;
            }

            ShowPlayers();
            if (!_confirmDialog.IsOpen) RestoreFocusIfLost();
        }

        // an open confirm keeps its text until it is asked again
        private void HandleLanguageChanged()
        {
            if (_panel.IsShown) ShowPlayers();
        }

        private void ShowPlayers()
        {
            var players = _state.Players;
            string kickLabel = _kickLabel.GetLocalizedString();
            for (int i = 0; i < players.Count; i++)
            {
                var row = i < _rows.Count ? _rows[i] : CreateRow();
                row.gameObject.SetActive(true);
                row.Setup(i, players[i].Name, string.Empty, kickLabel, true);
                row.ChangeAvatar(null);
            }
            for (int i = players.Count; i < _rows.Count; i++) _rows[i].gameObject.SetActive(false);

            _listStatusText.gameObject.SetActive(players.Count == 0);
            _listStatusText.text = _noPlayersText.GetLocalizedString();
            LinkNavigation();
        }

        private FriendInviteRow CreateRow()
        {
            var row = Instantiate(_rowPrefab, _listContainer);
            row.OnClicked += AskToKick;
            _rows.Add(row);
            return row;
        }

        private void AskToKick(int index)
        {
            var players = _state.Players;
            if (index < 0 || index >= players.Count) return;

            _pendingKickClientId = players[index].ClientId;
            var format = _state.CanBlockRejoin ? _kickMessageFormat : _kickWithoutBlockMessageFormat;
            _textArguments.Clear();
            _textArguments["name"] = players[index].Name;
            _confirmDialog.Open(format.GetLocalizedString(_textArguments), Kick, _kickConfirmLabel.GetLocalizedString(), _kickCancelLabel.GetLocalizedString());
        }

        private void Kick() => _state.RequestKick(_pendingKickClientId);

        private void HandleConfirmClosed()
        {
            if (_panel.IsShown) FocusFirst();
        }

        // player rows, then the close button; explicit links keep a gamepad inside the list while it covers the menu
        private void LinkNavigation()
        {
            _navigationRows.Clear();
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)_listContainer);
            EUtils.UI.AddNavigationRows(_listContainer, _navigationRows);
            _navigationRows.Add(new List<Selectable> { _closeButton });
            EUtils.UI.LinkNavigation(_navigationRows);
        }

        private void RestoreFocusIfLost()
        {
            var eventSystem = EventSystem.current;
            if (eventSystem == null || IsUsable(eventSystem.currentSelectedGameObject)) return;

            FocusFirst();
        }

        private void FocusFirst()
        {
            var firstRow = _rows.Find(row => row.gameObject.activeInHierarchy);
            if (firstRow != null) firstRow.Selectable.Select();
            else _closeButton.Select();
        }

        // inside this page only: focus left on the pause menu behind it counts as lost
        private bool IsUsable(GameObject target) =>
            target != null && target.activeInHierarchy && target.transform.IsChildOf(transform);

        private void OnDestroy()
        {
            _state.OnPlayersChanged -= HandlePlayersChanged;
            _confirmDialog.OnClosed -= HandleConfirmClosed;
            _closeButton.onClick.RemoveListener(Close);
            _languageService.OnLanguageChanged -= HandleLanguageChanged;
            foreach (var row in _rows) row.OnClicked -= AskToKick;
        }
    }
}
