namespace Machina.Combat
{
    /// <summary>
    /// One Automaton's combat state. Pure C#, whole numbers only, advanced one 60 fps frame at a
    /// time by a <see cref="CombatSim"/> (<see cref="Duel"/> or <see cref="TeamFight"/>). It never reads the clock or Unity, so the same inputs always give
    /// the same result, which is what a rollback simulation needs.
    /// </summary>
    public sealed class Fighter
    {
        public readonly string Name;
        public readonly CombatConfig Config;
        public readonly ComboBook Combos;

        // Health and stamina
        public int Health { get; private set; }
        int staminaCenti; // stamina in hundredths, so regen can be per-frame without floats
        public int Stamina { get { return staminaCenti / 100; } }
        int lastSpendFrame = int.MinValue / 2;
        public bool WoundDown { get; private set; }
        int woundDownUntil;
        bool nextBlockBreaks;

        // State machine
        public FighterState State { get; private set; }
        public int StateFrame { get; private set; }
        int stateLength;

        // Stance: Stance is what the player asked for (attacks use it); GuardStance is where the
        // guard actually is, which follows Stance after StanceSwitchFrames.
        public Stance Stance { get; private set; }
        public Stance GuardStance { get; private set; }
        int stanceSwitchLeft;

        // Guard and parry
        public bool BlockHeld { get; private set; }
        bool prevBlock;
        bool parryAttemptOpen;
        int parryPressFrame;
        int parryLockoutUntil;

        // Attack
        AttackInfo attack;
        public AttackInfo CurrentAttack { get { return attack; } }
        public bool IsAttacking { get { return State == FighterState.Windup; } }
        public int FramesToImpact { get { return State == FighterState.Windup ? attack.ImpactFrame - StateFrame : -1; } }
        public bool DirectionLocked { get { return State == FighterState.Windup && FramesToImpact <= attack.LockFramesBeforeImpact; } }
        internal bool PendingImpact;

        // Combo chain
        readonly AttackKind[] chain = new AttackKind[ComboBook.MaxChainLength];
        int chainLength;
        bool chainAllLanded;
        bool comboWindowOpen;
        public int ChainLength { get { return chainLength; } }
        public bool ChainAllLanded { get { return chainAllLanded; } }
        public AttackKind ChainAt(int index) { return chain[index]; }

        // Counter after parry
        int counterWindowUntil = -1;
        Stance counterDirection;
        public bool CounterReady(int frame) { return frame <= counterWindowUntil; }
        /// <summary>True while a failed parry stops block presses from counting as parries.</summary>
        public bool ParryLockedOut(int frame) { return frame < parryLockoutUntil; }
        public Stance CounterDirection { get { return counterDirection; } }

        // Dodge
        public DodgeDirection LastDodge { get; private set; }

        /// <summary>The fight this fighter is in; raises its combat events.</summary>
        internal CombatSim Sim;

        public Fighter(string name, CombatConfig config, ComboBook combos)
        {
            Name = name;
            Config = config;
            Combos = combos;
            Reset();
        }

        public void Reset()
        {
            Health = Config.MaxHealth;
            staminaCenti = Config.MaxStamina * 100;
            WoundDown = false;
            nextBlockBreaks = false;
            State = FighterState.Idle;
            StateFrame = 0;
            stateLength = 0;
            Stance = Stance.Top;
            GuardStance = Stance.Top;
            stanceSwitchLeft = 0;
            BlockHeld = false;
            prevBlock = false;
            parryAttemptOpen = false;
            parryLockoutUntil = 0;
            PendingImpact = false;
            chainLength = 0;
            chainAllLanded = true;
            comboWindowOpen = false;
            counterWindowUntil = -1;
        }

        public bool IsInvulnerable
        {
            get
            {
                return State == FighterState.Dodging
                    && StateFrame >= Config.DodgeInvulnerableStart
                    && StateFrame < Config.DodgeInvulnerableEnd;
            }
        }

        /// <summary>Guard is up: free (Idle) and either holding block or mid parry attempt.</summary>
        public bool GuardUp { get { return State == FighterState.Idle && (BlockHeld || parryAttemptOpen); } }

        public bool ComboWindowOpen { get { return State == FighterState.Recovery && comboWindowOpen && StateFrame < Config.ComboWindowFrames; } }

        // ------------------------------------------------------------------ input

