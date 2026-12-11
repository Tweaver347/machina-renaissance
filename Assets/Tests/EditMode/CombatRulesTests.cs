using System.Collections.Generic;
using Machina.Combat;
using NUnit.Framework;

namespace Machina.Combat.Tests
{
    /// <summary>
    /// Rules from the GDD and Combat design addendum v1, checked frame by frame.
    /// A is the attacker (Il Leone) and B the defender unless a test says otherwise.
    /// </summary>
    public class CombatRulesTests
    {
        CombatConfig cfg;
        Fighter a, b;
        Duel duel;
        FighterInput ia, ib;
        List<HitResult> hits;

        [SetUp]
        public void SetUp()
        {
            cfg = new CombatConfig();
            Build();
        }

        void Build()
        {
            a = new Fighter("A", cfg, ComboBook.IlLeone());
            b = new Fighter("B", cfg, new ComboBook());
            duel = new Duel(cfg, a, b) { DistanceCm = 200 };
            ia = new FighterInput { Stance = Stance.Top };
            ib = new FighterInput { Stance = Stance.Top };
            hits = new List<HitResult>();
            duel.HitResolved += r => hits.Add(r);
            Step(10); // let both guards settle on Top
        }

        void Step(int frames = 1)
        {
            for (int i = 0; i < frames; i++)
            {
                duel.Tick(ia, ib);
                ia.Light = ia.Heavy = ia.Cancel = ia.Dodge = false;
                ib.Light = ib.Heavy = ib.Cancel = ib.Dodge = false;
            }
        }

        /// <summary>Steps until the next input applied will be exactly <paramref name="d"/> frames before f's impact.</summary>
        void StepUntilInputIsFramesBeforeImpact(Fighter f, int d)
        {
            int guard = 0;
            while (f.FramesToImpact != d + 1)
            {
                Assert.AreEqual(FighterState.Windup, f.State, "attacker left windup early");
                Step();
                Assert.Less(++guard, 200);
            }
        }

        HitResult StepUntilHit()
        {
            int start = hits.Count;
            for (int i = 0; i < 200 && hits.Count == start; i++) Step();
            Assert.Greater(hits.Count, start, "no hit resolved");
            return hits[hits.Count - 1];
        }

        void SetGuard(ref FighterInput input, Stance s, bool block)
        {
            input.Stance = s;
            input.Block = block;
        }

        // ------------------------------------------------------------------ basics

        [Test]
        public void LightLandsAfter500msForFullDamage()
        {
            ia.Stance = Stance.Left;
            ia.Light = true;
            int startFrame = duel.Frame + 1;
            var r = StepUntilHit();
            Assert.AreEqual(HitOutcome.Hit, r.Outcome);
            Assert.AreEqual(cfg.LightDamage, r.DamageDealt);
            Assert.AreEqual(cfg.MaxHealth - cfg.LightDamage, b.Health);
            Assert.AreEqual(cfg.LightWindupFrames, duel.Frame - startFrame + 1);
            Assert.AreEqual(FighterState.HitStun, b.State);
        }

        [Test]
        public void HeavyLandsAfter800ms()
        {
            ia.Heavy = true;
            int startFrame = duel.Frame + 1;
            var r = StepUntilHit();
            Assert.AreEqual(cfg.HeavyWindupFrames, duel.Frame - startFrame + 1);
            Assert.AreEqual(cfg.HeavyDamage, r.DamageDealt);
        }

        [Test]
        public void MatchingGuardBlocksForChipAndCostsBlockerStamina()
        {
            SetGuard(ref ib, Stance.Right, true);
            Step(10);
            ia.Stance = Stance.Right;
            ia.Heavy = true;
            var r = StepUntilHit();
            Assert.AreEqual(HitOutcome.Blocked, r.Outcome);
            Assert.AreEqual(cfg.HeavyDamage * cfg.ChipPercent / 100, r.DamageDealt);
            Assert.AreEqual(cfg.MaxStamina - cfg.BlockStamina, b.Stamina);
        }

        [Test]
        public void WrongGuardTakesFullHit()
        {
            SetGuard(ref ib, Stance.Left, true);
            Step(10);
            ia.Stance = Stance.Right;
            ia.Light = true;
            Assert.AreEqual(HitOutcome.Hit, StepUntilHit().Outcome);
        }

