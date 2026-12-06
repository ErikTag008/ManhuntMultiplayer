using Project.Assets._Project._Scripts.Languages;
using Project.Assets._Project._Scripts.UI.Shared;
using Reflex.Attributes;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Localization;

namespace Project.Assets._Project._Scripts.UI.HUD
{
    // Hold-key overlay listing every player; rows are kept and reused, so holding the key doesn't instantiate each refresh
    public class ScoreboardHUD : MonoBehaviour
    {
        [Inject] private readonly GameHUDState _state;
        [Inject] private readonly LanguageService _languageService;
        [SerializeField] private FadePanel _panel;
        [SerializeField] private Transform _rowContainer;
        [SerializeField] private ScoreboardRow _rowPrefab;
        [SerializeField] private LocalizedString _catcherTeamText = new("UI_HUD", "Team.Catcher");
        [SerializeField] private LocalizedString _runnerTeamText = new("UI_HUD", "Team.Runner");
        [SerializeField] private LocalizedString _noTeamText = new("UI_HUD", "Scoreboard.NoTeam");
        [SerializeField] private LocalizedString _upText = new("UI_HUD", "Scoreboard.Status.Up");
        [SerializeField] private LocalizedString _knockedText = new("UI_HUD", "Scoreboard.Status.Knocked");
        [SerializeField] private LocalizedString _outText = new("UI_HUD", "Scoreboard.Status.Out");
        [SerializeField] private LocalizedString _ghostText = new("UI_HUD", "Scoreboard.Status.Ghost");
        [SerializeField] private LocalizedString _spectatingText = new("UI_HUD", "Scoreboard.Status.Spectating");

        private readonly List<ScoreboardRow> _rows = new();

        private void Start()
        {
            _state.OnScoreboardChanged += HandleScoreboardChanged;
            _languageService.OnLanguageChanged += HandleScoreboardChanged;
            HandleScoreboardChanged();
        }

        private void HandleScoreboardChanged()
        {
            if (_state.IsScoreboardShown) ShowRows(_state.ScoreboardEntries);
            if (_state.IsScoreboardShown == _panel.IsShown) return;

            if (_state.IsScoreboardShown) _panel.Show();
            else _panel.Hide();
        }

        private void ShowRows(IReadOnlyList<ScoreboardEntry> entries)
        {
            while (_rows.Count < entries.Count) _rows.Add(Instantiate(_rowPrefab, _rowContainer));

            for (int i = 0; i < _rows.Count; i++)
            {
                bool isUsed = i < entries.Count;
                if (_rows[i].gameObject.activeSelf != isUsed) _rows[i].gameObject.SetActive(isUsed);
                if (!isUsed) continue;

                var entry = entries[i];
                _rows[i].Show(entry.Name, GetTeamText(entry.Team), GetStatusText(entry.Status), entry.Catches, entry.Rescues, entry.IsLocal);
            }
        }

        private string GetTeamText(ScoreboardTeam team) => team switch
        {
            ScoreboardTeam.Catcher => _catcherTeamText.GetLocalizedString(),
            ScoreboardTeam.Runner => _runnerTeamText.GetLocalizedString(),
            _ => _noTeamText.GetLocalizedString()
        };

        private string GetStatusText(ScoreboardStatus status) => status switch
        {
            ScoreboardStatus.Knocked => _knockedText.GetLocalizedString(),
            ScoreboardStatus.Out => _outText.GetLocalizedString(),
            ScoreboardStatus.Ghost => _ghostText.GetLocalizedString(),
            ScoreboardStatus.Spectating => _spectatingText.GetLocalizedString(),
            _ => _upText.GetLocalizedString()
        };

        private void OnDestroy()
        {
            _state.OnScoreboardChanged -= HandleScoreboardChanged;
            _languageService.OnLanguageChanged -= HandleScoreboardChanged;
        }
    }
}
