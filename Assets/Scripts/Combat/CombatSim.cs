using System;

namespace Machina.Combat
{
    /// <summary>
    /// What every fight simulation shares: the frame counter, the combat events the view layer
    /// listens to, and the rules for resolving one attack against one defender.
    /// <see cref="Duel"/> is the 1v1 training fight; <see cref="TeamFight"/> is the 2v2 one.
    /// </summary>
    public abstract class CombatSim
    {
        public readonly CombatConfig Config;

        /// <summary>Frames simulated so far.</summary>
        public int Frame { get; protected set; }

        public event Action<Fighter, AttackInfo> AttackStarted;
        public event Action<Fighter> Feinted;
        public event Action<Fighter, DodgeDirection, bool> DodgeStarted; // bool: dodge into counter
        public event Action<HitResult> HitResolved;
        public event Action<Fighter> WoundDownStarted;
        public event Action<Fighter> Defeated;

        protected CombatSim(CombatConfig config)
        {
            Config = config;
        }

        protected void Attach(Fighter f) { f.Sim = this; }

        /// <summary>
        /// Resolves the attack <paramref name="attacker"/> is landing this frame against
        /// <paramref name="defender"/>. <paramref name="forceMiss"/> makes it whiff without
        /// touching the defender (used when friendly fire is off).
        /// </summary>
        protected void Resolve(Fighter attacker, Fighter defender, int distanceCm, bool forceMiss = false)
        {
            var attack = attacker.CurrentAttack;
            HitOutcome outcome;
            int damage = 0;

            if (forceMiss || defender == null || defender.State == FighterState.Defeated || distanceCm > Config.AttackRangeCm)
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

            int before = defender != null ? defender.Health : 0;
            if (defender != null && outcome != HitOutcome.Miss)
            {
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
                    DamageDealt = defender != null ? before - defender.Health : 0
                });
            }
            if (defender != null && defender.State == FighterState.Defeated && before > 0 && Defeated != null) Defeated(defender);
        }

        internal void RaiseAttackStarted(Fighter f, AttackInfo a) { if (AttackStarted != null) AttackStarted(f, a); }
        internal void RaiseFeinted(Fighter f) { if (Feinted != null) Feinted(f); }
        internal void RaiseDodgeStarted(Fighter f, DodgeDirection d, bool counter) { if (DodgeStarted != null) DodgeStarted(f, d, counter); }
        internal void RaiseWoundDown(Fighter f) { if (WoundDownStarted != null) WoundDownStarted(f); }
    }
}