        [Test]
        public void ChipDamageCannotFinish()
        {
            SetGuard(ref ib, Stance.Top, true);
            Step(10);
            // Bring B to 2 health with clean hits is slow; use a config with tiny health instead.
            cfg.MaxHealth = 2;
            Build();
            SetGuard(ref ib, Stance.Top, true);
            Step(10);
            ia.Heavy = true;
            var r = StepUntilHit();
            Assert.AreEqual(HitOutcome.Blocked, r.Outcome);
            Assert.AreEqual(1, b.Health);
        }

        [Test]
        public void OutOfRangeMisses()
        {
            duel.DistanceCm = cfg.AttackRangeCm + 1;
            ia.Light = true;
            var r = StepUntilHit();
            Assert.AreEqual(HitOutcome.Miss, r.Outcome);
            Assert.AreEqual(cfg.MaxHealth, b.Health);
        }

        // ------------------------------------------------------------------ stances

        [Test]
        public void GuardTakesSixFramesToMove()
        {
            SetGuard(ref ib, Stance.Top, true);
            ia.Stance = Stance.Left;
            Step(10);
            ia.Heavy = true;
            Step();
            StepUntilInputIsFramesBeforeImpact(a, cfg.StanceSwitchFrames);
            ib.Stance = Stance.Left; // exactly in time
            Assert.AreEqual(HitOutcome.Blocked, StepUntilHit().Outcome);

            Build();
            SetGuard(ref ib, Stance.Top, true);
            ia.Stance = Stance.Left;
            Step(10);
            ia.Heavy = true;
            Step();
            StepUntilInputIsFramesBeforeImpact(a, cfg.StanceSwitchFrames - 1);
            ib.Stance = Stance.Left; // one frame late
            Assert.AreEqual(HitOutcome.Hit, StepUntilHit().Outcome);
        }

        [Test]
        public void AttackDirectionFollowsStanceUntilItLocks()
        {
            ia.Stance = Stance.Left;
            ia.Heavy = true;
            Step();
            StepUntilInputIsFramesBeforeImpact(a, cfg.HeavyLockFrames);
            ia.Stance = Stance.Right;
            Step();
            Assert.AreEqual(Stance.Right, a.CurrentAttack.Direction, "still free to change");
            ia.Stance = Stance.Top;
            Step();
            Assert.AreEqual(Stance.Right, a.CurrentAttack.Direction, "locked");
        }

        // ------------------------------------------------------------------ parry

        [Test]
        public void TimedPressParriesHeavy()
        {
            ib.Stance = Stance.Left;
            ia.Stance = Stance.Left;
            Step(10);
            ia.Heavy = true;
            Step();
            StepUntilInputIsFramesBeforeImpact(a, cfg.HeavyParryWindowFrames);
            ib.Block = true;
            var r = StepUntilHit();
            Assert.AreEqual(HitOutcome.Parried, r.Outcome);
            Assert.AreEqual(0, r.DamageDealt);
            Assert.AreEqual(FighterState.Staggered, a.State);
            Assert.AreEqual(cfg.MaxStamina - cfg.HeavyStamina - cfg.ParriedStamina, a.Stamina);
            Assert.IsTrue(b.CounterReady(duel.Frame));
        }

        [Test]
        public void TapReleasedBeforeImpactStillParries()
        {
            ia.Heavy = true;
            Step();
            StepUntilInputIsFramesBeforeImpact(a, 4);
            ib.Block = true;
            Step(2);
            ib.Block = false;
            Assert.AreEqual(HitOutcome.Parried, StepUntilHit().Outcome);
        }

        [Test]
        public void EarlyPressIsOnlyABlock()
        {
            ia.Heavy = true;
            Step();
            StepUntilInputIsFramesBeforeImpact(a, cfg.HeavyParryWindowFrames + 1);
            ib.Block = true;
            Assert.AreEqual(HitOutcome.Blocked, StepUntilHit().Outcome);
        }

