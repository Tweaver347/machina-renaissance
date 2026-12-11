using System.Collections.Generic;
using Machina.Combat;
using UnityEngine;

namespace Machina.Game
{
    /// <summary>
    /// Runs the offline training duel: builds the training coliseum (<see cref="Arena.ArenaBuilder"/>), steps the deterministic
    /// <see cref="Duel"/> at a fixed 60 fps, moves the fighters, drives the camera and draws the HUD.
    /// Everything that decides who wins an exchange lives in Machina.Combat; this class only
    /// feeds it input and shows the result.
    /// </summary>
    public sealed class DuelDirector : MonoBehaviour
    {
        public CombatConfig Config = new CombatConfig();
        public DummyMode StartMode = DummyMode.Attacker;

        [Header("Movement (placeholder values)")]
        public float WalkSpeed = 1.2f;         // locked-on guarded strafe: slow and deliberate
        public float RunSpeed = 3f;            // unlocked run (a heavy automaton, not a sprinter)
        public float SprintSpeed = 4.5f;       // unlocked, holding Left Shift / left stick click

        [Header("Weight (these are clockwork mechs)")]
        public float Acceleration = 4.5f;      // m/s² to get the bulk moving
        public float SprintAcceleration = 2.5f;// sprint builds up slowly
        public float Deceleration = 7f;        // m/s² to plant and stop
        public float TurnSpeed = 220f;         // degrees per second when not locked on
        public float SprintTurnSpeed = 110f;   // wide, committed turns at a sprint
        Vector3 moveVelocity;
        public float LockOnRange = 15f;        // how far away an enemy can be locked on to
        public float LockedPlayerOpacity = 0.4f;
        public float MinDistance = 1.3f;
        public float StartDistance = 2.2f;
        public float DodgeDistance = 2f;
        public float DashDistance = 2.5f;
        public float DodgeOrbitDegrees = 35f;

        Duel duel;
        Fighter player;
        Fighter dummy;
        TrainingDummy dummyBrain;
        FighterView playerView;
        FighterView dummyView;
        readonly PlayerInputReader input = new PlayerInputReader();
        Camera cam;
        CombatCamera combatCam;
        bool lockedOn;                         // start free so the arena can be looked around
        readonly GuardReticle reticle = new GuardReticle();

        [Header("Health bars")]
        public int HealthSegments = 6;          // 6 x 50 HP with the default 300 health
        public float PlayerBarWidth = 440f;     // at 1080p; scales with screen height
        public float EnemyBarWidth = 230f;      // at 1080p and EnemyBarRefDistance
        public float EnemyBarRefDistance = 4f;
        public float EnemyBarAboveHead = 0.45f; // metres above the head bone
        readonly ParchmentHealthBar playerBar = new ParchmentHealthBar();
        readonly ParchmentHealthBar enemyBar = new ParchmentHealthBar();
        Transform enemyHead;
        float enemyFallbackHeight = 2.1f;

        float accumulator;
        const float Step = 1f / CombatConfig.FramesPerSecond;

        // Dodge motion (visual and positional; the combat core only knows distance)
        Vector3 dodgeFrom;
        Vector3 dodgeTo;
        int dodgeFrames;
        int dodgeFrame = -1;

        bool showHelp = true;
        bool paused;
        readonly List<LogLine> log = new List<LogLine>();
        struct LogLine { public string Text; public Color Color; public float Time; }

        // ------------------------------------------------------------------ setup

