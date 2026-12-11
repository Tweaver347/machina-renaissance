using System.Collections.Generic;
using NUnit.Framework;

namespace Machina.Combat.Tests
{
    /// <summary>Round flow: countdown, 120 s clock, elimination, timeout, reset and first to 5.</summary>
    public class MatchTests
    {
        CombatConfig cfg;
        MatchConfig rules;
        TeamFight fight;
        Match match;
        FighterInput[] inputs;
        readonly List<string> events = new List<string>();

        [SetUp]
        public void SetUp()
        {
            cfg = new CombatConfig();
            rules = new MatchConfig();
            events.Clear();
            var fs = new Fighter[4];
            for (int i = 0; i < 4; i++) fs[i] = new Fighter("F" + i, cfg, new ComboBook());
            fight = new TeamFight(cfg, fs, new[] { 0, 0, 1, 1 });
            fight.SetSpawn(0, 0, 0);
            fight.SetSpawn(1, 1000, 0);
            fight.SetSpawn(2, 0, 200);
            fight.SetSpawn(3, 1000, 200);
            match = new Match(rules, fight);
            match.RoundStarting += r => events.Add("starting " + r);
            match.RoundFightStarted += r => events.Add("fight " + r);
            match.RoundEnded += (t, how) => events.Add("ended " + t + " " + how);
            match.MatchEnded += t => events.Add("match " + t);
            inputs = new FighterInput[4];
            for (int i = 0; i < 4; i++) inputs[i].Stance = Stance.Top;
        }

        void Tick(int frames = 1)
        {
            for (int f = 0; f < frames; f++)
            {
                match.Tick(inputs);
                for (int i = 0; i < 4; i++) { inputs[i].Light = inputs[i].Heavy = false; inputs[i].Retarget = 0; }
            }
        }

        void SkipCountdown()
        {
            Assert.AreEqual(MatchPhase.Countdown, match.Phase);
            Tick(rules.CountdownFrames);
            Assert.AreEqual(MatchPhase.Fighting, match.Phase);
        }

        /// <summary>Team <paramref name="team"/> one-shots both enemies, from round start.</summary>
        void WinRound(int team)
        {
            SkipCountdown();
            int save = cfg.LightDamage;
            cfg.LightDamage = cfg.MaxHealth;
            int a = team == 0 ? 0 : 2, b = team == 0 ? 1 : 3;
            int ea = team == 0 ? 2 : 0, eb = team == 0 ? 3 : 1;
            inputs[a].Retarget = ea + 1; inputs[a].Light = true;
            inputs[b].Retarget = eb + 1; inputs[b].Light = true;
            for (int i = 0; i < 300 && match.Phase == MatchPhase.Fighting; i++) Tick();
            cfg.LightDamage = save;
            Assert.AreEqual(MatchPhase.RoundOver, match.Phase);
            Tick(rules.RoundOverFrames);
        }

        [Test]
        public void StartsRoundOneInCountdownWithFightersFrozen()
        {
            Assert.AreEqual(1, match.Round);
            Assert.AreEqual(MatchPhase.Countdown, match.Phase);
            Assert.AreEqual(3, match.CountdownSecondsLeft);
            Assert.AreEqual(120, match.SecondsLeft);
            inputs[0].Light = true;
            Tick();
            Tick(rules.CountdownFrames - 2);
            Assert.AreEqual(FighterState.Idle, fight[0].State, "input during the countdown was ignored");
            Assert.AreEqual(0, fight.Frame, "the fight does not step during the countdown");
            Tick();
            Assert.AreEqual(MatchPhase.Fighting, match.Phase);
            CollectionAssert.AreEqual(new[] { "fight 1" }, events);
        }

        [Test]
        public void ClockCountsDownWholeSeconds()
        {
            SkipCountdown();
            Assert.AreEqual(120, match.SecondsLeft);
            Tick(1);
            Assert.AreEqual(120, match.SecondsLeft);
            Tick(59);
            Assert.AreEqual(119, match.SecondsLeft);
        }

        [Test]
        public void WipingTheOtherTeamWinsTheRound()
        {
            WinRound(1);
            Assert.AreEqual(0, match.Score(0));
            Assert.AreEqual(1, match.Score(1));
            Assert.Contains("ended 1 Elimination", events);
        }