        [Test]
        public void LightParryWindowIsShorter()
        {
            ia.Light = true;
            Step();
            StepUntilInputIsFramesBeforeImpact(a, cfg.LightParryWindowFrames + 1);
            ib.Block = true;
            Assert.AreEqual(HitOutcome.Blocked, StepUntilHit().Outcome);

            Build();
            ia.Light = true;
            Step();
            StepUntilInputIsFramesBeforeImpact(a, cfg.LightParryWindowFrames);
            ib.Block = true;
            Assert.AreEqual(HitOutcome.Parried, StepUntilHit().Outcome);
        }

        [Test]
        public void FailedParryLocksOutTheNextParry()
        {
            ia.Light = true;
            Step(5);
            // B taps far too early: the attempt fails and starts the lockout.
            ib.Block = true;
            Step();
            ib.Block = false;
            Step(cfg.HeavyParryWindowFrames + 1);
            Assert.IsTrue(b.ParryLockedOut(duel.Frame + 1));
            // A second, well-timed press inside the lockout is only a block.
            StepUntilInputIsFramesBeforeImpact(a, 3);
            Assert.IsTrue(b.ParryLockedOut(duel.Frame + 1));
            ib.Block = true;
            Assert.AreEqual(HitOutcome.Blocked, StepUntilHit().Outcome);
        }

        // ------------------------------------------------------------------ feints

        [Test]
        public void HeavyCanBeFeintedEarly()
        {
            ia.Heavy = true;
            Step(5);
            ia.Cancel = true;
            Step();
            Assert.AreEqual(FighterState.FeintRecovery, a.State);
            Assert.AreEqual(cfg.MaxStamina - cfg.HeavyStamina - cfg.FeintStamina, a.Stamina);
            Step(cfg.FeintRecoveryFrames);
            Assert.AreEqual(FighterState.Idle, a.State);
            Step(60);
            Assert.AreEqual(0, hits.Count, "a feinted attack never lands");
        }

        [Test]
        public void HeavyCommitsInTheLast300ms()
        {
            ia.Heavy = true;
            Step();
            StepUntilInputIsFramesBeforeImpact(a, cfg.FeintCommitFrames - 1);
            ia.Cancel = true;
            Step();
            Assert.AreEqual(FighterState.Windup, a.State);
            Assert.AreEqual(HitOutcome.Hit, StepUntilHit().Outcome);
        }

        [Test]
        public void LightsCannotBeFeinted()
        {
            ia.Light = true;
            Step(2);
            ia.Cancel = true;
            Step();
            Assert.AreEqual(FighterState.Windup, a.State);
        }

        [Test]
        public void FeintMakesAReactiveParryPressFail()
        {
            ia.Heavy = true;
            Step(10);
            ib.Block = true;   // B reacts with a parry press...
            Step();
            ib.Block = false;
            ia.Cancel = true;  // ...and A feints
            Step();
            Assert.AreEqual(FighterState.FeintRecovery, a.State);
            Step(cfg.HeavyParryWindowFrames);
            Assert.IsTrue(b.ParryLockedOut(duel.Frame + 1), "B's parry attempt failed");
        }

        // ------------------------------------------------------------------ dodge and counter

        [Test]
        public void DodgeInvulnerabilityAvoidsTheHit()
        {
            ia.Heavy = true;
            Step();
            StepUntilInputIsFramesBeforeImpact(a, 10);
            ib.Dodge = true;
            ib.DodgeDirection = DodgeDirection.Left;
            Assert.AreEqual(HitOutcome.Dodged, StepUntilHit().Outcome);
            Assert.AreEqual(cfg.MaxStamina - cfg.DodgeStamina, b.Stamina);
        }

        [Test]
        public void DodgingTooEarlyGetsHit()
        {
            ia.Heavy = true;
            Step();
            StepUntilInputIsFramesBeforeImpact(a, 30);
            ib.Dodge = true;
            ib.DodgeDirection = DodgeDirection.Back;
            Assert.AreEqual(HitOutcome.Hit, StepUntilHit().Outcome);
        }

        void ParryAHeavyFrom(Stance dir)
        {
            ia.Stance = dir;
            ib.Stance = dir;
            Step(10);
            ia.Heavy = true;
            Step();
            StepUntilInputIsFramesBeforeImpact(a, 5);
            ib.Block = true;
            Assert.AreEqual(HitOutcome.Parried, StepUntilHit().Outcome);
            ib.Block = false;
        }

