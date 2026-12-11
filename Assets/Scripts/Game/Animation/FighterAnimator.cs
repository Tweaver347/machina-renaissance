using Machina.Combat;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Machina.Game
{
    /// <summary>
    /// Poses a rigged fighter from the combat state, frame by frame. There is no Animator
    /// Controller: every frame we pick a clip and a time in it straight from the Fighter
    /// (state, frame in state, attack, stance), so attacks always connect on the combat core's
    /// impact frame and a rollback re-sim lands on exactly the same pose. Purely visual.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public sealed class FighterAnimator : MonoBehaviour
    {
        const float SimFps = CombatConfig.FramesPerSecond;

        Fighter fighter;
        FighterMoveset set;
        FighterView view;
        Animator animator;

        PlayableGraph graph;
        AnimationMixerPlayable body;   // input 0 = current move, input 1 = the move we fade from
        AnimationMixerPlayable legs;   // walk forward, back, left, right
        AnimationMixerPlayable free;   // not locked on: idle, walk, run, sprint (full body)
        AnimationLayerMixerPlayable layers;
        AnimationClipPlayable current, previous;
        readonly AnimationClipPlayable[] walk = new AnimationClipPlayable[4];
        readonly Move[] walkMoves = new Move[4];
        readonly AnimationClipPlayable[] freeClips = new AnimationClipPlayable[4];
        readonly Move[] freeMoves = new Move[4];
        float freePhase, freeWeight;

        Move currentMove;
        float currentTime;      // normalized
        float fade = 1f, fadeDuration = 0.08f;

        // Visual-only reactions that happen while the fighter stays Idle (block, parry).
        Move reaction;
        float reactionClock = -1f;
        HitOutcome lastOutcomeAgainst = HitOutcome.Hit;

        Vector3 lastPosition;
        float walkPhase, walkWeight;

        public void Init(Fighter fighter, FighterMoveset set, FighterView view)
        {
            this.fighter = fighter;
            this.set = set;
            this.view = view;
            animator = GetComponent<Animator>();
            animator.applyRootMotion = false;
            animator.runtimeAnimatorController = null;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            graph = PlayableGraph.Create(name + " Animation");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var output = AnimationPlayableOutput.Create(graph, "Fighter", animator);

            layers = AnimationLayerMixerPlayable.Create(graph, 3);
            output.SetSourcePlayable(layers);

            body = AnimationMixerPlayable.Create(graph, 2);
            graph.Connect(body, 0, layers, 0);
            layers.SetInputWeight(0, 1f);

            legs = AnimationMixerPlayable.Create(graph, 4);
            graph.Connect(legs, 0, layers, 1);
            layers.SetLayerMaskFromAvatarMask(1, LegsMask());
            layers.SetInputWeight(1, 0f);
            walkMoves[0] = set.WalkForward; walkMoves[1] = set.WalkBack;
            walkMoves[2] = set.WalkLeft; walkMoves[3] = set.WalkRight;
            for (int i = 0; i < 4; i++)
            {
                if (!walkMoves[i].IsSet) continue;
                walk[i] = AnimationClipPlayable.Create(graph, walkMoves[i].Clip);
                walk[i].SetApplyFootIK(true);
                walk[i].SetSpeed(0);
                graph.Connect(walk[i], 0, legs, i);
            }

            free = AnimationMixerPlayable.Create(graph, 4);
            graph.Connect(free, 0, layers, 2);
            layers.SetInputWeight(2, 0f);
            freeMoves[0] = set.FreeIdle; freeMoves[1] = set.FreeWalk;
            freeMoves[2] = set.FreeRun; freeMoves[3] = set.FreeSprint;
            for (int i = 0; i < 4; i++)
            {
                if (!freeMoves[i].IsSet) continue;
                freeClips[i] = AnimationClipPlayable.Create(graph, freeMoves[i].Clip);
                freeClips[i].SetApplyFootIK(true);
                freeClips[i].SetSpeed(0);
                graph.Connect(freeClips[i], 0, free, i);
            }

            graph.Play();
            lastPosition = transform.position;
        }

        static AvatarMask LegsMask()
        {
            var mask = new AvatarMask();
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
                mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Root, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftLeg, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightLeg, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFootIK, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFootIK, true);
            return mask;
        }

        void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
        }

        /// <summary>Called by the view when a hit resolves, for reactions that don't change state.</summary>
        public void OnHitResolved(HitResult r)
        {
            if (r.Defender != fighter) return;
            lastOutcomeAgainst = r.Outcome;
            if (r.Outcome == HitOutcome.Blocked) StartReaction(set.Block);
            else if (r.Outcome == HitOutcome.Parried) StartReaction(set.Parry);
        }

        void StartReaction(Move m)
        {
            if (!m.IsSet) return;
            reaction = m;
            reactionClock = 0f;
        }

        void LateUpdate()
        {
            if (fighter == null || !graph.IsValid()) return;
            float dt = Time.deltaTime;

            Move move;
            float t;
            bool allowLegs;
            Choose(dt, out move, out t, out allowLegs);
            // Not locked on and free to move: relaxed full-body locomotion instead of the guard.
            bool freeMode = allowLegs && view != null && !view.LockedOn && set.FreeIdle.IsSet;
            if (freeMode) allowLegs = false;

            if (move != null && move.IsSet)
            {
                // A new move, or the same move started again (a chained attack in the same direction).
                if (move != currentMove || t < currentTime - 0.05f)
                    Switch(move);
                currentTime = t;
                current.SetTime(t * move.Length);
            }

            fade = fadeDuration <= 0f ? 1f : Mathf.Min(1f, fade + dt / fadeDuration);
            body.SetInputWeight(0, fade);
            body.SetInputWeight(1, previous.IsValid() ? 1f - fade : 0f);

            float speed = MeasureSpeed(dt);
            UpdateLegs(dt, allowLegs, speed);
            UpdateFree(dt, freeMode, speed);
            graph.Evaluate(0f);
        }

        void Switch(Move move)
        {
            if (previous.IsValid())
            {
                graph.Disconnect(body, 1);
                previous.Destroy();
            }
            if (current.IsValid())
            {
                graph.Disconnect(body, 0);
                previous = current;
                graph.Connect(previous, 0, body, 1);
            }
            current = AnimationClipPlayable.Create(graph, move.Clip);
            current.SetApplyFootIK(true);
            current.SetSpeed(0);
            graph.Connect(current, 0, body, 0);
            currentMove = move;
            currentTime = 0f;
            fade = 0f;
        }

        void Choose(float dt, out Move move, out float t, out bool allowLegs)
        {
            var cfg = fighter.Config;
            allowLegs = false;
            fadeDuration = 0.08f;
            if (fighter.State != FighterState.Idle) reactionClock = -1f;

            switch (fighter.State)
            {
                case FighterState.Windup:
                {
                    var atk = fighter.CurrentAttack;
                    move = AttackMove(atk);
                    float k = atk.ImpactFrame > 0 ? Mathf.Clamp01(fighter.StateFrame / (float)atk.ImpactFrame) : 1f;
                    t = Mathf.Lerp(move.Start, move.Impact, k);
                    fadeDuration = 0.06f;
                    return;
                }
                case FighterState.Recovery:
                {
                    var atk = fighter.CurrentAttack;
                    move = AttackMove(atk);
                    int frames = Mathf.Max(1, cfg.RecoveryFor(atk.Kind, true));
                    t = Mathf.Lerp(move.Impact, move.End, Mathf.Clamp01(fighter.StateFrame / (float)frames));
                    return;
                }
                case FighterState.Dodging:
                {
                    move = DodgeMove(fighter.LastDodge);
                    float k = Mathf.Clamp01(fighter.StateFrame / (float)Mathf.Max(1, cfg.DodgeFrames));
                    t = Mathf.Lerp(move.Start, move.End, k);
                    fadeDuration = 0.05f;
                    return;
                }
                case FighterState.Staggered:
                    move = lastOutcomeAgainst == HitOutcome.GuardBreak && set.GuardBreak.IsSet ? set.GuardBreak : set.ParriedStagger;
                    t = RealTime(move, fighter.StateFrame / SimFps);
                    return;
                case FighterState.HitStun:
                    move = set.HitReact;
                    t = RealTime(move, fighter.StateFrame / SimFps);
                    fadeDuration = 0.05f;
                    return;
                case FighterState.Defeated:
                    move = set.Knockdown;
                    t = RealTime(move, fighter.StateFrame / SimFps);
                    return;
                case FighterState.FeintRecovery:
                    move = GuardMove(fighter.GuardStance);
                    t = move.HoldPose >= 0f ? move.HoldPose : 0f;
                    fadeDuration = 0.12f; // the feinted swing visibly pulls back into guard
                    return;
                default:
                {
                    if (reactionClock >= 0f && reaction != null)
                    {
                        reactionClock += dt;
                        float rt = RealTime(reaction, reactionClock);
                        if (rt < reaction.End)
                        {
                            move = reaction;
                            t = rt;
                            fadeDuration = 0.04f;
                            return;
                        }
                        reactionClock = -1f;
                    }
                    move = GuardMove(fighter.GuardStance);
                    if (!move.IsSet) move = set.Idle;
                    t = move.HoldPose >= 0f ? move.HoldPose : Mathf.Repeat(Time.time * move.Speed / Mathf.Max(0.01f, move.Length), 1f);
                    // Guard changes take StanceSwitchFrames in the core; match the blend to it.
                    fadeDuration = cfg.StanceSwitchFrames / SimFps;
                    allowLegs = true;
                    return;
                }
            }
        }

        static float RealTime(Move m, float seconds)
        {
            float len = Mathf.Max(0.01f, m.Length);
            return Mathf.Min(m.End, m.Start + seconds * m.Speed / len);
        }

        /// <summary>Stances are screen-relative; a fighter facing the camera swaps left and right.</summary>
        Stance Screen(Stance s)
        {
            if (view == null || !view.MirrorSides || s == Stance.Top) return s;
            return s == Stance.Left ? Stance.Right : Stance.Left;
        }

        Move GuardMove(Stance s)
        {
            switch (Screen(s))
            {
                case Stance.Left: return set.GuardLeft;
                case Stance.Right: return set.GuardRight;
                default: return set.GuardTop;
            }
        }

        Move AttackMove(AttackInfo atk)
        {
            if (atk.Kind == AttackKind.Counter && set.Counter.IsSet) return set.Counter;
            bool heavy = atk.Kind != AttackKind.Light;
            switch (Screen(atk.Direction))
            {
                case Stance.Left: return heavy ? set.HeavyLeft : set.LightLeft;
                case Stance.Right: return heavy ? set.HeavyRight : set.LightRight;
                default: return heavy ? set.HeavyTop : set.LightTop;
            }
        }

        Move DodgeMove(DodgeDirection d)
        {
            bool mirror = view != null && view.MirrorSides;
            switch (d)
            {
                case DodgeDirection.Left: return mirror ? set.DodgeRight : set.DodgeLeft;
                case DodgeDirection.Right: return mirror ? set.DodgeLeft : set.DodgeRight;
                case DodgeDirection.Forward: return set.DodgeForward;
                default: return set.DodgeBack;
            }
        }

        Vector3 localVelocity;

        float MeasureSpeed(float dt)
        {
            Vector3 pos = transform.position;
            Vector3 velocity = dt > 0f ? (pos - lastPosition) / dt : Vector3.zero;
            lastPosition = pos;
            // Measure in the fighter's own frame (the root), not the model's: the model carries
            // an import yaw correction that would leak forward motion into strafes.
            Transform frame = view != null ? view.transform : transform;
            Vector3 local = frame.InverseTransformDirection(velocity);
            local.y = 0f;
            // Smooth: positions step at the 60 Hz sim rate while frames don't, which made the
            // blend flicker at a steady run.
            localVelocity = Vector3.Lerp(localVelocity, local, 1f - Mathf.Exp(-6f * dt));
            return localVelocity.magnitude;
        }

        /// <summary>Idle → walk → run → sprint by ground speed, all clips sharing one phase so feet stay in step.</summary>
        void UpdateFree(float dt, bool freeMode, float speed)
        {
            freeWeight = Mathf.MoveTowards(freeWeight, freeMode ? 1f : 0f, dt * 8f);
            layers.SetInputWeight(2, freeWeight);
            if (freeWeight <= 0f) return;

            float[] speeds = { 0f, set.FreeWalkSpeed, set.FreeRunSpeed, set.FreeSprintSpeed };
            float[] w = new float[4];
            int lo = 0;
            while (lo < 3 && speed > speeds[lo + 1]) lo++;
            if (lo == 3) w[3] = 1f;
            else
            {
                float k = Mathf.InverseLerp(speeds[lo], speeds[lo + 1], speed);
                w[lo] = 1f - k;
                w[lo + 1] = k;
            }

            // Phase rate: the moving clips' cycles, scaled so stride matches ground speed.
            float rate = 0f, total = 0f;
            for (int i = 1; i < 4; i++)
            {
                if (w[i] <= 0f || !freeMoves[i].IsSet) continue;
                // Each clip keeps its own step cadence (Move.Speed); ground speed only picks the blend.
                rate += w[i] * freeMoves[i].Speed / Mathf.Max(0.2f, freeMoves[i].Length);
                total += w[i];
            }
            if (total > 0f) freePhase = Mathf.Repeat(freePhase + dt * set.StrideRate * rate / total, 1f);

            for (int i = 0; i < 4; i++)
            {
                if (!freeClips[i].IsValid()) continue;
                free.SetInputWeight(i, w[i]);
                float phase = i == 0 ? Mathf.Repeat(Time.time * freeMoves[0].Speed / Mathf.Max(0.2f, freeMoves[0].Length), 1f) : freePhase;
                freeClips[i].SetTime(phase * freeMoves[i].Length);
            }
        }

        void UpdateLegs(float dt, bool allowLegs, float speed)
        {
            Vector3 local = localVelocity;

            float target = allowLegs ? Mathf.Clamp01(speed / 0.4f) : 0f;
            walkWeight = Mathf.MoveTowards(walkWeight, target, dt * 6f);
            layers.SetInputWeight(1, walkWeight);
            if (walkWeight <= 0f) return;

            float[] w = { Mathf.Max(0f, local.z), Mathf.Max(0f, -local.z), Mathf.Max(0f, -local.x), Mathf.Max(0f, local.x) };
            float sum = w[0] + w[1] + w[2] + w[3];
            int dominant = 0;
            for (int i = 0; i < 4; i++)
            {
                w[i] = sum > 0.0001f ? w[i] / sum : (i == 0 ? 1f : 0f);
                if (w[i] > w[dominant]) dominant = i;
            }
            float cycle = walkMoves[dominant].IsSet ? Mathf.Max(0.2f, walkMoves[dominant].Length) : 1f;
            walkPhase = Mathf.Repeat(walkPhase + dt * set.StrideRate * (speed / Mathf.Max(0.1f, set.WalkSpeed)) / cycle, 1f);

            for (int i = 0; i < 4; i++)
            {
                legs.SetInputWeight(i, walk[i].IsValid() ? w[i] : 0f);
                if (walk[i].IsValid()) walk[i].SetTime(walkPhase * walkMoves[i].Length);
            }
        }
    }
}