        [Test]
        public void OneTeammateDownDoesNotEndTheRound()
        {
            SkipCountdown();
            cfg.LightDamage = cfg.MaxHealth;
            inputs[0].Light = true;
            for (int i = 0; i < 100; i++) Tick();
            Assert.AreEqual(FighterState.Defeated, fight[2].State);
            Assert.AreEqual(MatchPhase.Fighting, match.Phase);
        }

        [Test]
        public void NextRoundResetsHealthAndPositions()
        {
            fight.SetSpawn(0, 50, 0);
            WinRound(0);
            Assert.AreEqual(2, match.Round);
            Assert.AreEqual(MatchPhase.Countdown, match.Phase);
            Assert.AreEqual(50, fight.XCm(0));
            for (int i = 0; i < 4; i++) Assert.AreEqual(cfg.MaxHealth, fight[i].Health);
            Assert.Contains("starting 2", events);
        }

        [Test]
        public void TimeoutGoesToTheTeamWithMoreHealth()
        {
            SkipCountdown();
            inputs[0].Light = true;
            for (int i = 0; i < 100; i++) Tick();
            Assert.Less(fight.TeamHealth(1), fight.TeamHealth(0));
            Tick(rules.RoundFrames - 100);
            Assert.AreEqual(MatchPhase.RoundOver, match.Phase);
            Assert.AreEqual(1, match.Score(0));
            Assert.Contains("ended 0 Timeout", events);
        }

        [Test]
        public void TimeoutLevelOnHealthScoresForNobody()
        {
            SkipCountdown();
            Tick(rules.RoundFrames);
            Assert.AreEqual(MatchPhase.RoundOver, match.Phase);
            Assert.AreEqual(0, match.Score(0));
            Assert.AreEqual(0, match.Score(1));
            Assert.Contains("ended -1 Draw", events);
        }

        [Test]
        public void TimeoutWithHealthLeadOffScoresForNobody()
        {
            rules.TimeoutGoesToHealthLead = false;
            SkipCountdown();
            inputs[0].Light = true;
            Tick(rules.RoundFrames);
            Assert.AreEqual(0, match.Score(0));
            Assert.Contains("ended -1 Draw", events);
        }

        [Test]
        public void NoInputIsTakenAfterTheRoundEnds()
        {
            WinRoundWithoutReset();
            int health = fight[0].Health;
            inputs[1].Retarget = 1; // would be refused anyway; make sure nothing moves
            inputs[3].Light = true;
            Tick(30);
            Assert.AreEqual(health, fight[0].Health);
            Assert.AreNotEqual(FighterState.Windup, fight[3].State);
        }

        void WinRoundWithoutReset()
        {
            SkipCountdown();
            cfg.LightDamage = cfg.MaxHealth;
            inputs[0].Light = true;
            for (int i = 0; i < 100; i++) Tick();
            inputs[1].Retarget = 4; inputs[1].Light = true;
            for (int i = 0; i < 100 && match.Phase == MatchPhase.Fighting; i++) Tick();
            cfg.LightDamage = new CombatConfig().LightDamage;
            Assert.AreEqual(MatchPhase.RoundOver, match.Phase);
        }

        [Test]
        public void FirstToFiveWinsTheMatch()
        {
            for (int r = 0; r < 4; r++) WinRound(0);
            for (int r = 0; r < 4; r++) WinRound(1);
            Assert.AreEqual(9, match.Round);
            Assert.AreNotEqual(MatchPhase.MatchOver, match.Phase);
            WinRound(1);
            Assert.AreEqual(MatchPhase.MatchOver, match.Phase);
            Assert.AreEqual(1, match.WinnerTeam);
            Assert.AreEqual(5, match.Score(1));
            Assert.AreEqual(4, match.Score(0));
            Assert.AreEqual("match 1", events[events.Count - 1]);

            Tick(500); // nothing happens after the match
            Assert.AreEqual(MatchPhase.MatchOver, match.Phase);
            Assert.AreEqual(9, match.Round);
        }
    }
}