        [Test]
        public void DodgeTowardTheParriedAttackCountersUnblockably()
        {
            ParryAHeavyFrom(Stance.Left);
            ib.Dodge = true;
            ib.DodgeDirection = DodgeDirection.Left;
            Step();
            Assert.AreEqual(AttackKind.Counter, b.CurrentAttack.Kind);
            ia.Block = true; // A holds a matching guard; it does not matter
            ia.Stance = Stance.Left;
            var r = StepUntilHit();
            Assert.AreEqual(HitOutcome.Unblockable, r.Outcome);
            Assert.AreEqual(cfg.CounterDamage, r.DamageDealt);
        }

        [Test]
        public void TopAttackIsCounteredByDodgingBack()
        {
            ParryAHeavyFrom(Stance.Top);
            ib.Dodge = true;
            ib.DodgeDirection = DodgeDirection.Back;
            Step();
            Assert.AreEqual(FighterState.Windup, b.State);
            Assert.AreEqual(AttackKind.Counter, b.CurrentAttack.Kind);
        }

        [Test]
        public void WrongDirectionDodgeIsJustADodge()
        {
            ParryAHeavyFrom(Stance.Left);
            ib.Dodge = true;
            ib.DodgeDirection = DodgeDirection.Right;
            Step();
            Assert.AreEqual(FighterState.Dodging, b.State);
        }

        [Test]
        public void CounterWindowExpiresAfter400ms()
        {
            ParryAHeavyFrom(Stance.Right);
            Step(cfg.CounterWindowFrames);
            ib.Dodge = true;
            ib.DodgeDirection = DodgeDirection.Right;
            Step();
            Assert.AreEqual(FighterState.Dodging, b.State);
        }

        [Test]
        public void LateCounterAfterALightParryCanBeDodged()
        {
            ia.Light = true;
            Step();
            StepUntilInputIsFramesBeforeImpact(a, 3);
            ib.Block = true;
            Assert.AreEqual(HitOutcome.Parried, StepUntilHit().Outcome);
            ib.Block = false;

            Step(cfg.CounterWindowFrames - 5);       // a slow reaction
            ib.Dodge = true;                         // Top light: counter by dodging back
            ib.DodgeDirection = DodgeDirection.Back;
            Step();
            Assert.AreEqual(AttackKind.Counter, b.CurrentAttack.Kind);

            // A's stun ends before the counter lands, so A can dodge it.
            int guard = 0;
            while (a.State != FighterState.Idle) { Step(); Assert.Less(++guard, 60); }
            Assert.AreEqual(FighterState.Windup, b.State, "counter still on its way");
            ia.Dodge = true;
            ia.DodgeDirection = DodgeDirection.Left;
            Assert.AreEqual(HitOutcome.Dodged, StepUntilHit().Outcome);
        }

        [Test]
        public void QuickCounterAfterAHeavyParryLands()
        {
            ParryAHeavyFrom(Stance.Top);
            ib.Dodge = true;
            ib.DodgeDirection = DodgeDirection.Back;
            Step();
            Assert.AreEqual(FighterState.Staggered, a.State);
            Assert.AreEqual(HitOutcome.Unblockable, StepUntilHit().Outcome);
        }

        // ------------------------------------------------------------------ combo

        void ChainNext(AttackKind kind)
        {
            // wait for the recovery after the previous hit, then press inside the combo window
            int guard = 0;
            while (!a.ComboWindowOpen) { Step(); Assert.Less(++guard, 200); }
            if (kind == AttackKind.Light) ia.Light = true; else ia.Heavy = true;
        }

        [Test]
        public void LLHFinisherGetsBonusWhenEveryHitLands()
        {
            ia.Light = true;
            StepUntilHit();
            ChainNext(AttackKind.Light);
            StepUntilHit();
            ChainNext(AttackKind.Heavy);
            Step();
            Assert.AreEqual("LLH", a.CurrentAttack.FinishesCombo);
            Assert.IsTrue(a.CurrentAttack.FinisherBonus);
            var r = StepUntilHit();
            int finisher = cfg.HeavyDamage + cfg.HeavyDamage * cfg.FinisherBonusPercent / 100;
            Assert.AreEqual(finisher, r.DamageDealt);
            Assert.AreEqual(cfg.MaxHealth - 2 * cfg.LightDamage - finisher, b.Health);
        }