        internal void ApplyInput(FighterInput input, int frame)
        {
            if (State == FighterState.Defeated) return;

            // Stance
            if (input.Stance != Stance)
            {
                Stance = input.Stance;
                // +1 because Advance runs later in this same frame: the guard arrives
                // exactly StanceSwitchFrames frames after the input.
                stanceSwitchLeft = Config.StanceSwitchFrames + 1;
            }
            if (State == FighterState.Windup && !DirectionLocked && attack.Kind != AttackKind.Counter)
                attack.Direction = Stance;

            // Block (held) and parry (the press)
            BlockHeld = input.Block;
            if (input.Block && !prevBlock && State == FighterState.Idle && frame >= parryLockoutUntil)
            {
                parryAttemptOpen = true;
                parryPressFrame = frame;
            }
            prevBlock = input.Block;

            switch (State)
            {
                case FighterState.Idle:
                    if (input.Dodge) TryDodge(input.DodgeDirection, frame);
                    else if (input.Heavy) TryStartAttack(AttackKind.Heavy, false, frame);
                    else if (input.Light) TryStartAttack(AttackKind.Light, false, frame);
                    break;

                case FighterState.Recovery:
                    if (ComboWindowOpen)
                    {
                        if (input.Heavy) TryStartAttack(AttackKind.Heavy, true, frame);
                        else if (input.Light) TryStartAttack(AttackKind.Light, true, frame);
                    }
                    break;

                case FighterState.Windup:
                    if (input.Cancel) TryFeint(frame);
                    break;
            }
        }

        // ------------------------------------------------------------------ actions

        bool TryStartAttack(AttackKind kind, bool chained, int frame)
        {
            // Attacks are allowed at 0 stamina (Wound Down makes them slower instead).
            SpendStamina(Config.StaminaFor(kind), frame);

            if (!chained || chainLength == 0 || chainLength >= ComboBook.MaxChainLength)
            {
                chainLength = 0;
                chainAllLanded = true;
            }
            chain[chainLength++] = kind;
            if (!Combos.IsPrefix(chain, chainLength))
            {
                // This attack does not continue any combo: it starts a new chain.
                chain[0] = kind;
                chainLength = 1;
                chainAllLanded = true;
            }
            var completed = Combos.Completed(chain, chainLength);

            int windup = Config.WindupFor(kind);
            if (chained && chainLength > 1) windup -= Config.ChainSpeedupFrames;
            if (WoundDown) windup = windup * Config.WoundDownWindupPercent / 100;

            int damage = Config.DamageFor(kind);
            bool bonus = completed != null && chainLength > 1 && chainAllLanded;
            if (bonus) damage += damage * Config.FinisherBonusPercent / 100;

            attack = new AttackInfo
            {
                Kind = kind,
                Direction = Stance,
                Damage = damage,
                Unblockable = false,
                FinishesCombo = completed != null ? completed.Name : null,
                FinisherBonus = bonus,
                ImpactFrame = windup,
                LockFramesBeforeImpact = Config.LockFramesFor(kind)
            };
            Enter(FighterState.Windup, windup);
            parryAttemptOpen = false;
            if (Sim != null) Sim.RaiseAttackStarted(this, attack);
            return true;
        }

        void StartCounter(int frame)
        {
            counterWindowUntil = -1;
            chainLength = 0;
            LastDodge = StanceUtil.CounterDodgeFor(counterDirection);
            attack = new AttackInfo
            {
                Kind = AttackKind.Counter,
                Direction = counterDirection,
                Damage = Config.CounterDamage,
                Unblockable = true,
                ImpactFrame = Config.CounterWindupFrames,
                LockFramesBeforeImpact = Config.CounterWindupFrames
            };
            Enter(FighterState.Windup, attack.ImpactFrame);
            parryAttemptOpen = false;
            if (Sim != null)
            {
                Sim.RaiseDodgeStarted(this, LastDodge, true);
                Sim.RaiseAttackStarted(this, attack);
            }
        }

        bool TryDodge(DodgeDirection direction, int frame)
        {
            if (direction != DodgeDirection.Forward && CounterReady(frame)
                && direction == StanceUtil.CounterDodgeFor(counterDirection))
            {
                StartCounter(frame);
                return true;
            }
            if (WoundDown || Stamina <= 0) return false;
            SpendStamina(direction == DodgeDirection.Forward ? Config.DashStamina : Config.DodgeStamina, frame);
            LastDodge = direction;
            Enter(FighterState.Dodging, Config.DodgeFrames);
            parryAttemptOpen = false;
            if (Sim != null) Sim.RaiseDodgeStarted(this, direction, false);
            return true;
        }

        bool TryFeint(int frame)
        {
            if (attack.Kind != AttackKind.Heavy) return false;            // only heavies can be cancelled
            if (FramesToImpact <= Config.FeintCommitFrames) return false; // too late, the attack commits
            SpendStamina(Config.FeintStamina, frame);
            chainLength = 0;
            Enter(FighterState.FeintRecovery, Config.FeintRecoveryFrames);
            if (Sim != null) Sim.RaiseFeinted(this);
            return true;
        }

