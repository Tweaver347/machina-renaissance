using System.Collections.Generic;
using NUnit.Framework;

namespace Machina.Combat.Tests
{
    /// <summary>
    /// 2v2 rules: targets, range, friendly fire, simultaneous hits and team elimination.
    /// Slots 0 and 1 are team 0, slots 2 and 3 team 1. Unless a test moves them, 0 faces 2 and
    /// 1 faces 3 at 2 m, with the two pairs 10 m apart.
    /// </summary>
    public class TeamFightTests
    {
        CombatConfig cfg;
        TeamFight fight;
        FighterInput[] inputs;
        List<HitResult> hits;

        [SetUp]
        public void SetUp()
        {
            cfg = new CombatConfig();
            Build();
        }

        void Build()
        {
            var fs = new Fighter[4];
            for (int i = 0; i < 4; i++) fs[i] = new Fighter("F" + i, cfg, ComboBook.IlLeone());
            fight = new TeamFight(cfg, fs, new[] { 0, 0, 1, 1 });
            fight.SetSpawn(0, 0, 0);
            fight.SetSpawn(1, 1000, 0);
            fight.SetSpawn(2, 0, 200);
            fight.SetSpawn(3, 1000, 200);
            fight.ResetFighters();
            inputs = new FighterInput[4];
            for (int i = 0; i < 4; i++) inputs[i].Stance = Stance.Top;
            hits = new List<HitResult>();
            fight.HitResolved += r => hits.Add(r);
            Step(10);
        }

        void Step(int frames = 1)
        {
            for (int f = 0; f < frames; f++)
            {
                fight.Tick(inputs);
                for (int i = 0; i < 4; i++)
                {
                    inputs[i].Light = inputs[i].Heavy = inputs[i].Cancel = inputs[i].Dodge = false;
                    inputs[i].Retarget = 0;
                }
            }
        }

        HitResult StepUntilHit()
        {
            int start = hits.Count;
            for (int i = 0; i < 200 && hits.Count == start; i++) Step();
            Assert.Greater(hits.Count, start, "no hit resolved");
            return hits[hits.Count - 1];
        }

        void Retarget(int slot, int target) { inputs[slot].Retarget = target + 1; }

        [Test]
        public void EachFighterStartsTargetingTheFirstEnemySlot()
        {
            Assert.AreEqual(2, fight.TargetOf(0));
            Assert.AreEqual(2, fight.TargetOf(1));
            Assert.AreEqual(0, fight.TargetOf(2));
            Assert.AreEqual(0, fight.TargetOf(3));
        }

        [Test]
        public void IntegerDistanceIsExactAndSymmetric()
        {
            fight.SetPosition(0, 0, 0);
            fight.SetPosition(2, 300, 400);
            Assert.AreEqual(500, fight.DistanceCm(0, 2));
            Assert.AreEqual(500, fight.DistanceCm(2, 0));
            Assert.AreEqual(1, TeamFight.ISqrt(3));
            Assert.AreEqual(46340, TeamFight.ISqrt(2147395600L));
            Assert.AreEqual(3037000499L, TeamFight.ISqrt(long.MaxValue));
        }

        [Test]
        public void AttackLandsOnTheTargetOnly()
        {
            inputs[0].Light = true;
            var r = StepUntilHit();
            Assert.AreEqual(HitOutcome.Hit, r.Outcome);
            Assert.AreSame(fight[2], r.Defender);
            Assert.AreEqual(cfg.MaxHealth - cfg.LightDamage, fight[2].Health);
            Assert.AreEqual(cfg.MaxHealth, fight[3].Health);
        }

        [Test]
        public void AttackOnATargetOutOfRangeMisses()
        {
            Retarget(1, 2); // slot 2 is about 10 m from slot 1
            Step();
            Assert.AreEqual(2, fight.TargetOf(1));
            inputs[1].Light = true;
            var r = StepUntilHit();
            Assert.AreEqual(HitOutcome.Miss, r.Outcome);
            Assert.AreEqual(cfg.MaxHealth, fight[2].Health);
        }

        [Test]
        public void RetargetSwitchesToAnotherEnemy()
        {
            fight.SetPosition(3, 0, -200); // slot 3 flanks slot 0 from behind
            Retarget(0, 3);
            inputs[0].Light = true;
            var r = StepUntilHit();
            Assert.AreSame(fight[3], r.Defender);
            Assert.AreEqual(HitOutcome.Hit, r.Outcome);
        }

        [Test]
        public void CannotTargetSelfOrATeammateWithFriendlyFireOff()
        {
            Retarget(0, 0);
            Step();
            Assert.AreEqual(2, fight.TargetOf(0));
            Retarget(0, 1);
            Step();
            Assert.AreEqual(2, fight.TargetOf(0));
            Retarget(0, 7); // no such slot
            Step();
            Assert.AreEqual(2, fight.TargetOf(0));
        }