        void Start()
        {
            BuildArena();

            player = new Fighter("Il Leone", Config, ComboBook.IlLeone());
            dummy = new Fighter("Training Dummy", Config, new ComboBook());
            duel = new Duel(Config, player, dummy);
            dummyBrain = new TrainingDummy(StartMode);

            playerView = FighterView.Build("Il Leone", player, new Color(0.55f, 0.38f, 0.22f), new Color(0.85f, 0.65f, 0.2f), true);
            dummyView = FighterView.Build("Training Dummy", dummy, new Color(0.8f, 0.72f, 0.45f), new Color(0.6f, 0.1f, 0.1f), false);
            dummyView.MirrorSides = true; // faces the camera, so its left is screen right
            dummyView.transform.position = Vector3.zero;
            playerView.transform.position = new Vector3(0, 0, -StartDistance);
            FaceEachOther();

            FindEnemyHead();

            combatCam.Player = playerView.transform;
            combatCam.Target = dummyView.transform;
            combatCam.Input = input;

            duel.AttackStarted += OnAttackStarted;
            duel.Feinted += f =>
            {
                reticle.OnFeint(f, player);
                Log(f.Name + " feinted!", new Color(0.7f, 0.8f, 1f));
            };
            duel.DodgeStarted += OnDodgeStarted;
            duel.HitResolved += OnHitResolved;
            duel.WoundDownStarted += f => Log(f.Name + " is WOUND DOWN (out of stamina)", Color.gray);
            duel.Defeated += f => Log(f.Name + " is disabled! Resetting...", Color.red);
            duel.RoundReset += OnRoundReset;

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        void BuildArena()
        {
            Arena.ArenaBuilder.Build();

            cam = Camera.main;
            if (cam == null)
            {
                var camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }
            combatCam = cam.GetComponent<CombatCamera>();
            if (combatCam == null) combatCam = cam.gameObject.AddComponent<CombatCamera>();
            Arena.ArenaBuilder.SetupAtmosphere(cam);
        }

        /// <summary>The enemy bar floats over the head bone (rigged) or the top of the model (primitives).</summary>
        void FindEnemyHead()
        {
            var animator = dummyView.GetComponentInChildren<Animator>();
            if (animator != null && animator.isHuman) enemyHead = animator.GetBoneTransform(HumanBodyBones.Head);
            var renderers = dummyView.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                Bounds b = renderers[0].bounds;
                foreach (var r in renderers) b.Encapsulate(r.bounds);
                enemyFallbackHeight = b.max.y - dummyView.transform.position.y + 0.25f;
            }
        }

        /// <summary>World point just above the enemy's head; follows the head bone so it bobs with the animation.</summary>
        Vector3 EnemyBarAnchor()
        {
            Vector3 root = dummyView.transform.position;
            if (enemyHead != null) return new Vector3(root.x, enemyHead.position.y + EnemyBarAboveHead, root.z);
            return root + Vector3.up * enemyFallbackHeight;
        }

        // ------------------------------------------------------------------ loop

        void Update()
        {
            if (PlayerInputReader.EscapePressed()) SetPaused(!paused);
            if (paused) return;

            input.LockedOn = lockedOn;
            input.Poll(Time.deltaTime);
            HandleTrainingKeys();
            HandleLockOn();
            playerBar.Segments = enemyBar.Segments = Mathf.Max(1, HealthSegments);
            playerBar.Tick(player.Health, Config.MaxHealth, Time.deltaTime);
            enemyBar.Tick(dummy.Health, Config.MaxHealth, Time.deltaTime);

            accumulator += Mathf.Min(Time.deltaTime, 0.25f);
            while (accumulator >= Step)
            {
                accumulator -= Step;
                SimulateFrame();
            }
        }

        void SimulateFrame()
        {
            var playerInput = input.Consume();
            var dummyInput = dummyBrain.Think(dummy, player);

            duel.DistanceCm = Mathf.RoundToInt(Vector3.Distance(playerView.transform.position, dummyView.transform.position) * 100f);
            duel.Tick(playerInput, dummyInput);

            MovePlayer();
            FaceEachOther();
        }

        /// <summary>
        /// Lock-on: toggled by Tab / middle click / right stick click. Attacking or blocking while
        /// free also locks on when the enemy is in range, so a fight never starts unreadable.
        /// </summary>
        void HandleLockOn()
        {
            bool inRange = Vector3.Distance(playerView.transform.position, dummyView.transform.position) <= LockOnRange;
            bool want = lockedOn;
            if (input.LockTogglePressed) { input.LockTogglePressed = false; want = !lockedOn && inRange; }
            if (!lockedOn && inRange && (input.BlockHeld || PlayerInputReader.AnyMouseClick() && Cursor.lockState == CursorLockMode.Locked))
                want = true;
            if (!inRange) want = false;

            if (want != lockedOn)
            {
                lockedOn = want;
                input.LockedOn = lockedOn;
                Log(lockedOn ? "Locked on: " + dummy.Name : "Lock-on released", Color.white);
            }
            combatCam.LockedOn = lockedOn;
            playerView.SetOpacity(lockedOn ? LockedPlayerOpacity : 1f);
            playerView.LockedOn = lockedOn;
        }

