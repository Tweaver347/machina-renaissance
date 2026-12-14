using System;

namespace Machina.Combat
{
    /// <summary>
    /// A 1v1 fight between two <see cref="Fighter"/>s, stepped one 60 fps frame at a time.
    /// Each Tick takes both players' inputs for that frame, so it maps directly onto a rollback
    /// simulation step later (Photon Quantum 3 is the chosen netcode). Used by offline training;
    /// <see cref="TeamFight"/> is the 2v2 version.
    /// </summary>
    public sealed class Duel : CombatSim
    {
        public readonly Fighter A;
        public readonly Fighter B;

        /// <summary>Distance between the fighters in centimetres, set by whoever owns positions.</summary>
        public int DistanceCm = 200;

        int resetAtFrame = -1;

        public event Action RoundReset;

        public Duel(CombatConfig config, Fighter a, Fighter b) : base(config)
        {
            A = a;
            B = b;
            Attach(A);
            Attach(B);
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
            if (aHits) Resolve(A, B, DistanceCm);
            if (bHits) Resolve(B, A, DistanceCm);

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
    }
}
