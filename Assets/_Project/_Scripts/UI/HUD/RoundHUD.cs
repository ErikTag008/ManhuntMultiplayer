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
    // The round's phase on the gameplay HUD: a short banner when the hide phase and the hunt start (the hide banner names
    // the local player's team), a cue at the hunt start, and a Hide / Hunt label next to the round timer.
    // A player who joined mid-round gets a banner saying they watch until the next round instead, and no cue.
    // In a last-runner endgame the last runner and the catchers get a banner when it starts, and the runner another one each time they're revealed
    public class RoundHUD : MonoBehaviour
    {
        [Inject] private readonly GameHUDState _state;
        [Inject] private readonly LanguageService _languageService;
        [SerializeField] private FadePanel _bannerPanel;
        [SerializeField] private TMP_Text _bannerText;
        [SerializeField] private LocalizedString _runnerHideBannerText = new("UI_HUD", "Round.Banner.RunnerHide");
        [SerializeField] private LocalizedString _catcherHideBannerText = new("UI_HUD", "Round.Banner.CatcherHide");
        [SerializeField] private LocalizedString _huntBannerText = new("UI_HUD", "Round.Banner.Hunt");
        [SerializeField] private LocalizedString _sittingOutBannerText = new("UI_HUD", "Round.Banner.SittingOut");
        // {seconds} is the time between reveals
        [SerializeField] private LocalizedString _lastRunnerBannerFormat = new("UI_HUD", "Round.Banner.LastRunner");
        [SerializeField] private LocalizedString _huntingLastRunnerBannerFormat = new("UI_HUD", "Round.Banner.HuntingLastRunner");
        [SerializeField] private LocalizedString _lastRunnerRevealedBannerText = new("UI_HUD", "Round.Banner.LastRunnerRevealed");
        [SerializeField, Min(0f)] private float _bannerShownDurationInSeconds = 3f;
        [SerializeField] private TMP_Text _phaseLabel;
        [SerializeField] private LocalizedString _hidePhaseLabel = new("UI_HUD", "Round.Phase.Hide");
        [SerializeField] private LocalizedString _huntPhaseLabel = new("UI_HUD", "Round.Phase.Hunt");
        [SerializeField] private AudioSource _audioSource;
        [SerializeField] private RoundAnnouncementData _announcementData;

        private readonly Dictionary<string, object> _textArguments = new();
        private RoundPhase _shownPhase;
        private Tween _bannerHideTween;
        private LastRunnerView _shownLastRunnerView;
        private bool _wasLastRunnerRevealed;

        private void Start()
        {
            _state.OnRoundPhaseChanged += HandleRoundPhaseChanged;
            _state.OnLastRunnerChanged += HandleLastRunnerChanged;
            _languageService.OnLanguageChanged += HandleLanguageChanged;
            // a phase that started before this scene's UI did still gets its banner
            HandleRoundPhaseChanged();
            HandleLastRunnerChanged();
        }

        private void HandleRoundPhaseChanged()
        {
            var phase = _state.RoundPhase;
            _phaseLabel.text = GetPhaseLabel(phase);
            if (phase == _shownPhase)
            {
                // the team (or a mid-round joiner's session) can reach a client just after the phase started, so a showing banner follows it
                if (phase != RoundPhase.None && _bannerPanel.IsShown) _bannerText.text = GetBannerText(phase);
                return;
            }

            _shownPhase = phase;
            switch (phase)
            {
                case RoundPhase.Hide:
                    ShowBanner(GetBannerText(phase));
                    break;
                case RoundPhase.Hunt:
                    ShowBanner(GetBannerText(phase));
                    if (!_state.IsLocalSittingOut) PlayHuntStartCue();
                    break;
                case RoundPhase.None:
                    HideBanner();
                    break;
            }
        }

        private void HandleLastRunnerChanged()
        {
            var view = _state.LastRunnerView;
            bool isRevealed = _state.IsLocalLastRunnerRevealed;
            bool hasViewChanged = view != _shownLastRunnerView;
            bool hasRevealStarted = isRevealed && !_wasLastRunnerRevealed;
            _shownLastRunnerView = view;
            _wasLastRunnerRevealed = isRevealed;

            // the first reveal comes with the endgame's own banner
            if (hasViewChanged)
            {
                if (view == LastRunnerView.Local) ShowBanner(FormatRevealInterval(_lastRunnerBannerFormat));
                else if (view == LastRunnerView.Hunted) ShowBanner(FormatRevealInterval(_huntingLastRunnerBannerFormat));
                return;
            }

            if (hasRevealStarted) ShowBanner(_lastRunnerRevealedBannerText.GetLocalizedString());
        }

        private string FormatRevealInterval(LocalizedString format)
        {
            _textArguments.Clear();
            _textArguments["seconds"] = _state.LastRunnerRevealIntervalInSeconds;
            return format.GetLocalizedString(_textArguments);
        }

        private string GetBannerText(RoundPhase phase)
        {
            if (_state.IsLocalSittingOut) return _sittingOutBannerText.GetLocalizedString();
            if (phase == RoundPhase.Hunt) return _huntBannerText.GetLocalizedString();
            return _state.IsLocalCatcher ? _catcherHideBannerText.GetLocalizedString() : _runnerHideBannerText.GetLocalizedString();
        }

        private string GetPhaseLabel(RoundPhase phase) => phase switch
        {
            RoundPhase.Hide => _hidePhaseLabel.GetLocalizedString(),
            RoundPhase.Hunt => _huntPhaseLabel.GetLocalizedString(),
            _ => string.Empty
        };

        // the phase label is written again; a banner on screen keeps its language until it hides
        private void HandleLanguageChanged() => _phaseLabel.text = GetPhaseLabel(_state.RoundPhase);

        private void ShowBanner(string text)
        {
            _bannerText.text = text;
            _bannerPanel.Show();
            _bannerHideTween?.Kill();
            _bannerHideTween = DOVirtual.DelayedCall(_bannerShownDurationInSeconds, _bannerPanel.Hide);
        }

        private void HideBanner()
        {
            _bannerHideTween?.Kill();
            if (_bannerPanel.IsShown) _bannerPanel.Hide();
        }

        private void PlayHuntStartCue()
        {
            if (_announcementData == null || _announcementData.HuntStartSFX == null) return;

            _audioSource.PlayOneShot(_announcementData.HuntStartSFX, _announcementData.HuntStartSFXVolume);
        }

        private void OnDestroy()
        {
            _state.OnRoundPhaseChanged -= HandleRoundPhaseChanged;
            _state.OnLastRunnerChanged -= HandleLastRunnerChanged;
            _languageService.OnLanguageChanged -= HandleLanguageChanged;
            _bannerHideTween?.Kill();
        }
    }
}
