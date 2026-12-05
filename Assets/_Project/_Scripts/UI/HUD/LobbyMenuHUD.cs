using Cysharp.Threading.Tasks;
using Project.Assets._Project._Scripts.Languages;
using Project.Assets._Project._Scripts.Networking;
using Project.Assets._Project._Scripts.Settings;
using Project.Assets._Project._Scripts.UI.Shared;
using Reflex.Attributes;
using System;
using System.Collections.Generic;
using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.UI;

namespace Project.Assets._Project._Scripts.UI.HUD
{
    // Lobby menu: ability pick, map vote, ready-up, Customize, invites and the join code, shown while the local player has the menu
    // open and the Customize screen doesn't cover it
    public class LobbyMenuHUD : MonoBehaviour
    {
        [Inject] private readonly LobbyMenuState _state;
        [Inject] private readonly IConnectionService _connectionService;
        [Inject] private readonly MenuButtonInput _menuButtons;
        [Inject] private readonly LanguageService _languageService;
        [SerializeField] private FadePanel _panel;
        [SerializeField] private OptionList _abilityList;
        // optional: what the picked ability does
        [SerializeField] private TMP_Text _abilityDescriptionText;
        // hidden while there is only one map to vote for
        [SerializeField] private GameObject _mapVotePanel;
        [SerializeField] private OptionList _mapVoteList;
        // {votes} is the vote count; no votes shows no badge
        [SerializeField] private LocalizedString _mapVotesText = new("UI_Lobby", "LobbyMenu.MapVotes");
        [SerializeField] private Button _readyButton;
        [SerializeField] private TMP_Text _readyButtonLabel;
        [SerializeField] private Image _readyButtonImage;
        [SerializeField] private Button _customizeButton;
        // optional: shown only when the session can invite friends (Steam)
        [SerializeField] private Button _inviteFriendsButton;
        [SerializeField] private TMP_Text _inviteFriendsButtonLabel;
        [SerializeField] private LocalizedString _inviteFriendsLabel = new("UI_Lobby", "LobbyMenu.InviteFriends");
        // optional: the in-game invite list; without it the platform invite dialog opens instead
        [SerializeField] private FriendInviteHUD _friendInvite;
        // shown on the button for a moment when the invite dialog can't open and there is no in-game list
        [SerializeField] private LocalizedString _inviteUnavailableLabel = new("UI_Lobby", "LobbyMenu.InviteUnavailable");
        [SerializeField, Min(0f)] private float _inviteUnavailableLabelDurationInSeconds = 3f;
        // optional: shown only when the session has a join code (Steam)
        [SerializeField] private GameObject _joinCodeGroup;
        [SerializeField] private TMP_Text _joinCodeText;
        [SerializeField] private Button _copyJoinCodeButton;
        [SerializeField] private TMP_Text _copyJoinCodeButtonLabel;
        // {code} is the join code
        [SerializeField] private LocalizedString _joinCodeFormat = new("UI_Lobby", "LobbyMenu.JoinCode");
        [SerializeField] private LocalizedString _copyLabel = new("UI_Lobby", "LobbyMenu.Copy");
        [SerializeField] private LocalizedString _copiedLabel = new("UI_Lobby", "LobbyMenu.Copied");
        [SerializeField, Min(0f)] private float _copiedLabelDurationInSeconds = 1.5f;
        // optional: shown with the join code when the platform status hides the game from friends (Steam Invisible)
        [SerializeField] private GameObject _hiddenFromFriendsHint;
        // stays on screen outside the panel, so walking players know how to get the menu back; hidden under Customize,
        // which has its own hint. {0} is the key (not a smart string: KeyHintText formats it)
        [SerializeField] private KeyHintText _menuToggleHint;
        [SerializeField] private LocalizedString _walkAroundHintFormat = new("UI_Lobby", "LobbyMenu.Hint.WalkAround");
        [SerializeField] private LocalizedString _openMenuHintFormat = new("UI_Lobby", "LobbyMenu.Hint.OpenMenu");
        // the label says what clicking does; the colour says where you stand
        [SerializeField] private LocalizedString _readyUpLabel = new("UI_Lobby", "LobbyMenu.ReadyUp");
        [SerializeField] private LocalizedString _cancelReadyLabel = new("UI_Lobby", "LobbyMenu.CancelReady");
        [SerializeField] private Color _notReadyColor = new(0.85f, 0.55f, 0.15f, 1f);
        [SerializeField] private Color _readyColor = new(0.2f, 0.6f, 0.3f, 1f);

