using System;

namespace Machina.Combat
{
    /// <summary>
    /// Several fighters on two teams (the MVP is 2v2), stepped one 60 fps frame at a time.
    ///
    /// Each fighter has a target: the enemy it is locked on to. Its attacks resolve against that
    /// target only, if the target is within <see cref="CombatConfig.AttackRangeCm"/>. The target is
    /// picked by input (<see cref="FighterInput.Retarget"/>) so the lock-on rule (decision D2) can
    /// live in the input layer and stay rollback-safe; <see cref="NearestEnemy"/> is a helper for it.
    ///
    /// Positions are whole centimetres on the ground plane, set by whoever owns movement (the
    /// Unity view now, Quantum's physics later). Distances use an integer square root, so the
    /// whole step stays deterministic.
    ///
    /// Rounds, timers and scoring are not handled here; see <see cref="Match"/>.
    /// </summary>
    public sealed class TeamFight : CombatSim
    {
        public const int NoTarget = -1;

        readonly Fighter[] fighters;
        readonly int[] teams;
        readonly int[] targets;
        readonly int[] spawnX, spawnZ;
        readonly int[] posX, posZ;
        readonly bool[] pending;

        /// <param name="teams">Team (0 or 1) of each fighter, by slot.</param>
        public TeamFight(CombatConfig config, Fighter[] fighters, int[] teams) : base(config)
        {
            if (fighters == null || teams == null || fighters.Length != teams.Length)
                throw new ArgumentException("Every fighter needs a team.");
            this.fighters = (Fighter[])fighters.Clone();
            this.teams = (int[])teams.Clone();
            int n = fighters.Length;
            targets = new int[n];
            spawnX = new int[n]; spawnZ = new int[n];
            posX = new int[n]; posZ = new int[n];
            pending = new bool[n];
            for (int i = 0; i < n; i++)
            {
                if (teams[i] != 0 && teams[i] != 1) throw new ArgumentException("Teams are 0 and 1.");
                Attach(this.fighters[i]);
            }
            for (int i = 0; i < n; i++) targets[i] = FirstEnemy(i);
        }

        public int Count { get { return fighters.Length; } }
        public Fighter this[int slot] { get { return fighters[slot]; } }
        public int TeamOf(int slot) { return teams[slot]; }
        public int TargetOf(int slot) { return targets[slot]; }

        public int SlotOf(Fighter f)
        {
            for (int i = 0; i < fighters.Length; i++) if (fighters[i] == f) return i;
            return -1;
        }

        public bool AreTeammates(int a, int b) { return teams[a] == teams[b]; }

        // ------------------------------------------------------------------ positions

        public int XCm(int slot) { return posX[slot]; }
        public int ZCm(int slot) { return posZ[slot]; }

        public void SetPosition(int slot, int xCm, int zCm)
        {
            posX[slot] = xCm;
            posZ[slot] = zCm;
        }

        /// <summary>Where this slot stands when a round resets.</summary>
        public void SetSpawn(int slot, int xCm, int zCm)
        {
            spawnX[slot] = xCm;
            spawnZ[slot] = zCm;
        }

        public int DistanceCm(int a, int b)
        {
            long dx = Clamp((long)posX[a] - posX[b]);
            long dz = Clamp((long)posZ[a] - posZ[b]);
            return (int)ISqrt(dx * dx + dz * dz);
        }

        // 10,000 km is plenty and keeps dx² + dz² inside a long.
        static long Clamp(long d) { return d > 1000000000L ? 1000000000L : d < -1000000000L ? -1000000000L : d; }

        /// <summary>Floor of the square root, whole numbers only (deterministic on every machine).</summary>
        public static long ISqrt(long v)
        {
            if (v <= 0) return 0;
            long r = (long)Math.Sqrt(v); // starting guess only; corrected below so float error never leaks
            // Compare by division so the squares can never overflow.
            while (r > v / r) r--;
            while (r + 1 <= v / (r + 1)) r++;
            return r;
        }

        // ------------------------------------------------------------------ targets

        /// <summary>Closest enemy still standing, or <see cref="NoTarget"/>. Ties go to the lower slot.</summary>
        public int NearestEnemy(int slot)
        {
            int best = NoTarget, bestDist = int.MaxValue;
            for (int i = 0; i < fighters.Length; i++)
            {
                if (teams[i] == teams[slot] || fighters[i].State == FighterState.Defeated) continue;
                int d = DistanceCm(slot, i);
                if (d < bestDist) { best = i; bestDist = d; }
            }
            return best;
        }

        int FirstEnemy(int slot)
        {
            for (int i = 0; i < fighters.Length; i++) if (teams[i] != teams[slot]) return i;
            return NoTarget;
        }

        /// <summary>Teammates can only be targeted with friendly fire on; nobody targets themselves.</summary>
        public bool CanTarget(int slot, int target)
        {
            if (target < 0 || target >= fighters.Length || target == slot) return false;
            return teams[target] != teams[slot] || Config.FriendlyFire;
        }

        // ------------------------------------------------------------------ teams

        public bool TeamStanding(int team)
        {
            for (int i = 0; i < fighters.Length; i++)
                if (teams[i] == team && fighters[i].State != FighterState.Defeated) return true;
            return false;
        }

        public int TeamHealth(int team)
        {
            int sum = 0;
            for (int i = 0; i < fighters.Length; i++) if (teams[i] == team) sum += fighters[i].Health;
            return sum;
        }

        // ------------------------------------------------------------------ simulation

        /// <param name="inputs">One input per slot.</param>
        public void Tick(FighterInput[] inputs)
        {
            if (inputs == null || inputs.Length != fighters.Length)
                throw new ArgumentException("One input per fighter.");
            Frame++;

            for (int i = 0; i < fighters.Length; i++)
            {
                int r = inputs[i].Retarget - 1;
                if (inputs[i].Retarget != 0 && CanTarget(i, r)) targets[i] = r;
                fighters[i].ApplyInput(inputs[i], Frame);
            }
            for (int i = 0; i < fighters.Length; i++) fighters[i].Advance(Frame);

            // Snapshot every impact first, then resolve in slot order, so simultaneous hits trade.
            for (int i = 0; i < fighters.Length; i++) pending[i] = fighters[i].PendingImpact;
            for (int i = 0; i < fighters.Length; i++)
            {
                if (!pending[i]) continue;
                int t = targets[i];
                if (t == NoTarget) { Resolve(fighters[i], null, 0, true); continue; }
                bool teammate = teams[t] == teams[i];
                Resolve(fighters[i], fighters[t], DistanceCm(i, t), teammate && !Config.FriendlyFire);
            }
        }

        /// <summary>Full health and stamina, back to spawn, each targeting the first enemy slot.</summary>
        public void ResetFighters()
        {
            for (int i = 0; i < fighters.Length; i++)
            {
                fighters[i].Reset();
                posX[i] = spawnX[i];
                posZ[i] = spawnZ[i];
                targets[i] = FirstEnemy(i);
            }
        }
    }
}
