using System;

namespace Machina.Combat
{
    /// <summary>Round and match rules, in whole frames at 60 fps.</summary>
    [Serializable]
    public sealed class MatchConfig
    {
        public int RoundsToWin = 5;               // GDD: first to 5 (best of 9)
        public int RoundFrames = 120 * 60;        // 120 s rounds
        public int CountdownFrames = 3 * 60;      // proto: "3, 2, 1, fight" before each round; fighters frozen
        public int RoundOverFrames = 3 * 60;      // proto: pause on the result before the reset
        /// <summary>
        /// Proto (the GDD doesn't say): when time runs out the team with more total health takes the
        /// round. Off, or level on health, the round scores for nobody.
        /// </summary>
        public bool TimeoutGoesToHealthLead = true;
    }

    public enum MatchPhase
    {
        Countdown,  // fighters at spawn and frozen
        Fighting,   // the round clock runs
        RoundOver,  // result shown; fighters keep animating but take no input
        MatchOver
    }

    public enum RoundEnd
    {
        Elimination,      // every fighter on the losing team is down
        Timeout,          // clock ran out; health lead decides
        Draw              // both teams down on the same frame, or level at the timeout
    }

    /// <summary>
    /// A full match on top of a <see cref="TeamFight"/>: countdown, timed rounds, round reset and
    /// first to <see cref="MatchConfig.RoundsToWin"/>. Deterministic and frame-stepped like the
    /// fight itself, so it ports into the Quantum simulation with it.
    ///
    /// A team loses the round when all its fighters are Defeated. When the 2v2 down and revive
    /// rule (decision D4) lands, "Defeated" here becomes "down and not revived".
    /// </summary>
    public sealed class Match
    {
        public const int NoTeam = -1;

        public readonly MatchConfig Rules;
        public readonly TeamFight Fight;

        public MatchPhase Phase { get; private set; }
        /// <summary>1-based number of the round being played or just finished.</summary>
        public int Round { get; private set; }
        public int PhaseFrame { get; private set; }
        public int WinnerTeam { get; private set; }

        readonly int[] score = new int[2];
        readonly FighterInput[] idle;

        public event Action<int> RoundStarting;              // round number; countdown begins (round 1 starts in the constructor: read Phase)
        public event Action<int> RoundFightStarted;          // round number; clock starts
        public event Action<int, RoundEnd> RoundEnded;       // winning team or NoTeam, how it ended
        public event Action<int> MatchEnded;                 // winning team

        public Match(MatchConfig rules, TeamFight fight)
        {
            Rules = rules;
            Fight = fight;
            idle = new FighterInput[fight.Count];
            WinnerTeam = NoTeam;
            StartRound();
        }

        public int Score(int team) { return score[team]; }

        /// <summary>Whole seconds left on the round clock, rounded up (what a HUD shows).</summary>
        public int SecondsLeft
        {
            get
            {
                int frames = Phase == MatchPhase.Fighting ? Rules.RoundFrames - PhaseFrame
                           : Phase == MatchPhase.Countdown ? Rules.RoundFrames : 0;
                if (frames < 0) frames = 0;
                return (frames + CombatConfig.FramesPerSecond - 1) / CombatConfig.FramesPerSecond;
            }
        }

        /// <summary>Whole seconds left in the pre-round countdown (3, 2, 1), or 0.</summary>
        public int CountdownSecondsLeft
        {
            get
            {
                if (Phase != MatchPhase.Countdown) return 0;
                int frames = Rules.CountdownFrames - PhaseFrame;
                return (frames + CombatConfig.FramesPerSecond - 1) / CombatConfig.FramesPerSecond;
            }
        }

        /// <param name="inputs">One input per fighter slot; ignored outside the Fighting phase.</param>
        public void Tick(FighterInput[] inputs)
        {
            switch (Phase)
            {
                case MatchPhase.Countdown:
                    PhaseFrame++;
                    if (PhaseFrame >= Rules.CountdownFrames)
                    {
                        Enter(MatchPhase.Fighting);
                        if (RoundFightStarted != null) RoundFightStarted(Round);
                    }
                    break;

                case MatchPhase.Fighting:
                    Fight.Tick(inputs);
                    PhaseFrame++;
                    CheckRoundOver();
                    break;

                case MatchPhase.RoundOver:
                    // Let attacks already in flight and death animations play out, but take no input.
                    Fight.Tick(idle);
                    PhaseFrame++;
                    if (PhaseFrame >= Rules.RoundOverFrames)
                    {
                        if (score[0] >= Rules.RoundsToWin || score[1] >= Rules.RoundsToWin)
                        {
                            WinnerTeam = score[0] >= Rules.RoundsToWin ? 0 : 1;
                            Enter(MatchPhase.MatchOver);
                            if (MatchEnded != null) MatchEnded(WinnerTeam);
                        }
                        else
                        {
                            StartRound();
                        }
                    }
                    break;

                case MatchPhase.MatchOver:
                    break;
            }
        }

        void CheckRoundOver()
        {
            bool zeroUp = Fight.TeamStanding(0);
            bool oneUp = Fight.TeamStanding(1);
            if (!zeroUp || !oneUp)
            {
                if (!zeroUp && !oneUp) EndRound(NoTeam, RoundEnd.Draw);
                else EndRound(zeroUp ? 0 : 1, RoundEnd.Elimination);
                return;
            }

            if (PhaseFrame >= Rules.RoundFrames)
            {
                int h0 = Fight.TeamHealth(0), h1 = Fight.TeamHealth(1);
                if (!Rules.TimeoutGoesToHealthLead || h0 == h1) EndRound(NoTeam, RoundEnd.Draw);
                else EndRound(h0 > h1 ? 0 : 1, RoundEnd.Timeout);
            }
        }

        void EndRound(int winner, RoundEnd how)
        {
            if (winner != NoTeam) score[winner]++;
            Enter(MatchPhase.RoundOver);
            if (RoundEnded != null) RoundEnded(winner, how);
        }

        void StartRound()
        {
            Round++;
            Fight.ResetFighters();
            Enter(MatchPhase.Countdown);
            if (RoundStarting != null) RoundStarting(Round);
        }

        void Enter(MatchPhase phase)
        {
            Phase = phase;
            PhaseFrame = 0;
        }
    }
}
