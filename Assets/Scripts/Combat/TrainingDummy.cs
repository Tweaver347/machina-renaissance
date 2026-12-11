namespace Machina.Combat
{
    public enum DummyMode
    {
        Passive,  // stands still, guard down: practise combos and finishers
        Blocker,  // reads your attack direction and blocks it after a reaction delay: practise feints and direction changes
        Attacker  // attacks from random directions, sometimes feints: practise block, parry and the dodge-counter
    }

    /// <summary>
    /// Produces the training dummy's input each frame. Deterministic: it uses its own seeded
    /// random generator and only reads fighter state, never the clock.
    /// </summary>
    public sealed class TrainingDummy
    {
        public DummyMode Mode;
        public int ReactionFrames = 15;          // 250 ms to read and match an incoming direction
        public int FeintChancePercent = 30;      // of heavies
        public int AttackRestFrames = 150;       // at least 2.5 s between attacks, so fights flow in real time
        public int AttackRestJitterFrames = 90;  // plus up to 1.5 s more

        uint rng;
        Stance guard = Stance.Top;
        Stance seenDirection;
        int seenFrames;

        // Attacker plan
        int restFrames = 150;
        bool planFeint;
        bool feinted;
        int followUpIn = -1;

        public TrainingDummy(DummyMode mode, uint seed = 12345)
        {
            Mode = mode;
            rng = seed == 0 ? 1u : seed;
        }

        int Next(int maxExclusive)
        {
            // xorshift32
            rng ^= rng << 13;
            rng ^= rng >> 17;
            rng ^= rng << 5;
            return (int)(rng % (uint)maxExclusive);
        }

        public FighterInput Think(Fighter self, Fighter opponent)
        {
            var input = new FighterInput { Stance = guard };
            switch (Mode)
            {
                case DummyMode.Passive:
                    input.Stance = Stance.Top;
                    break;

                case DummyMode.Blocker:
                    input.Block = true;
                    ReadIncoming(opponent);
                    input.Stance = guard;
                    break;

                case DummyMode.Attacker:
                    ThinkAttacker(self, opponent, ref input);
                    break;
            }
            return input;
        }

        void ReadIncoming(Fighter opponent)
        {
            if (opponent.State != FighterState.Windup) { seenFrames = 0; return; }
            var dir = opponent.CurrentAttack.Direction;
            if (seenFrames == 0 || dir != seenDirection) { seenDirection = dir; seenFrames = 1; }
            else seenFrames++;
            if (seenFrames >= ReactionFrames) guard = seenDirection;
        }

        void ThinkAttacker(Fighter self, Fighter opponent, ref FighterInput input)
        {
            input.Stance = guard;

            if (self.State == FighterState.Windup)
            {
                input.Stance = self.CurrentAttack.Direction;
                if (planFeint && !feinted && self.CurrentAttack.Kind == AttackKind.Heavy
                    && self.FramesToImpact == self.Config.FeintCommitFrames + 6)
                {
                    input.Cancel = true;
                    feinted = true;
                    followUpIn = self.Config.FeintRecoveryFrames + 1;
                }
                return;
            }

            if (followUpIn > 0)
            {
                // After a feint, throw a quick light from a new direction.
                if (--followUpIn == 0 && self.State == FighterState.Idle)
                {
                    guard = (Stance)Next(3);
                    input.Stance = guard;
                    input.Light = true;
                    restFrames = AttackRestFrames + Next(AttackRestJitterFrames);
                }
                return;
            }

            if (self.State != FighterState.Idle) return;

            // Between attacks the dummy holds a random guard, so you can also practise hitting the open side.
            input.Block = true;
            ReadIncoming(opponent);
            input.Stance = guard;

            if (--restFrames > 0) return;

            guard = (Stance)Next(3);
            input.Stance = guard;
            input.Block = false;
            bool heavy = Next(100) < 60;
            if (heavy) input.Heavy = true; else input.Light = true;
            planFeint = heavy && Next(100) < FeintChancePercent;
            feinted = false;
            restFrames = AttackRestFrames + Next(AttackRestJitterFrames);
        }
    }
}
