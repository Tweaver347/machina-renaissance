namespace Machina.Combat
{
    /// <summary>
    /// Directional guard / attack stance. Names are screen-relative as the player sees them:
    /// to block an attack shown on the Left, hold your guard on the Left.
    /// </summary>
    public enum Stance { Left = 0, Top = 1, Right = 2 }

    public enum AttackKind { Light = 0, Heavy = 1, Counter = 2 }

    /// <summary>Forward is the GDD's "Dash Forward" (W + Space); the others are dodges.</summary>
    public enum DodgeDirection { Left = 0, Right = 1, Back = 2, Forward = 3 }

    public enum FighterState
    {
        Idle,           // free to move, guard, attack or dodge
        Windup,         // attack on its way; heavies can be feinted early in the windup
        Recovery,       // attack is done; inside the combo window a new attack continues the chain
        FeintRecovery,  // just cancelled a heavy
        Dodging,
        Staggered,      // had an attack parried; wide open
        HitStun,        // took a clean hit
        Defeated
    }

    public enum HitOutcome
    {
        Miss,         // out of range, or defender already defeated
        Dodged,       // defender was inside dodge invulnerability
        Blocked,      // matching guard held: chip damage
        Parried,      // matching guard pressed just before impact: no damage, attacker staggered
        Hit,          // clean hit
        GuardBreak,   // blocked while Wound Down: the guard breaks and the hit lands in full
        Unblockable   // counter-attack connected
    }

    /// <summary>
    /// One frame of input for one fighter. Block is a held level; the other buttons are
    /// "pressed this frame" edges. This is the shape a rollback input struct takes.
    /// </summary>
    public struct FighterInput
    {
        public Stance Stance;
        public bool Block;
        public bool Light;
        public bool Heavy;
        public bool Cancel;
        public bool Dodge;
        public DodgeDirection DodgeDirection;
        /// <summary>
        /// Team fights only: 0 keeps the current target, n switches the target to slot n - 1.
        /// Lock-on choice is an input so every peer agrees on it under rollback. Ignored by Duel.
        /// </summary>
        public int Retarget;
    }

    public struct AttackInfo
    {
        public AttackKind Kind;
        public Stance Direction;
        public int Damage;
        public bool Unblockable;
        /// <summary>Name of the combo this attack finishes, or null.</summary>
        public string FinishesCombo;
        /// <summary>True when the finisher earned its bonus (every earlier hit in the chain landed).</summary>
        public bool FinisherBonus;
        /// <summary>Frames from the start of the windup to impact.</summary>
        public int ImpactFrame;
        /// <summary>Direction follows the attacker's stance until this many frames before impact.</summary>
        public int LockFramesBeforeImpact;
    }

    public struct HitResult
    {
        public Fighter Attacker;
        public Fighter Defender;
        public AttackInfo Attack;
        public HitOutcome Outcome;
        public int DamageDealt;
    }

    public static class StanceUtil
    {
        /// <summary>The dodge that turns a parry of an attack from this direction into a counter.</summary>
        public static DodgeDirection CounterDodgeFor(Stance attackDirection)
        {
            switch (attackDirection)
            {
                case Stance.Left: return DodgeDirection.Left;
                case Stance.Right: return DodgeDirection.Right;
                default: return DodgeDirection.Back;
            }
        }
    }
}