        void MovePlayer()
        {
            var p = playerView.transform;
            Vector3 target = dummyView.transform.position;

            if (dodgeFrame >= 0)
            {
                dodgeFrame++;
                float t = Mathf.Clamp01(dodgeFrame / (float)dodgeFrames);
                t = 1f - (1f - t) * (1f - t); // ease out
                p.position = Vector3.Lerp(dodgeFrom, dodgeTo, t);
                if (dodgeFrame >= dodgeFrames) dodgeFrame = -1;
                moveVelocity = Vector3.zero;
                return;
            }

            float baseSpeed = lockedOn ? WalkSpeed : (input.SprintHeld ? SprintSpeed : RunSpeed);
            float speed;
            switch (player.State)
            {
                case FighterState.Idle: speed = player.BlockHeld ? baseSpeed * 0.6f : baseSpeed; break;
                case FighterState.Windup:
                case FighterState.Recovery: speed = baseSpeed * 0.3f; break;
                default: speed = 0f; break;
            }

            // Locked: move relative to the target. Free: relative to the camera, facing the run.
            Vector3 toTarget = target - p.position; toTarget.y = 0;
            Vector3 fwd = lockedOn ? toTarget.normalized : Quaternion.Euler(0f, combatCam.Heading, 0f) * Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 move = (right * input.Move.x + fwd * input.Move.y);
            if (move.sqrMagnitude > 1f) move.Normalize();

            // Momentum: the body takes time to get going and to stop, so movement reads as heavy.
            bool sprinting = !lockedOn && input.SprintHeld && move.sqrMagnitude > 0.01f;
            Vector3 targetVelocity = move * speed;
            float accel = targetVelocity.sqrMagnitude > moveVelocity.sqrMagnitude
                ? (sprinting ? SprintAcceleration : Acceleration)
                : Deceleration;
            moveVelocity = Vector3.MoveTowards(moveVelocity, targetVelocity, accel * Step);
            Vector3 next = p.position + moveVelocity * Step;

            // Keep a minimum gap and stay inside the arena.
            Vector3 offset = next - target; offset.y = 0;
            if (offset.magnitude < MinDistance) next = target + offset.normalized * MinDistance;
            if (next.magnitude > Arena.ArenaBuilder.PlayRadius) next = next.normalized * Arena.ArenaBuilder.PlayRadius;
            if (!lockedOn && move.sqrMagnitude > 0.01f)
                p.rotation = Quaternion.RotateTowards(p.rotation, Quaternion.LookRotation(move), (sprinting ? SprintTurnSpeed : TurnSpeed) * Step);
            p.position = next;
        }

        void StartDodgeMotion(DodgeDirection dir, int frames, bool counter)
        {
            var p = playerView.transform;
            Vector3 target = dummyView.transform.position;
            Vector3 offset = p.position - target; offset.y = 0;
            Vector3 fwd = -offset.normalized;
            dodgeFrom = p.position;

            switch (dir)
            {
                case DodgeDirection.Left:
                case DodgeDirection.Right:
                {
                    // Sidestep around the target so distance (and range) is kept.
                    float sign = dir == DodgeDirection.Left ? 1f : -1f;
                    float degrees = counter ? DodgeOrbitDegrees * 0.6f : DodgeOrbitDegrees;
                    dodgeTo = target + Quaternion.Euler(0, sign * degrees, 0) * offset;
                    break;
                }
                case DodgeDirection.Back:
                    dodgeTo = counter ? p.position : p.position - fwd * DodgeDistance;
                    break;
                default:
                {
                    float gap = Mathf.Max(MinDistance, offset.magnitude - DashDistance);
                    dodgeTo = target - fwd * gap;
                    break;
                }
            }
            dodgeFrames = frames;
            dodgeFrame = 0;
        }

        void FaceEachOther()
        {
            Vector3 a = playerView.transform.position, b = dummyView.transform.position;
            Vector3 d = b - a; d.y = 0;
            if (d.sqrMagnitude < 0.0001f) return;
            if (lockedOn) playerView.transform.rotation = Quaternion.LookRotation(d);
            dummyView.transform.rotation = Quaternion.LookRotation(-d);
        }

