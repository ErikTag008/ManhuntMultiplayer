using NUnit.Framework;
using Project.Assets._Project._Scripts.Player;
using UnityEngine;

namespace Project.Assets._Project.Tests.EditMode
{
    public class LastRunnerRevealTests
    {
        private HuntPhase _huntPhase;
        private PlayerSessionDirectory _sessions;
        private RunnerStats _runnerStats;
        private LastRunnerReveal _reveal;

        [SetUp]
        public void SetUp()
        {
            _huntPhase = new HuntPhase();
            _sessions = new PlayerSessionDirectory();
            _runnerStats = ScriptableObject.CreateInstance<RunnerStats>();
            _reveal = new LastRunnerReveal(_huntPhase, _sessions, _runnerStats);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_runnerStats);

        [Test]
        public void RevealWindow_OpensAtOnceAndRepeatsEachInterval()
        {
            Assert.IsTrue(LastRunnerReveal.IsInRevealWindow(0f, 20f, 3f));
            Assert.IsTrue(LastRunnerReveal.IsInRevealWindow(2.9f, 20f, 3f));
            Assert.IsFalse(LastRunnerReveal.IsInRevealWindow(3f, 20f, 3f));
            Assert.IsFalse(LastRunnerReveal.IsInRevealWindow(19.9f, 20f, 3f));
            Assert.IsTrue(LastRunnerReveal.IsInRevealWindow(20f, 20f, 3f));
            Assert.IsTrue(LastRunnerReveal.IsInRevealWindow(41f, 20f, 3f));
        }

        [Test]
        public void RevealWindow_NoDurationOrNegativeTime_NeverOpen()
        {
            Assert.IsFalse(LastRunnerReveal.IsInRevealWindow(0f, 20f, 0f));
            Assert.IsFalse(LastRunnerReveal.IsInRevealWindow(-1f, 20f, 3f));
        }

        [Test]
        public void RevealWindow_NoInterval_OnlyFirstWindow()
        {
            Assert.IsTrue(LastRunnerReveal.IsInRevealWindow(1f, 0f, 3f));
            Assert.IsFalse(LastRunnerReveal.IsInRevealWindow(30f, 0f, 3f));
        }

        [Test]
        public void TwoRunnersUp_NoLastRunner()
        {
            StartHunt(Runner(1), Runner(2), Catcher(3));

            Assert.IsFalse(_reveal.HasLastRunner);
        }

        [Test]
        public void OneRunnerKnocked_OtherIsLastRunner()
        {
            StartHunt(Runner(1), Runner(2), Catcher(3));

            _sessions.Set(Runner(2, LifeState.Knocked));

            Assert.IsTrue(_reveal.HasLastRunner);
            Assert.AreEqual(1ul, _reveal.LastRunnerId);
        }

        [Test]
        public void Rescue_EndsLastRunner()
        {
            StartHunt(Runner(1), Runner(2), Catcher(3));
            _sessions.Set(Runner(2, LifeState.Knocked));

            _sessions.Set(Runner(2));

            Assert.IsFalse(_reveal.HasLastRunner);
        }

        [Test]
        public void InfectedRunner_LeavesLastRunner()
        {
            StartHunt(Runner(1), Runner(2), Catcher(3));

            _sessions.Set(Catcher(2));

            Assert.AreEqual(1ul, _reveal.LastRunnerId);
        }

        [Test]
        public void LastRunnerKnocked_NoLastRunner()
        {
            StartHunt(Runner(1), Runner(2), Catcher(3));
            _sessions.Set(Runner(2, LifeState.Eliminated));

            _sessions.Set(Runner(1, LifeState.Knocked));

            Assert.IsFalse(_reveal.HasLastRunner);
        }

        [Test]
        public void SingleRunnerFromStart_NoLastRunner()
        {
            StartHunt(Runner(1), Catcher(3));

            Assert.IsFalse(_reveal.HasLastRunner);
        }

        [Test]
        public void HuntEnds_NoLastRunner()
        {
            StartHunt(Runner(1), Runner(2), Catcher(3));
            _sessions.Remove(2);

            _huntPhase.Toggle(false);

            Assert.IsFalse(_reveal.HasLastRunner);
        }

        [Test]
        public void IsRevealed_OnlyForLastRunner()
        {
            StartHunt(Runner(1), Runner(2), Catcher(3));
            _sessions.Set(Runner(2, LifeState.Eliminated));

            Assert.IsTrue(_reveal.IsRevealed(1, Time.time));
            Assert.IsFalse(_reveal.IsRevealed(2, Time.time));
            Assert.IsFalse(_reveal.IsRevealed(3, Time.time));
        }

        [Test]
        public void SessionsArrivingAfterHuntStart_StillCountStartingRunners()
        {
            _huntPhase.Toggle(true);
            _sessions.Set(Runner(1));
            _sessions.Set(Runner(2));
            _sessions.Set(Catcher(3));

            _sessions.Set(Runner(2, LifeState.Knocked));

            Assert.AreEqual(1ul, _reveal.LastRunnerId);
        }

        private void StartHunt(params PlayerSession[] sessions)
        {
            foreach (var session in sessions) _sessions.Set(session);
            _huntPhase.Toggle(true);
        }

        private static PlayerSession Runner(ulong clientId, LifeState lifeState = LifeState.Up) =>
            new() { ClientId = clientId, Team = Team.Runner, LifeState = lifeState };

        private static PlayerSession Catcher(ulong clientId) =>
            new() { ClientId = clientId, Team = Team.Catcher, LifeState = LifeState.Up };
    }
}