        private readonly List<(int id, string label)> _optionBuffer = new();
        private readonly Dictionary<string, object> _textArguments = new();
        private CancellationTokenSource _copiedLabelCTS;
        private CancellationTokenSource _inviteUnavailableLabelCTS;

        private void Start()
        {
            _state.OnOpenChanged += HandleOpenChanged;
            _menuButtons.OnBackPressed += HandleMenuBackPressed;
            _state.OnAbilityOptionsChanged += HandleAbilityOptionsChanged;
            _state.OnChoiceChanged += HandleChoiceChanged;
            _abilityList.OnOptionClicked += _state.RequestAbilityPick;
            _state.OnMapOptionsChanged += HandleMapOptionsChanged;
            _state.OnMapLabelChanged += _mapVoteList.ChangeLabel;
            _state.OnMapVotesChanged += HandleMapVotesChanged;
            _mapVoteList.OnOptionClicked += _state.RequestMapVote;
            _readyButton.onClick.AddListener(_state.RequestReadyToggle);
            _state.OnCustomizeOpenChanged += HandleCustomizeOpenChanged;
            _customizeButton.onClick.AddListener(OpenCustomize);
            if (_inviteFriendsButton != null) _inviteFriendsButton.onClick.AddListener(InviteFriends);
            if (_copyJoinCodeButton != null) _copyJoinCodeButton.onClick.AddListener(CopyJoinCode);
            if (_friendInvite != null) _friendInvite.OnClosed += HandleFriendInviteClosed;
            _languageService.OnLanguageChanged += HandleLanguageChanged;
            RefreshInviteButton();
            RefreshJoinCode();
            // values set before this scene's UI started
            HandleAbilityOptionsChanged();
            HandleChoiceChanged();
            HandleMapOptionsChanged();
            HandleOpenChanged(_state.IsOpen);
        }

        private void HandleOpenChanged(bool _) => RefreshPanel(_abilityList.FocusSelected);

        // the map labels follow from PlayerLobbyChoices; the rest is written here again
        private void HandleLanguageChanged()
        {
            RefreshMenuToggleHint(_panel.IsShown);
            RefreshInviteButton();
            RefreshJoinCode();
            HandleChoiceChanged();
            HandleMapVotesChanged();
        }

        // back from Customize, focus returns to the button that opened it
        private void HandleCustomizeOpenChanged(bool _) => RefreshPanel(_customizeButton.Select);

        private void RefreshPanel(Action focus)
        {
            bool isShown = _state.IsOpen && !_state.IsCustomizeOpen;
            RefreshMenuToggleHint(isShown);
            if (isShown == _panel.IsShown) return;

            if (isShown)
            {
                RefreshInviteButton();
                RefreshJoinCode();
                _panel.Show();
                // a gamepad has no cursor, so navigation needs a focused button to start from
                focus();
            }
            else
            {
                _panel.Hide();
                if (_friendInvite != null) _friendInvite.Close();
            }
        }

        private void RefreshMenuToggleHint(bool isPanelShown)
        {
            if (_menuToggleHint == null) return;

            _menuToggleHint.gameObject.SetActive(!_state.IsCustomizeOpen);
            _menuToggleHint.ChangeFormat(isPanelShown ? _walkAroundHintFormat.GetLocalizedString() : _openMenuHintFormat.GetLocalizedString());
        }

        private void OpenCustomize() => _state.ToggleCustomizeOpen(true);

