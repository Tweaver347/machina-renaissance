using Machina.Combat;
using UnityEngine;

namespace Machina.Game
{
    /// <summary>
    /// The guard reticle drawn around the locked-on opponent: one shared read of both guards and
    /// every attack in flight. Stances are screen-relative, so Left is always drawn on the left.
    ///
    ///   Arcs (left, top, right)   your guard. Dim when unused, white where your guard is, steel blue
    ///                             while blocking, pale yellow while it is still moving to a new side.
    ///   Small inner ticks         where the opponent is guarding (read this before you attack).
    ///   Red chevron, closing in   an incoming attack. It slides from the outside toward the arc and
    ///                             touches it on impact, so its distance is the timing. Hollow means
    ///                             the direction can still change; solid means it is locked.
    ///                             Two chevrons = heavy. Orange and pulsing = unblockable: dodge.
    ///   Gate line on the path     (parry cue, F2) where the parry window opens. When the chevron
    ///                             passes it the matching arc lights gold: press block now.
    ///   Gold chevron, outward     your own attack; for a heavy, a blue tick marks the feint deadline.
    ///   Blue shards + "FEINT"     the opponent cancelled the attack.
    ///   Flashes on the arcs       blue = blocked, white-gold burst = parried, red = you were hit.
    ///
    /// IMGUI and procedural textures keep the prototype asset-free; this is the reference for a
    /// proper UI Toolkit version later.
    /// </summary>
    public sealed class GuardReticle
    {
        public bool ShowParryCue = true;

        static Texture2D arcTex, chevronTex, chevronHollowTex, glowTex, white;
        const float ArcTexMid = 112f;            // mid radius of the arc inside its texture
        const float ArcTexCenterX = 80f, ArcTexCenterY = 124f;

        // Transient effects
        float feintTime = -10f; Stance feintDir; float feintDist;
        float blockTime = -10f; Stance blockDir;
        float parryTime = -10f; Stance parryDir;
        float hurtTime = -10f; Stance hurtDir;
        Stance lastIncomingDir; float lastIncomingDist;

        // ------------------------------------------------------------------ events

        public void OnFeint(Fighter who, Fighter player)
        {
            if (who == player) return;
            feintTime = Time.time;
            feintDir = lastIncomingDir;
            feintDist = lastIncomingDist;
        }

        public void OnHit(HitResult r, Fighter player)
        {
            var dir = r.Attack.Direction;
            bool playerDefending = r.Defender == player;
            switch (r.Outcome)
            {
                case HitOutcome.Blocked:
                    if (playerDefending) { blockTime = Time.time; blockDir = dir; }
                    break;
                case HitOutcome.Parried:
                    parryTime = Time.time; parryDir = dir;
                    break;
                case HitOutcome.Hit:
                case HitOutcome.GuardBreak:
                case HitOutcome.Unblockable:
                    if (playerDefending) { hurtTime = Time.time; hurtDir = dir; }
                    break;
            }
        }

        // ------------------------------------------------------------------ drawing

