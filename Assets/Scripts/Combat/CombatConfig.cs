using System;

namespace Machina.Combat
{
    /// <summary>
    /// Every combat number in one place, in whole frames at 60 fps and whole points, so the
    /// simulation stays deterministic (no floats) and can move into a rollback engine later.
    ///
    /// Values come from "Machina Renaissance: Combat design addendum v1". Almost all of them are
    /// marked (guess) there and are meant to be tuned in playtests. Values marked "proto" below
    /// are not in the addendum and were picked for this prototype.
    /// </summary>
    [Serializable]
    public sealed class CombatConfig
    {
        public const int FramesPerSecond = 60;

        // Health and damage
        public int MaxHealth = 300;           // Il Leone; Thomas 2026-12-11: 6 HUD segments of 50 (addendum v1 had 150)
        public int LightDamage = 12;
        public int HeavyDamage = 25;
        public int CounterDamage = 30;
        public int FinisherBonusPercent = 50; // +50% on the last hit of a combo
        public int ChipPercent = 15;          // damage that gets through a block; cannot finish below 1 health

        // Stamina (whole points; regen is tracked in hundredths internally)
        public int MaxStamina = 100;
        public int StaminaRegenPerSecond = 25;
        public int StaminaRegenDelayFrames = 48;   // 0.8 s without spending
        public int LightStamina = 8;
        public int HeavyStamina = 15;
        public int FeintStamina = 6;
        public int DodgeStamina = 12;
        public int DashStamina = 10;
        public int BlockStamina = 5;     // taken from the blocker
        public int ParriedStamina = 20;  // taken from the attacker
        public int WoundDownFrames = 120;          // 2 s
        public int WoundDownWindupPercent = 130;   // attacks 30% slower

        // Attack timings
        public int LightWindupFrames = 30;   // 500 ms to impact
        public int HeavyWindupFrames = 48;   // 800 ms
        public int CounterWindupFrames = 18; // 300 ms
        public int LightLockFrames = 12;     // direction locks 200 ms before impact
        public int HeavyLockFrames = 18;     // 300 ms
        public int LightRecoveryHitFrames = 18;
        public int HeavyRecoveryHitFrames = 30;
        public int LightRecoveryMissFrames = 24;
        public int HeavyRecoveryMissFrames = 42;
        public int CounterRecoveryFrames = 24;   // proto
        public int ComboWindowFrames = 18;       // after a connecting hit
        public int ChainSpeedupFrames = 6;       // chained attacks start 100 ms faster

        // Defence
        public int StanceSwitchFrames = 6;       // guard takes 100 ms to move
        public int HeavyParryWindowFrames = 12;  // press block in the last 200 ms
        public int LightParryWindowFrames = 9;   // last 150 ms
        public int FailedParryLockoutFrames = 18;
        public int HeavyParriedStunFrames = 42;
        public int LightParriedStunFrames = 30;
        public int CounterWindowFrames = 24;     // dodge toward the attack within 400 ms of a parry
        public int HitStunFrames = 18;           // proto

        // Feints: heavies only, until 300 ms before impact
        public int FeintCommitFrames = 18;
        public int FeintRecoveryFrames = 9;

        // Dodge
        public int DodgeFrames = 24;
        public int DodgeInvulnerableStart = 6;   // invulnerable 100 to 300 ms
        public int DodgeInvulnerableEnd = 18;

        // Space (centimetres, so the core needs no floats)
        public int AttackRangeCm = 260;          // proto

        // Team fights (2v2)
        public bool FriendlyFire = false;        // D3 proposal: off for the MVP. When off, attacks on a teammate whiff

        // Training
        public int DefeatResetFrames = 120;      // proto

        public int WindupFor(AttackKind kind)
        {
            switch (kind)
            {
                case AttackKind.Light: return LightWindupFrames;
                case AttackKind.Heavy: return HeavyWindupFrames;
                default: return CounterWindupFrames;
            }
        }

        public int LockFramesFor(AttackKind kind)
        {
            switch (kind)
            {
                case AttackKind.Light: return LightLockFrames;
                case AttackKind.Heavy: return HeavyLockFrames;
                default: return CounterWindupFrames; // counters are locked from the start
            }
        }

        public int DamageFor(AttackKind kind)
        {
            switch (kind)
            {
                case AttackKind.Light: return LightDamage;
                case AttackKind.Heavy: return HeavyDamage;
                default: return CounterDamage;
            }
        }

        public int StaminaFor(AttackKind kind)
        {
            switch (kind)
            {
                case AttackKind.Light: return LightStamina;
                case AttackKind.Heavy: return HeavyStamina;
                default: return 0;
            }
        }

        public int RecoveryFor(AttackKind kind, bool connected)
        {
            switch (kind)
            {
                case AttackKind.Light: return connected ? LightRecoveryHitFrames : LightRecoveryMissFrames;
                case AttackKind.Heavy: return connected ? HeavyRecoveryHitFrames : HeavyRecoveryMissFrames;
                default: return CounterRecoveryFrames;
            }
        }

        public int ParryWindowFor(AttackKind kind)
        {
            return kind == AttackKind.Light ? LightParryWindowFrames : HeavyParryWindowFrames;
        }

        public int ParriedStunFor(AttackKind kind)
        {
            return kind == AttackKind.Light ? LightParriedStunFrames : HeavyParriedStunFrames;
        }

        public static float FramesToSeconds(int frames)
        {
            return frames / (float)FramesPerSecond;
        }
    }
}