        // the gamepad's B closes the innermost open layer: the invite list, then Customize, then the lobby menu itself
        private void HandleMenuBackPressed()
        {
            if (!_state.IsOpen) return;

            if (_friendInvite != null && _friendInvite.IsOpen) _friendInvite.Close();
            else if (_state.IsCustomizeOpen) _state.RequestCustomizeBack();
            else _state.ToggleOpen(false);
        }

        private void RefreshInviteButton()
        {
            if (_inviteFriendsButton == null) return;
            _inviteFriendsButton.gameObject.SetActive(_connectionService.CanInviteFriends);
            StopInviteUnavailableLabel();
            if (_inviteFriendsButtonLabel != null) _inviteFriendsButtonLabel.text = _inviteFriendsLabel.GetLocalizedString();
        }

        private void InviteFriends()
        {
            if (_friendInvite != null)
            {
                _friendInvite.Open();
                return;
            }
            if (_connectionService.TryOpenInviteDialog()) return;
            if (_inviteFriendsButtonLabel == null) return;

            StopInviteUnavailableLabel();
            _inviteUnavailableLabelCTS = new();
            ShowInviteUnavailableLabel(_inviteUnavailableLabelCTS.Token).Forget();
        }

        // focus goes back to the button that opened the list, unless the menu closed with it
        private void HandleFriendInviteClosed()
        {
            if (_panel.IsShown && _inviteFriendsButton != null && _inviteFriendsButton.gameObject.activeInHierarchy) _inviteFriendsButton.Select();
        }

        // the menu runs in real time
        private async UniTaskVoid ShowInviteUnavailableLabel(CancellationToken token)
        {
            _inviteFriendsButtonLabel.text = _inviteUnavailableLabel.GetLocalizedString();
            await UniTask.WaitForSeconds(_inviteUnavailableLabelDurationInSeconds, ignoreTimeScale: true, cancellationToken: token);
            _inviteFriendsButtonLabel.text = _inviteFriendsLabel.GetLocalizedString();
        }

        private void StopInviteUnavailableLabel()
        {
            _inviteUnavailableLabelCTS?.Cancel();
            _inviteUnavailableLabelCTS?.Dispose();
            _inviteUnavailableLabelCTS = null;
        }

        private void RefreshJoinCode()
        {
            if (_joinCodeGroup == null || _joinCodeText == null || _copyJoinCodeButtonLabel == null) return;

            var joinCode = _connectionService.JoinCode;
            bool hasJoinCode = !string.IsNullOrEmpty(joinCode);
            _joinCodeGroup.SetActive(hasJoinCode);
            // read when the menu opens; a status change while it's open shows next time
            if (_hiddenFromFriendsHint != null) _hiddenFromFriendsHint.SetActive(hasJoinCode && _connectionService.IsHiddenFromFriends);
            if (!hasJoinCode) return;

            _textArguments.Clear();
            _textArguments["code"] = joinCode;
            _joinCodeText.text = _joinCodeFormat.GetLocalizedString(_textArguments);
            StopCopiedLabel();
            _copyJoinCodeButtonLabel.text = _copyLabel.GetLocalizedString();
        }

        private void CopyJoinCode()
        {
            var joinCode = _connectionService.JoinCode;
            if (string.IsNullOrEmpty(joinCode) || _copyJoinCodeButtonLabel == null) return;

            GUIUtility.systemCopyBuffer = joinCode;
            StopCopiedLabel();
            _copiedLabelCTS = new();
            ShowCopiedLabel(_copiedLabelCTS.Token).Forget();
        }

        // the menu runs in real time
        private async UniTaskVoid ShowCopiedLabel(CancellationToken token)
        {
            _copyJoinCodeButtonLabel.text = _copiedLabel.GetLocalizedString();
            await UniTask.WaitForSeconds(_copiedLabelDurationInSeconds, ignoreTimeScale: true, cancellationToken: token);
            _copyJoinCodeButtonLabel.text = _copyLabel.GetLocalizedString();
        }