        /// <summary>Call from OnGUI. <paramref name="anchor"/> is the opponent's chest in world space.</summary>
        public void Draw(Camera cam, Fighter player, Fighter opponent, Vector3 anchor, int frame, CombatConfig config, GUIStyle textStyle)
        {
            EnsureTextures();
            Vector3 sp = cam.WorldToScreenPoint(anchor);
            if (sp.z < 0f) return;
            Vector2 c = new Vector2(sp.x, Screen.height - sp.y);
            float scale = Screen.height / 1080f;
            float R = 78f * scale;                // arc radius in pixels
            float now = Time.time;

            // --- opponent's incoming attack (drawn under the arcs so the arc reads as "contact")
            bool incoming = opponent.State == FighterState.Windup;
            AttackInfo atk = opponent.CurrentAttack;
            float progress = 0f;
            if (incoming && atk.ImpactFrame > 0)
                progress = Mathf.Clamp01(1f - opponent.FramesToImpact / (float)atk.ImpactFrame);

            float farDist = R * 2.5f, nearDist = R * 1.18f;
            if (incoming)
            {
                float dist = Mathf.Lerp(farDist, nearDist, progress);
                lastIncomingDir = atk.Direction; lastIncomingDist = dist;

                // Parry gate: where the window opens on the chevron's path.
                int window = config.ParryWindowFor(atk.Kind);
                float gateProgress = Mathf.Clamp01(1f - window / (float)atk.ImpactFrame);
                float gateDist = Mathf.Lerp(farDist, nearDist, gateProgress);
                if (ShowParryCue && !atk.Unblockable)
                    DrawBar(c, Angle(atk.Direction), gateDist + 14f * scale, 34f * scale, 3f * scale, new Color(1f, 0.9f, 0.5f, 0.55f));

                Color col;
                if (atk.Unblockable)
                {
                    float pulse = 0.6f + 0.4f * Mathf.Sin(now * 30f);
                    col = new Color(1f, 0.55f, 0.05f, 1f);
                    DrawGlow(c, Angle(atk.Direction), dist, 90f * scale * pulse, new Color(1f, 0.45f, 0f, 0.7f));
                }
                else
                {
                    col = opponent.DirectionLocked ? new Color(1f, 0.12f, 0.1f, 1f) : new Color(1f, 0.35f, 0.3f, 0.95f);
                }

                var tex = opponent.DirectionLocked || atk.Unblockable ? chevronTex : chevronHollowTex;
                float size = 44f * scale;
                DrawChevron(tex, c, Angle(atk.Direction), dist, size, col, false);
                if (atk.Kind == AttackKind.Heavy)
                    DrawChevron(tex, c, Angle(atk.Direction), dist + size * 0.55f, size * 0.85f, col, false);
                if (atk.Unblockable)
                    Label(c + Offset(Angle(atk.Direction), dist + 40f * scale), "UNBLOCKABLE", new Color(1f, 0.6f, 0.1f), textStyle);
            }

            // --- feint: the chevron breaks apart outward
            float fAge = now - feintTime;
            if (fAge < 0.5f)
            {
                float t = fAge / 0.5f;
                var col = new Color(0.55f, 0.75f, 1f, 1f - t);
                float spread = 30f * scale * t;
                float a = Angle(feintDir);
                DrawChevron(chevronHollowTex, c, a - spread * 0.4f, feintDist + spread, 34f * scale, col, false);
                DrawChevron(chevronHollowTex, c, a + spread * 0.4f, feintDist + spread, 34f * scale, col, false);
                Label(c + Offset(a, feintDist + 36f * scale), "FEINT", col, textStyle);
            }

            // --- your guard arcs
            bool parryNow = incoming && !atk.Unblockable && ShowParryCue
                            && opponent.FramesToImpact <= config.ParryWindowFor(atk.Kind);
            for (int i = 0; i < 3; i++)
            {
                var s = (Stance)i;
                Color col = new Color(1f, 1f, 1f, 0.22f);
                if (player.GuardStance == s)
                    col = player.BlockHeld ? new Color(0.45f, 0.72f, 1f, 1f) : new Color(1f, 1f, 1f, 0.9f);
                else if (player.Stance == s)
                    col = new Color(1f, 0.95f, 0.55f, 0.6f);   // guard still travelling here
                if (player.WoundDown) col = Color.Lerp(col, new Color(0.5f, 0.5f, 0.5f, col.a), 0.6f);

                if (parryNow && atk.Direction == s)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(now * 40f);
                    col = Color.Lerp(col, new Color(1f, 0.85f, 0.3f, 1f), 0.6f + 0.4f * pulse);
                }
                col = Flash(col, s, blockDir, blockTime, new Color(0.4f, 0.7f, 1f), 0.3f);
                col = Flash(col, s, hurtDir, hurtTime, new Color(1f, 0.15f, 0.1f), 0.35f);
                DrawArc(c, Angle(s), R, col);
            }

            // --- parry burst
            float pAge = now - parryTime;
            if (pAge < 0.45f)
            {
                float t = pAge / 0.45f;
                DrawGlow(c, Angle(parryDir), R, (80f + 140f * t) * scale, new Color(1f, 0.92f, 0.6f, 0.9f * (1f - t)));
                DrawArc(c, Angle(parryDir), R * (1f + 0.25f * t), new Color(1f, 1f, 1f, 1f - t));
            }