        [Test]
        public void LLHFinisherLosesBonusIfAnEarlierHitWasBlocked()
        {
            ia.Light = true;
            StepUntilHit();
            SetGuard(ref ib, Stance.Top, true); // B recovers and blocks the second light
            ChainNext(AttackKind.Light);
            Assert.AreEqual(HitOutcome.Blocked, StepUntilHit().Outcome);
            ib.Block = false;
            ChainNext(AttackKind.Heavy);
            Step();
            Assert.AreEqual("LLH", a.CurrentAttack.FinishesCombo);
            Assert.IsFalse(a.CurrentAttack.FinisherBonus);
            Assert.AreEqual(cfg.HeavyDamage, a.CurrentAttack.Damage);
        }

        [Test]
        public void ChainedAttacksStart100msFaster()
        {
            ia.Light = true;
            StepUntilHit();
            ChainNext(AttackKind.Light);
            Step();
            Assert.AreEqual(cfg.LightWindupFrames - cfg.ChainSpeedupFrames, a.CurrentAttack.ImpactFrame);
        }

        [Test]
        public void NoComboAfterAMiss()
        {
            duel.DistanceCm = 1000;
            ia.Light = true;
            StepUntilHit();
            Step();
            Assert.AreEqual(FighterState.Recovery, a.State);
            Assert.IsFalse(a.ComboWindowOpen);
        }

        // ------------------------------------------------------------------ stamina

        [Test]
        public void RunningOutOfStaminaWindsYouDown()
        {
            cfg.MaxStamina = 10;
            Build();
            ib.Dodge = true;
            ib.DodgeDirection = DodgeDirection.Back;
            Step();
            Assert.IsTrue(b.WoundDown);
            Step(cfg.DodgeFrames);
            ib.Dodge = true;
            Step();
            Assert.AreNotEqual(FighterState.Dodging, b.State, "cannot dodge while wound down");

            SetGuard(ref ib, Stance.Top, true);
            Step(5);
            ia.Light = true;
            Assert.AreEqual(HitOutcome.GuardBreak, StepUntilHit().Outcome);
        }

        [Test]
        public void StaminaRegeneratesAfterADelay()
        {
            ia.Heavy = true;
            Step();
            int spent = a.Stamina;
            Step(cfg.StaminaRegenDelayFrames - 2);
            Assert.AreEqual(spent, a.Stamina);
            Step(CombatConfig.FramesPerSecond);
            Assert.Greater(a.Stamina, spent);
        }

        // ------------------------------------------------------------------ defeat and determinism

        [Test]
        public void DefeatResetsBothFighters()
        {
            cfg.MaxHealth = 10;
            Build();
            ia.Light = true;
            StepUntilHit();
            Assert.AreEqual(FighterState.Defeated, b.State);
            Step(cfg.DefeatResetFrames);
            Assert.AreEqual(FighterState.Idle, b.State);
            Assert.AreEqual(cfg.MaxHealth, b.Health);
        }

        [Test]
        public void SameInputsGiveTheSameFight()
        {
            Assert.AreEqual(RunScriptedFight(), RunScriptedFight());
        }

        string RunScriptedFight()
        {
            var config = new CombatConfig();
            var f1 = new Fighter("A", config, ComboBook.IlLeone());
            var f2 = new Fighter("B", config, new ComboBook());
            var d = new Duel(config, f1, f2);
            var brainA = new TrainingDummy(DummyMode.Attacker, 7);
            var brainB = new TrainingDummy(DummyMode.Attacker, 99);
            var trace = new System.Text.StringBuilder();
            d.HitResolved += r => trace.Append(d.Frame).Append(':').Append(r.Attacker.Name).Append(r.Outcome).Append(r.DamageDealt).Append(';');
            for (int i = 0; i < 60 * 60; i++) d.Tick(brainA.Think(f1, f2), brainB.Think(f2, f1));
            trace.Append(f1.Health).Append('/').Append(f2.Health);
            Assert.Greater(trace.Length, 20, "the dummies should have fought");
            return trace.ToString();
        }
    }
}