        // ------------------------------------------------------------------ simulation

        internal void Advance(int frame)
        {
            if (stanceSwitchLeft > 0 && --stanceSwitchLeft == 0) GuardStance = Stance;

            if (parryAttemptOpen && frame - parryPressFrame > Config.HeavyParryWindowFrames)
            {
                // Pressed and nothing came in time: counts as a failed parry.
                parryAttemptOpen = false;
                parryLockoutUntil = frame + Config.FailedParryLockoutFrames;
            }

            if (WoundDown && frame >= woundDownUntil) WoundDown = false;

            if (frame - lastSpendFrame >= Config.StaminaRegenDelayFrames)
            {
                int max = Config.MaxStamina * 100;
                staminaCenti += Config.StaminaRegenPerSecond * 100 / CombatConfig.FramesPerSecond;
                if (staminaCenti > max) staminaCenti = max;
            }

            if (State == FighterState.Idle || State == FighterState.Defeated) return;

            StateFrame++;
            if (State == FighterState.Windup)
            {
                if (StateFrame >= attack.ImpactFrame) PendingImpact = true;
            }
            else if (StateFrame >= stateLength)
            {
                Enter(FighterState.Idle, 0);
            }
        }

        void Enter(FighterState state, int length)
        {
            State = state;
            StateFrame = 0;
            stateLength = length;
        }

        void SpendStamina(int amount, int frame)
        {
            if (amount <= 0) return;
            lastSpendFrame = frame;
            staminaCenti -= amount * 100;
            if (staminaCenti <= 0)
            {
                staminaCenti = 0;
                if (!WoundDown)
                {
                    WoundDown = true;
                    woundDownUntil = frame + Config.WoundDownFrames;
                    nextBlockBreaks = true;
                    if (Sim != null) Sim.RaiseWoundDown(this);
                }
            }
        }

        // ------------------------------------------------------------------ hit resolution (called by CombatSim)

        /// <summary>Did a block press land inside the parry window for an attack of this kind?</summary>
        internal bool ParriesNow(AttackKind kind, int frame)
        {
            return parryAttemptOpen && frame - parryPressFrame <= Config.ParryWindowFor(kind);
        }

        internal bool ConsumeGuardBreak()
        {
            if (!WoundDown || !nextBlockBreaks) return false;
            nextBlockBreaks = false;
            return true;
        }

        internal void OnParrySucceeded(Stance attackDirection, int frame)
        {
            parryAttemptOpen = false;
            counterDirection = attackDirection;
            counterWindowUntil = frame + Config.CounterWindowFrames;
        }

        internal void OnBlocked(int chip, int frame)
        {
            TakeDamage(chip, true);
            SpendStamina(Config.BlockStamina, frame);
        }

        internal void OnHitTaken(int damage)
        {
            TakeDamage(damage, false);
            if (State == FighterState.Defeated) return;
            PendingImpact = false;
            chainLength = 0;
            parryAttemptOpen = false;
            counterWindowUntil = -1;
            Enter(FighterState.HitStun, Config.HitStunFrames);
        }

        void TakeDamage(int damage, bool chip)
        {
            Health -= damage;
            if (chip && Health < 1) Health = 1; // chip damage cannot finish a fighter
            if (Health <= 0)
            {
                Health = 0;
                PendingImpact = false;
                Enter(FighterState.Defeated, 0);
            }
        }

        /// <summary>The attacker's side of an impact: recovery, combo bookkeeping, stagger.</summary>
        internal void OnAttackResolved(HitOutcome outcome, int frame)
        {
            PendingImpact = false;
            if (State != FighterState.Windup) return; // interrupted on the same frame

            bool landed = outcome == HitOutcome.Hit || outcome == HitOutcome.Unblockable || outcome == HitOutcome.GuardBreak;
            bool connected = landed || outcome == HitOutcome.Blocked;
            if (!landed) chainAllLanded = false;

            if (outcome == HitOutcome.Parried)
            {
                chainLength = 0;
                SpendStamina(Config.ParriedStamina, frame);
                Enter(FighterState.Staggered, Config.ParriedStunFor(attack.Kind));
                return;
            }

            if (attack.FinishesCombo != null || attack.Kind == AttackKind.Counter) chainLength = 0;
            comboWindowOpen = connected && attack.Kind != AttackKind.Counter;
            if (!connected) chainLength = 0;
            Enter(FighterState.Recovery, Config.RecoveryFor(attack.Kind, connected));
        }
    }
}