            // --- opponent's guard: small ticks inside the arcs
            if (opponent.State != FighterState.Defeated)
            {
                for (int i = 0; i < 3; i++)
                {
                    var s = (Stance)i;
                    bool guarded = opponent.GuardStance == s;
                    Color col = guarded
                        ? (opponent.BlockHeld ? new Color(1f, 0.35f, 0.3f, 0.95f) : new Color(1f, 0.55f, 0.5f, 0.65f))
                        : new Color(1f, 1f, 1f, 0.08f);
                    DrawBar(c, Angle(s), R * 0.72f, (guarded ? 26f : 16f) * scale, 5f * scale, col);
                }
            }

            // --- your own attack: gold chevron pointing out, with the feint deadline for heavies
            if (player.State == FighterState.Windup)
            {
                var my = player.CurrentAttack;
                float p = my.ImpactFrame > 0 ? Mathf.Clamp01(1f - player.FramesToImpact / (float)my.ImpactFrame) : 1f;
                float d = Mathf.Lerp(R * 0.45f, R * 1.0f, p);
                var gold = player.DirectionLocked ? new Color(1f, 0.82f, 0.2f, 1f) : new Color(1f, 0.9f, 0.5f, 0.8f);
                DrawChevron(player.DirectionLocked ? chevronTex : chevronHollowTex, c, Angle(my.Direction), d, 30f * scale, gold, true);
                if (my.Kind == AttackKind.Heavy && !my.Unblockable)
                {
                    float feintP = Mathf.Clamp01(1f - config.FeintCommitFrames / (float)my.ImpactFrame);
                    var tick = p < feintP ? new Color(0.55f, 0.75f, 1f, 0.9f) : new Color(0.55f, 0.75f, 1f, 0.2f);
                    DrawBar(c, Angle(my.Direction), Mathf.Lerp(R * 0.45f, R * 1.0f, feintP), 20f * scale, 3f * scale, tick);
                }
            }

            // --- dodge-counter prompt: an arrow off the reticle in the dodge direction
            if (player.CounterReady(frame))
            {
                var dodge = StanceUtil.CounterDodgeFor(player.CounterDirection);
                float a = dodge == DodgeDirection.Left ? -90f : dodge == DodgeDirection.Right ? 90f : 180f;
                float pulse = 0.5f + 0.5f * Mathf.Sin(now * 25f);
                DrawChevron(chevronTex, c, a, R * (1.9f + 0.15f * pulse), 50f * scale, new Color(1f, 0.8f, 0.2f, 0.7f + 0.3f * pulse), true);
            }
        }

        // ------------------------------------------------------------------ helpers

        static float Angle(Stance s)
        {
            return s == Stance.Left ? -90f : s == Stance.Right ? 90f : 0f;
        }