        private void StopCopiedLabel()
        {
            _copiedLabelCTS?.Cancel();
            _copiedLabelCTS?.Dispose();
            _copiedLabelCTS = null;
        }

        private void HandleAbilityOptionsChanged()
        {
            _optionBuffer.Clear();
            foreach (var option in _state.AbilityOptions) _optionBuffer.Add((option.Id, option.Label));
            _abilityList.Build(_optionBuffer);
            RefreshAbilityDescription();
        }

        private void RefreshAbilityDescription()
        {
            if (_abilityDescriptionText == null) return;

            string description = string.Empty;
            foreach (var option in _state.AbilityOptions)
            {
                if (option.Id == _state.SelectedAbilityId) description = option.Description ?? string.Empty;
            }

            _abilityDescriptionText.text = description;
        }

        private void HandleMapOptionsChanged()
        {
            _optionBuffer.Clear();
            for (int i = 0; i < _state.MapOptions.Count; i++)
            {
                var option = _state.MapOptions[i];
                _optionBuffer.Add((option.Id, option.Label));
            }

            _mapVoteList.Build(_optionBuffer);
            foreach (var option in _state.MapOptions) _mapVoteList.ChangePreview(option.Id, option.Preview);
            _mapVotePanel.SetActive(_state.MapOptions.Count > 1);
            HandleMapVotesChanged();
        }

        private void HandleMapVotesChanged()
        {
            for (int i = 0; i < _state.MapOptions.Count; i++)
            {
                var option = _state.MapOptions[i];
                _mapVoteList.ChangeDetail(option.Id, FormatVoteCount(VoteCountAt(i)));
            }

            _mapVoteList.Select(_state.MapVote);
        }

        private int VoteCountAt(int index) => index < _state.MapVoteCounts.Count ? _state.MapVoteCounts[index] : 0;

        private string FormatVoteCount(int voteCount)
        {
            if (voteCount == 0) return string.Empty;

            _textArguments.Clear();
            _textArguments["votes"] = voteCount;
            return _mapVotesText.GetLocalizedString(_textArguments);
        }

        private void HandleChoiceChanged()
        {
            _abilityList.Select(_state.SelectedAbilityId);
            RefreshAbilityDescription();
            _readyButtonLabel.text = _state.IsReady ? _cancelReadyLabel.GetLocalizedString() : _readyUpLabel.GetLocalizedString();
            _readyButtonImage.color = _state.IsReady ? _readyColor : _notReadyColor;
        }

        private void OnDestroy()
        {
            _state.OnOpenChanged -= HandleOpenChanged;
            _menuButtons.OnBackPressed -= HandleMenuBackPressed;
            _state.OnAbilityOptionsChanged -= HandleAbilityOptionsChanged;
            _state.OnChoiceChanged -= HandleChoiceChanged;
            _abilityList.OnOptionClicked -= _state.RequestAbilityPick;
            _state.OnMapOptionsChanged -= HandleMapOptionsChanged;
            _state.OnMapLabelChanged -= _mapVoteList.ChangeLabel;
            _state.OnMapVotesChanged -= HandleMapVotesChanged;
            _mapVoteList.OnOptionClicked -= _state.RequestMapVote;
            _readyButton.onClick.RemoveListener(_state.RequestReadyToggle);
            _state.OnCustomizeOpenChanged -= HandleCustomizeOpenChanged;
            _customizeButton.onClick.RemoveListener(OpenCustomize);
            if (_inviteFriendsButton != null) _inviteFriendsButton.onClick.RemoveListener(InviteFriends);
            if (_copyJoinCodeButton != null) _copyJoinCodeButton.onClick.RemoveListener(CopyJoinCode);
            if (_friendInvite != null) _friendInvite.OnClosed -= HandleFriendInviteClosed;
            _languageService.OnLanguageChanged -= HandleLanguageChanged;
            StopCopiedLabel();
            StopInviteUnavailableLabel();
        }
    }
}
