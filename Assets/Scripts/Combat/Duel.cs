using System;

namespace Machina.Combat
{
    /// <summary>
    /// A 1v1 fight between two <see cref="Fighter"/>s, stepped one 60 fps frame at a time.
    /// Each Tick takes both players' inputs for that frame, so it maps directly onto a rollback
    /// simulation step later (Photon Quantum 3 is the chosen netcode).
    /// </summary>
    public sealed class Duel
    {
        public readonly CombatConfig Config;
        public readonly Fighter A;
        public readonly Fighter B;

        /// <summary>Frames simulated so far.</summary>
        public int Frame { get; private set; }

        /// <summary>Distance between the fighters in centimetres, set by whoever owns positions.</summary>
        public int DistanceCm = 200;

        int resetAtFrame = -1;

        public event Action<Fighter, AttackInfo> AttackStarted;
        public event Action<Fighter> Feinted;
        public event Action<Fighter, DodgeDirection, bool> DodgeStarted; // bool: dodge into counter
        public event Action<HitResult> HitResolved;
        public event Action<Fighter> WoundDownStarted;
        public event Action<Fighter> Defeated;
        public event Action RoundReset;

        public Duel(CombatConfig config, Fighter a, Fighter b)
        {
            Config = config;
            A = a;
            B = b;
            A.Duel = this;
            B.Duel = this;
        }

        public Fighter OpponentOf(Fighter f) { return f == A ? B : A; }

        public void Tick(FighterInput inputA, FighterInput inputB)
        {
            Frame++;

            A.ApplyInput(inputA, Frame);
            B.ApplyInput(inputB, Frame);
            A.Advance(Frame);
            B.Advance(Frame);

            // Resolve both impacts from the same snapshot so simultaneous hits trade.
            bool aHits = A.PendingImpact;
            bool bHits = B.PendingImpact;
            if (aHits) Resolve(A, B);
            if (bHits) Resolve(B, A);

            if (resetAtFrame < 0 && (A.State == FighterState.Defeated || B.State == FighterState.Defeated))
                resetAtFrame = Frame + Config.DefeatResetFrames;

            if (resetAtFrame >= 0 && Frame >= resetAtFrame)
            {
                resetAtFrame = -1;
                A.Reset();
                B.Reset();
                if (RoundReset != null) RoundReset();
            }
        }

        void Resolve(Fighter attacker, Fighter defender)
        {
            var attack = attacker.CurrentAttack;
            HitOutcome outcome;
            int damage = 0;

            if (defender.State == FighterState.Defeated || DistanceCm > Config.AttackRangeCm)
            {
                outcome = HitOutcome.Miss;
            }
            else if (defender.IsInvulnerable)
            {
                outcome = HitOutcome.Dodged;
            }
            else if (attack.Unblockable)
            {
                outcome = HitOutcome.Unblockable;
                damage = attack.Damage;
            }
            else if (defender.GuardUp && defender.GuardStance == attack.Direction)
            {
                if (defender.ParriesNow(attack.Kind, Frame))
                {
                    outcome = HitOutcome.Parried;
                }
                else if (defender.ConsumeGuardBreak())
                {
                    outcome = HitOutcome.GuardBreak;
                    damage = attack.Damage;
                }
                else
                {
                    outcome = HitOutcome.Blocked;
                    damage = attack.Damage * Config.ChipPercent / 100;
                }
            }
            else
            {
                outcome = HitOutcome.Hit;
                damage = attack.Damage;
            }

            int before = defender.Health;
            switch (outcome)
            {
                case HitOutcome.Parried:
                    defender.OnParrySucceeded(attack.Direction, Frame);
                    break;
                case HitOutcome.Blocked:
                    defender.OnBlocked(damage, Frame);
                    break;
                case HitOutcome.Hit:
                case HitOutcome.GuardBreak:
                case HitOutcome.Unblockable:
                    defender.OnHitTaken(damage);
                    break;
            }
            attacker.OnAttackResolved(outcome, Frame);

            if (HitResolved != null)
            {
                HitResolved(new HitResult
                {
                    Attacker = attacker,
                    Defender = defender,
                    Attack = attack,
                    Outcome = outcome,
                    DamageDealt = before - defender.Health
                });
            }
            if (defender.State == FighterState.Defeated && before > 0 && Defeated != null) Defeated(defender);
        }

        internal void RaiseAttackStarted(Fighter f, AttackInfo a) { if (AttackStarted != null) AttackStarted(f, a); }
        internal void RaiseFeinted(Fighter f) { if (Feinted != null) Feinted(f); }
        internal void RaiseDodgeStarted(Fighter f, DodgeDirection d, bool counter) { if (DodgeStarted != null) DodgeStarted(f, d, counter); }
        internal void RaiseWoundDown(Fighter f) { if (WoundDownStarted != null) WoundDownStarted(f); }
    }
}