        [Test]
        public void FriendlyFireOnLetsATeammateBeHit()
        {
            cfg.FriendlyFire = true;
            fight.SetPosition(1, 150, 0);
            Retarget(0, 1);
            inputs[0].Light = true;
            var r = StepUntilHit();
            Assert.AreSame(fight[1], r.Defender);
            Assert.AreEqual(HitOutcome.Hit, r.Outcome);
            Assert.AreEqual(cfg.MaxHealth - cfg.LightDamage, fight[1].Health);
        }

        [Test]
        public void TurningFriendlyFireOffMidFightMakesTeammateAttacksWhiff()
        {
            cfg.FriendlyFire = true;
            fight.SetPosition(1, 150, 0);
            Retarget(0, 1);
            inputs[0].Heavy = true;
            Step();
            cfg.FriendlyFire = false;
            var r = StepUntilHit();
            Assert.AreEqual(HitOutcome.Miss, r.Outcome);
            Assert.AreEqual(cfg.MaxHealth, fight[1].Health);
        }

        [Test]
        public void TwoAttackersOnOneDefenderBothLandOnTheSameFrame()
        {
            fight.SetPosition(1, -150, 150); // slot 1 joins slot 0 against slot 2
            inputs[0].Light = true;
            inputs[1].Light = true;
            int start = hits.Count;
            for (int i = 0; i < 200 && hits.Count < start + 2; i++) Step();
            Assert.AreEqual(start + 2, hits.Count);
            Assert.AreEqual(HitOutcome.Hit, hits[start].Outcome);
            Assert.AreEqual(HitOutcome.Hit, hits[start + 1].Outcome);
            Assert.AreEqual(cfg.MaxHealth - 2 * cfg.LightDamage, fight[2].Health);
        }

        [Test]
        public void SimultaneousAttacksTrade()
        {
            inputs[0].Light = true;
            inputs[2].Light = true;
            int start = hits.Count;
            for (int i = 0; i < 200 && hits.Count < start + 2; i++) Step();
            Assert.AreEqual(cfg.MaxHealth - cfg.LightDamage, fight[0].Health);
            Assert.AreEqual(cfg.MaxHealth - cfg.LightDamage, fight[2].Health);
        }

        [Test]
        public void NearestEnemySkipsTeammatesAndTheDefeated()
        {
            Assert.AreEqual(2, fight.NearestEnemy(0));
            Assert.AreEqual(3, fight.NearestEnemy(1));
            cfg.LightDamage = cfg.MaxHealth;
            inputs[1].Light = true;
            Retarget(1, 3);
            fight.SetPosition(1, 1000, 100);
            StepUntilHit();
            Assert.AreEqual(FighterState.Defeated, fight[3].State);
            Assert.AreEqual(2, fight.NearestEnemy(1));
        }

        [Test]
        public void TeamStaysStandingUntilEveryMemberIsDefeated()
        {
            cfg.LightDamage = cfg.MaxHealth;
            inputs[0].Light = true;
            StepUntilHit();
            Assert.AreEqual(FighterState.Defeated, fight[2].State);
            Assert.IsTrue(fight.TeamStanding(1));
            Assert.AreEqual(cfg.MaxHealth, fight.TeamHealth(1));

            inputs[1].Light = true;
            StepUntilHit(); // slot 1 still targets slot 2, which is down: a miss
            Assert.IsTrue(fight.TeamStanding(1));
            Step(cfg.LightRecoveryMissFrames + 1);
            inputs[1].Light = true;
            Retarget(1, 3);
            StepUntilHit();
            Assert.IsFalse(fight.TeamStanding(1));
            Assert.IsTrue(fight.TeamStanding(0));
        }

        [Test]
        public void ResetReturnsFightersToSpawnAtFullHealth()
        {
            fight.SetPosition(0, 123, 456);
            inputs[2].Heavy = true;
            StepUntilHit();
            fight.ResetFighters();
            Assert.AreEqual(0, fight.XCm(0));
            Assert.AreEqual(0, fight.ZCm(0));
            for (int i = 0; i < 4; i++)
            {
                Assert.AreEqual(cfg.MaxHealth, fight[i].Health);
                Assert.AreEqual(FighterState.Idle, fight[i].State);
            }
        }

        [Test]
        public void SameInputsGiveTheSameFight()
        {
            int[] RunScript()
            {
                Build();
                fight.SetPosition(1, -150, 150);
                for (int f = 0; f < 600; f++)
                {
                    if (f % 47 == 0) inputs[0].Light = true;
                    if (f % 71 == 0) inputs[1].Heavy = true;
                    if (f % 53 == 0) inputs[2].Heavy = true;
                    if (f % 90 == 5) { inputs[2].Block = !inputs[2].Block; inputs[2].Stance = (Stance)(f % 3); }
                    if (f % 120 == 60) Retarget(2, 1);
                    Step();
                }
                return new[] { fight[0].Health, fight[1].Health, fight[2].Health, fight[3].Health, fight[0].Stamina, fight[2].Stamina, hits.Count };
            }
            CollectionAssert.AreEqual(RunScript(), RunScript());
        }
    }
}