        void ResetFighters()
        {
            player.Reset();
            dummy.Reset();
            playerView.transform.position = new Vector3(0, 0, -StartDistance);
            moveVelocity = Vector3.zero;
            dodgeFrame = -1;
            combatCam.Snap();
        }

        void HandleTrainingKeys()
        {
            if (input.ModeKeyPressed != 0)
            {
                dummyBrain.Mode = (DummyMode)(input.ModeKeyPressed - 1);
                Log("Dummy mode: " + dummyBrain.Mode, Color.white);
                input.ModeKeyPressed = 0;
            }
            if (input.ResetPressed)
            {
                input.ResetPressed = false;
                ResetFighters();
                Log("Reset", Color.white);
            }
            if (input.HelpPressed)
            {
                input.HelpPressed = false;
                showHelp = !showHelp;
            }
            if (input.CueTogglePressed)
            {
                input.CueTogglePressed = false;
                reticle.ShowParryCue = !reticle.ShowParryCue;
                Log("Parry cue " + (reticle.ShowParryCue ? "on" : "off"), Color.white);
            }
            if (Cursor.lockState != CursorLockMode.Locked && PlayerInputReader.AnyMouseClick())
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        // ------------------------------------------------------------------ combat events

        void OnAttackStarted(Fighter f, AttackInfo a)
        {
            if (a.FinishesCombo != null && f == player)
                Log(a.FinisherBonus ? a.FinishesCombo + " finisher: +" + Config.FinisherBonusPercent + "% damage!" : a.FinishesCombo + " finisher (no bonus: an earlier hit missed)",
                    a.FinisherBonus ? new Color(1f, 0.85f, 0.2f) : new Color(0.8f, 0.7f, 0.5f));
            if (a.Kind == AttackKind.Counter) Log(f.Name + " COUNTER-ATTACK (unblockable, dodge it!)", new Color(1f, 0.5f, 0.1f));
        }

        void OnDodgeStarted(Fighter f, DodgeDirection dir, bool counter)
        {
            if (f != player) return;
            StartDodgeMotion(dir, counter ? Config.CounterWindupFrames : Config.DodgeFrames, counter);
        }

        void OnHitResolved(HitResult r)
        {
            var view = r.Defender == player ? playerView : dummyView;
            var atkView = r.Attacker == player ? playerView : dummyView;
            view.OnHitResolved(r);
            string who = r.Attacker.Name;
            string kind = r.Attack.Kind.ToString().ToLower();
            reticle.OnHit(r, player);
            CameraFeedback(r);
            switch (r.Outcome)
            {
                case HitOutcome.Hit:
                    view.Flash(Color.red);
                    Log(who + " " + kind + " " + r.Attack.Direction + " hits for " + r.DamageDealt, new Color(1f, 0.5f, 0.5f));
                    break;
                case HitOutcome.Unblockable:
                    view.Flash(new Color(1f, 0.4f, 0f));
                    Log("Counter lands for " + r.DamageDealt + "!", new Color(1f, 0.6f, 0.2f));
                    break;
                case HitOutcome.GuardBreak:
                    view.Flash(Color.magenta);
                    Log("GUARD BREAK (wound down) - " + r.DamageDealt, Color.magenta);
                    break;
                case HitOutcome.Blocked:
                    view.Flash(new Color(0.3f, 0.6f, 1f));
                    Log(r.Defender.Name + " blocked " + r.Attack.Direction + " (" + r.DamageDealt + " chip)", new Color(0.6f, 0.8f, 1f));
                    break;
                case HitOutcome.Parried:
                    view.Flash(Color.white, 0.4f);
                    atkView.Flash(Color.yellow, 0.4f);
                    Log(r.Defender.Name + " PARRIED! Dodge " + StanceUtil.CounterDodgeFor(r.Attack.Direction) + " to counter", Color.yellow);
                    break;
                case HitOutcome.Dodged:
                    Log(r.Defender.Name + " dodged", new Color(0.7f, 1f, 0.7f));
                    break;
                case HitOutcome.Miss:
                    Log(who + " missed (out of range)", Color.gray);
                    break;
            }
        }

        /// <summary>Shake and punch-in scaled to how much the exchange matters.</summary>
        void CameraFeedback(HitResult r)
        {
            bool heavy = r.Attack.Kind != AttackKind.Light;
            bool playerHurt = r.Defender == player;
            switch (r.Outcome)
            {
                case HitOutcome.Hit:
                    combatCam.AddShake(playerHurt ? (heavy ? 0.6f : 0.35f) : (heavy ? 0.35f : 0.15f));
                    if (heavy) combatCam.AddFovKick(3f);
                    break;
                case HitOutcome.GuardBreak:
                case HitOutcome.Unblockable:
                    combatCam.AddShake(0.65f);
                    combatCam.AddFovKick(5f);
                    break;
                case HitOutcome.Blocked:
                    combatCam.AddShake(heavy ? 0.25f : 0.12f);
                    break;
                case HitOutcome.Parried:
                    combatCam.AddShake(0.3f);
                    combatCam.AddFovKick(6f);
                    break;
            }
        }

        // ------------------------------------------------------------------ pause menu

        /// <summary>Esc: freezes the duel (time scale 0) and frees the mouse for the pause menu.</summary>
        void SetPaused(bool value)
        {
            paused = value;
            Time.timeScale = paused ? 0f : 1f;
            Cursor.lockState = paused ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = paused;
        }

        void OnDisable()
        {
            if (paused) Time.timeScale = 1f;
        }

        void DrawPauseMenu()
        {
            float ui = ParchmentMenu.UI;
            GUI.color = new Color(0f, 0f, 0f, 0.45f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;

            float w = 380f * ui, h = w * ParchmentHealthBar.Aspect, gap = 8f * ui;
            float x = (Screen.width - w) / 2f;
            float top = Screen.height / 2f - 180f * ui;
            ParchmentMenu.Panel(new Rect(x - 40f * ui, top, w + 80f * ui, 360f * ui), 0.6f);
            ParchmentMenu.Title(new Rect(x, top + 20f * ui, w, 60f * ui), "Paused", 48f);

            float y = top + 100f * ui;
            if (ParchmentMenu.Button(new Rect(x, y, w, h), "Resume")) SetPaused(false);
            y += h + gap;
            if (ParchmentMenu.Button(new Rect(x, y, w, h), "Restart"))
            {
                SetPaused(false);
                ResetFighters();
                Log("Restarted", Color.white);
            }
            y += h + gap;
            if (ParchmentMenu.Button(new Rect(x, y, w, h), "Main Menu")) GameFlow.ToMainMenu();
        }

        void OnRoundReset()
        {
            combatCam.Snap();
            playerView.transform.position = new Vector3(0, 0, -StartDistance);
            dodgeFrame = -1;
            Log("Fighters reset", Color.white);
        }

        void Log(string text, Color color)
        {
            log.Add(new LogLine { Text = text, Color = color, Time = Time.time });
            if (log.Count > 7) log.RemoveAt(0);
        }

        // ------------------------------------------------------------------ HUD (IMGUI placeholder)

        static Texture2D white;
        GUIStyle label, big, small, inkName, inkNumber, inkCentered;

        void OnGUI()
        {
            if (duel == null) return;
            if (white == null) { white = new Texture2D(1, 1); white.SetPixel(0, 0, Color.white); white.Apply(); }
            if (label == null)
            {
                label = new GUIStyle(GUI.skin.label) { fontSize = 16, richText = true, wordWrap = false, clipping = TextClipping.Overflow };
                big = new GUIStyle(label) { fontSize = 24, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                small = new GUIStyle(label) { fontSize = 13 };
                inkName = new GUIStyle(label) { font = ParchmentHealthBar.InkFont, fontStyle = FontStyle.Bold, richText = false, alignment = TextAnchor.LowerLeft, wordWrap = false, clipping = TextClipping.Overflow };
                inkName.normal.textColor = Color.white;
                inkNumber = new GUIStyle(inkName) { fontStyle = FontStyle.Normal, alignment = TextAnchor.LowerRight };
                inkCentered = new GUIStyle(inkName) { alignment = TextAnchor.LowerCenter };
            }

            DrawPlayerHealth();
            DrawEnemyHealth();

            // Guard reticle on the locked-on opponent: both guards and every attack in flight
            if (lockedOn)
                reticle.Draw(cam, player, dummy, dummyView.transform.position + Vector3.up * 1.35f, duel.Frame, Config, big);
            else
                LockHint(EnemyBarAnchor() + Vector3.up * 0.35f);

            // Prompts
            if (player.CounterReady(duel.Frame))
                GUI.Label(new Rect(0, Screen.height * 0.62f, Screen.width, 40), "<color=#ffcc33>DODGE " + StanceUtil.CounterDodgeFor(player.CounterDirection).ToString().ToUpper() + " TO COUNTER!</color>", big);
            if (player.ComboWindowOpen && player.ChainLength > 0)
                GUI.Label(new Rect(0, Screen.height * 0.68f, Screen.width, 30), "<color=#ffffff>chain: " + ChainText() + "</color>", big);

            // Event log
            float y = Screen.height - 110;
            for (int i = log.Count - 1; i >= 0; i--)
            {
                float age = Time.time - log[i].Time;
                if (age > 5f) continue;
                var c = log[i].Color; c.a = Mathf.Clamp01(1.5f - age / 4f);
                GUI.color = c;
                GUI.Label(new Rect(Screen.width - 520, y, 500, 24), log[i].Text, label);
                GUI.color = Color.white;
                y -= 22;
            }

            // State readout (useful while tuning)
            GUI.Label(new Rect(20, Screen.height - 200f * Screen.height / 1080f, 600, 24),
                "State " + player.State + "   stance " + player.Stance + "   guard " + player.GuardStance + (player.BlockHeld ? " (block)" : ""), small);

            if (showHelp)
            {
                GUI.color = new Color(0, 0, 0, 0.6f);
                GUI.DrawTexture(new Rect(14, 14, 450, 500), white);
                GUI.color = Color.white;
                GUI.Label(new Rect(24, 20, 440, 500),
                    "<b>Machina Renaissance - Il Leone training</b>\n" +
                    "Mouse flick / arrows: change stance (when locked on)\n" +
                    "Left click: light   Hold left click: heavy\n" +
                    "Right click (hold): block   Tap just before impact: parry\n" +
                    "Q: cancel a heavy early (feint)\n" +
                    "Space + A / D / S: dodge left / right / back\n" +
                    "W + Space: dash forward   WASD: move (locked on)\n" +
                    "After a parry, dodge toward the attack: counter\n" +
                    "Combo: Light, Light, Heavy (LLH) +50% if all land\n\n" +
                    "<b>Camera</b>  Tab / middle click: lock on or off\n" +
                    "Free: mouse looks around, WASD runs, Shift sprints. Attack or block locks on\n" +
                    "Locked: mouse sets stance, hold Alt to look around\n" +
                    "Scroll: zoom\n\n" +
                    "<b>Reading the reticle</b>\n" +
                    "White arc: your guard (blue while blocking)\n" +
                    "Red chevron closing in: incoming attack, touches on impact\n" +
                    "  hollow = can still change side, solid = locked\n" +
                    "  two chevrons = heavy, orange = unblockable (dodge)\n" +
                    "Arc glows gold: parry now (F2 toggles this cue)\n" +
                    "Red ticks inside: where the dummy is guarding\n" +
                    "Gold chevron out: your attack (blue tick = feint deadline)\n\n" +
                    "1 Passive  2 Blocker  3 Attacker   R reset\n" +
                    "F1 hide help   Esc pause", small);
            }

            if (paused) DrawPauseMenu();
        }

        /// <summary>Unlocked: a small diamond over the enemy, red while it is attacking.</summary>
        void LockHint(Vector3 world)
        {
            Vector3 sp = cam.WorldToScreenPoint(world);
            if (sp.z < 0) return;
            bool inRange = Vector3.Distance(playerView.transform.position, dummyView.transform.position) <= LockOnRange;
            Vector2 c = new Vector2(sp.x, Screen.height - sp.y);
            float s = 14f * Screen.height / 1080f;
            var m = GUI.matrix;
            GUIUtility.RotateAroundPivot(45f, c);
            GUI.color = dummy.State == FighterState.Windup ? new Color(1f, 0.2f, 0.15f, 0.95f) : new Color(1f, 1f, 1f, inRange ? 0.85f : 0.35f);
            GUI.DrawTexture(new Rect(c.x - s / 2f, c.y - s / 2f, s, s), white);
            GUI.matrix = m;
            GUI.color = Color.white;
            if (inRange) GUI.Label(new Rect(c.x - 100f, c.y - s - 24f, 200f, 22f), "<color=#ffffffcc>Tab: lock on</color>", new GUIStyle(small) { alignment = TextAnchor.MiddleCenter, wordWrap = false, clipping = TextClipping.Overflow });
        }

        string ChainText()
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < player.ChainLength; i++)
                sb.Append(player.ChainAt(i) == AttackKind.Light ? "L " : "H ");
            return sb.ToString() + (player.ChainAllLanded ? "" : "(bonus lost)");
        }

        static readonly Color Parchment = new Color(0.93f, 0.85f, 0.68f);
        static readonly Color InkBrown = new Color(0.17f, 0.09f, 0.05f, 0.95f);

        /// <summary>Bottom-left: Il Leone's scroll, name and numbers in ink, stamina as a thin brass gauge beneath.</summary>
        void DrawPlayerHealth()
        {
            float ui = Screen.height / 1080f;
            float w = PlayerBarWidth * ui, h = w * ParchmentHealthBar.Aspect;
            var r = new Rect(14f * ui, Screen.height - h - 34f * ui, w, h);
            playerBar.Draw(r, player.Health, Config.MaxHealth);

            inkName.fontSize = inkNumber.fontSize = Mathf.RoundToInt(22f * ui);
            float th = inkName.CalcSize(new GUIContent(player.Name)).y;
            var textRect = new Rect(r.x + w * 0.1f, r.y + 4f * ui - th, w * 0.8f, th);
            ParchmentHealthBar.OutlinedLabel(textRect, player.Name, inkName, Parchment, InkBrown);
            ParchmentHealthBar.OutlinedLabel(textRect, player.Health + " / " + Config.MaxHealth, inkNumber, Parchment, InkBrown);

            // Stamina: a brass rule under the scroll (grey while wound down).
            var sr = new Rect(r.x + w * 0.15f, r.yMax + 2f * ui, w * 0.7f, 9f * ui);
            Bar(sr, player.Stamina / (float)Config.MaxStamina, player.WoundDown ? Color.gray : new Color(0.85f, 0.66f, 0.25f), null);
        }

        /// <summary>
        /// The enemy's scroll floats over its head, always facing the camera, sized by distance
        /// and fading when far away or behind the camera.
        /// </summary>
        void DrawEnemyHealth()
        {
            Vector3 anchor = EnemyBarAnchor();
            Vector3 sp = cam.WorldToScreenPoint(anchor);
            if (sp.z <= 0.1f) return;
            float ui = Screen.height / 1080f;
            float dist = Vector3.Distance(cam.transform.position, anchor);
            float scale = Mathf.Clamp(EnemyBarRefDistance / dist, 0.55f, 1.25f);
            float alpha = Mathf.Clamp01((LockOnRange * 1.6f - dist) / (LockOnRange * 0.4f));
            if (alpha <= 0f) return;

            float w = EnemyBarWidth * ui * scale, h = w * ParchmentHealthBar.Aspect;
            var r = new Rect(sp.x - w / 2f, Screen.height - sp.y - h, w, h);
            enemyBar.Draw(r, dummy.Health, Config.MaxHealth, alpha);

            // Size the label from the text itself so it never wraps or gets clipped at small scales.
            inkCentered.fontSize = Mathf.Max(12, Mathf.RoundToInt(17f * ui * scale));
            string enemyLabel = dummy.Name + "  (" + dummyBrain.Mode + ")";
            Vector2 ts = inkCentered.CalcSize(new GUIContent(enemyLabel));
            float lw = ts.x + 8f;
            ParchmentHealthBar.OutlinedLabel(new Rect(sp.x - lw / 2f, r.y + 2f * scale - ts.y, lw, ts.y),
                enemyLabel, inkCentered, new Color(Parchment.r, Parchment.g, Parchment.b, alpha), new Color(InkBrown.r, InkBrown.g, InkBrown.b, InkBrown.a * alpha));
        }

        void Bar(Rect r, float fill, Color color, string text)
        {
            GUI.color = new Color(0, 0, 0, 0.6f);
            GUI.DrawTexture(r, white);
            GUI.color = color;
            GUI.DrawTexture(new Rect(r.x + 2, r.y + 2, (r.width - 4) * Mathf.Clamp01(fill), r.height - 4), white);
            GUI.color = Color.white;
            if (text != null) GUI.Label(new Rect(r.x + 6, r.y - 22, r.width, 22), text, label);
        }

    }
}
