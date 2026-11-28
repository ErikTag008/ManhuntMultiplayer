using System;
using UnityEngine;

namespace Project.Assets._Project._Scripts.Player
{
    // Project-scoped: once a hunt that started with several runners is down to one runner still up, catchers see that runner
    // for a short while right away and then again every interval. Worked out on every instance from the synced sessions and
    // timed on each instance's own clock, like ghost pings. A rescue that brings a second runner back up ends it.
    public class LastRunnerReveal
    {
        private const ulong NoRunner = ulong.MaxValue;

        private readonly HuntPhase _huntPhase;
        private readonly PlayerSessionDirectory _sessionDirectory;
        private readonly RunnerStats _runnerStats;

        private int _startingRunnerCount;
        private ulong _lastRunnerId = NoRunner;
        private float _lastRunnerSinceTime;

        public bool HasLastRunner => _lastRunnerId != NoRunner;
        public ulong LastRunnerId => _lastRunnerId;
        public float RevealIntervalInSeconds => _runnerStats.LastRunnerRevealIntervalInSeconds;

        public LastRunnerReveal(HuntPhase huntPhase, PlayerSessionDirectory sessionDirectory, RunnerStats runnerStats)
        {
            _huntPhase = huntPhase;
            _sessionDirectory = sessionDirectory;
            _runnerStats = runnerStats;
            _huntPhase.OnChanged += HandleHuntChanged;
            _sessionDirectory.OnSessionChanged += HandleSessionChanged;
            _sessionDirectory.OnSessionRemoved += HandleSessionRemoved;
        }

        public bool IsRevealed(ulong clientId, float now) =>
            clientId == _lastRunnerId && IsInRevealWindow(now - _lastRunnerSinceTime, _runnerStats.LastRunnerRevealIntervalInSeconds, _runnerStats.LastRunnerRevealDurationInSeconds);

        // the first window opens the moment the runner becomes the last one
        public static bool IsInRevealWindow(float elapsedInSeconds, float intervalInSeconds, float durationInSeconds)
        {
            if (elapsedInSeconds < 0f || durationInSeconds <= 0f) return false;
            if (intervalInSeconds <= 0f) return elapsedInSeconds < durationInSeconds;

            return elapsedInSeconds % intervalInSeconds < durationInSeconds;
        }

        private void Refresh(float now)
        {
            // an instance whose sessions arrive after the hunt started (late sync) still learns how many runners began it
            if (_huntPhase.IsActive) _startingRunnerCount = Math.Max(_startingRunnerCount, CountRunnersInRound());
            ulong runnerId = _huntPhase.IsActive && _startingRunnerCount > 1 ? FindOnlyRunnerUp() : NoRunner;
            if (runnerId == _lastRunnerId) return;

            _lastRunnerId = runnerId;
            _lastRunnerSinceTime = now;
        }

        // a hunt with a single runner from the start (practice) never counts as a last-runner endgame
        private void HandleHuntChanged(bool isActive)
        {
            _startingRunnerCount = isActive ? CountRunnersInRound() : 0;
            Refresh(Time.time);
        }

        private void HandleSessionChanged(PlayerSession _) => Refresh(Time.time);

        private void HandleSessionRemoved(ulong _) => Refresh(Time.time);

        private ulong FindOnlyRunnerUp()
        {
            ulong runnerId = NoRunner;
            foreach (var session in _sessionDirectory.Sessions)
            {
                if (session.Team != Team.Runner || session.LifeState != LifeState.Up) continue;
                if (runnerId != NoRunner) return NoRunner;

                runnerId = session.ClientId;
            }
            return runnerId;
        }

        private int CountRunnersInRound()
        {
            int count = 0;
            foreach (var session in _sessionDirectory.Sessions)
            {
                if (session.Team == Team.Runner && session.LifeState != LifeState.Eliminated) count++;
            }
            return count;
        }
    }
}