        /// <summary>Screen offset of a point <paramref name="dist"/> pixels out at a clockwise angle from up.</summary>
        static Vector2 Offset(float angleDeg, float dist)
        {
            float r = angleDeg * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(r) * dist, -Mathf.Cos(r) * dist);
        }

        static Color Flash(Color col, Stance s, Stance flashDir, float flashTime, Color flash, float duration)
        {
            float age = Time.time - flashTime;
            if (s != flashDir || age > duration) return col;
            return Color.Lerp(col, flash, 1f - age / duration);
        }

        static void DrawRotated(Texture tex, Rect rect, float angle, Vector2 pivot, Color col)
        {
            var m = GUI.matrix;
            GUIUtility.RotateAroundPivot(angle, pivot);
            GUI.color = col;
            GUI.DrawTexture(rect, tex);
            GUI.matrix = m;
            GUI.color = Color.white;
        }

        static void DrawArc(Vector2 c, float angle, float radius, Color col)
        {
            float s = radius / ArcTexMid;
            var rect = new Rect(c.x - ArcTexCenterX * s, c.y - ArcTexCenterY * s, arcTex.width * s, arcTex.height * s);
            DrawRotated(arcTex, rect, angle, c, col);
        }

        /// <summary>A chevron at <paramref name="dist"/> from the centre, pointing in, or out when <paramref name="outward"/>.</summary>
        static void DrawChevron(Texture tex, Vector2 c, float angle, float dist, float size, Color col, bool outward)
        {
            Vector2 p = c + Offset(angle, dist);
            var rect = new Rect(p.x - size / 2f, p.y - size / 2f, size, size);
            DrawRotated(tex, rect, angle + (outward ? 180f : 0f), p, col);
        }

        /// <summary>A short bar across the spoke at <paramref name="dist"/>.</summary>
        static void DrawBar(Vector2 c, float angle, float dist, float length, float thickness, Color col)
        {
            Vector2 p = c + Offset(angle, dist);
            var rect = new Rect(p.x - length / 2f, p.y - thickness / 2f, length, thickness);
            DrawRotated(white, rect, angle, p, col);
        }

        static void DrawGlow(Vector2 c, float angle, float dist, float size, Color col)
        {
            Vector2 p = c + Offset(angle, dist);
            GUI.color = col;
            GUI.DrawTexture(new Rect(p.x - size / 2f, p.y - size / 2f, size, size), glowTex);
            GUI.color = Color.white;
        }

        static void Label(Vector2 p, string text, Color col, GUIStyle style)
        {
            var old = style.alignment;
            style.alignment = TextAnchor.MiddleCenter;
            GUI.color = col;
            GUI.Label(new Rect(p.x - 100f, p.y - 14f, 200f, 28f), text, style);
            GUI.color = Color.white;
            style.alignment = old;
        }

        // ------------------------------------------------------------------ procedural textures

        static void EnsureTextures()
        {
            if (arcTex != null) return;
            white = Texture2D.whiteTexture;

            // Arc: a ring segment (radii 102..122, +/-40 degrees) whose circle centre sits below the texture.
            arcTex = Make(160, 56, (x, y) =>
            {
                float dx = x - ArcTexCenterX, dy = ArcTexCenterY - y;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Abs(Mathf.Atan2(dx, dy) * Mathf.Rad2Deg);
                float radial = Mathf.Min(Edge(r - 102f), Edge(122f - r));
                float angular = Edge((40f - ang) * 2f);
                // A notch every 10 degrees gives it a geared, clockwork look.
                float notch = (ang % 10f) < 1.2f && r > 116f ? 0.35f : 1f;
                return Mathf.Min(radial, angular) * notch;
            });

            // Chevron pointing down (toward the reticle centre when drawn above it).
            chevronTex = Make(64, 64, (x, y) => Chevron(x, y, false));
            chevronHollowTex = Make(64, 64, (x, y) => Chevron(x, y, true));

            glowTex = Make(64, 64, (x, y) =>
            {
                float dx = (x - 31.5f) / 32f, dy = (y - 31.5f) / 32f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                return Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d);
            });
        }

        static float Edge(float v) { return Mathf.Clamp01(v * 0.5f + 0.5f); }

        static float Chevron(int x, int y, bool hollow)
        {
            // Outer triangle: top edge y=10 from x=4..60, tip at (32,56). Inner cut lifted 16 px.
            float outer = InTriangle(x, y, 0f);
            float cut = InTriangle(x, y + 18, 6f);
            float a = Mathf.Min(outer, 1f - cut);
            if (!hollow) return a;
            float inner = Mathf.Min(InTriangle(x, y, 7f), 1f - InTriangle(x, y + 18, -1f));
            return Mathf.Min(a, 1f - inner);
        }

        /// <summary>Soft inside test for the downward triangle, shrunk by <paramref name="inset"/> px.</summary>
        static float InTriangle(float x, float y, float inset)
        {
            // Edges: top (y >= 10), left and right slanted sides meeting at (32,56).
            float top = y - 10f - inset;
            float slope = 46f / 28f;
            float leftDist = (slope * (x - 4f) - (y - 10f)) / Mathf.Sqrt(1f + slope * slope) - inset;
            float rightDist = (slope * (60f - x) - (y - 10f)) / Mathf.Sqrt(1f + slope * slope) - inset;
            return Mathf.Min(Edge(top), Mathf.Min(Edge(leftDist), Edge(rightDist)));
        }

        delegate float Shape(int x, int y);

        static Texture2D Make(int w, int h, Shape shape)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    // Texture rows run bottom-up; shapes are written top-down like the screen.
                    byte a = (byte)(Mathf.Clamp01(shape(x, y)) * 255f);
                    px[(h - 1 - y) * w + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }
    }
}
