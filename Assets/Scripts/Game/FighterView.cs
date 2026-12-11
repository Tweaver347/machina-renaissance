using Machina.Combat;
using UnityEngine;

namespace Machina.Game
{
    /// <summary>
    /// Placeholder look for one Automaton, built from Unity primitives: a body, a head and a
    /// blade whose pose shows the stance, the windup and the swing. Purely visual: it reads the
    /// <see cref="Fighter"/> and never changes it.
    /// </summary>
    public sealed class FighterView : MonoBehaviour
    {
        public Fighter Fighter;
        public Color BaseColor = new Color(0.55f, 0.38f, 0.22f);  // wood
        /// <summary>Stances are screen-relative; a fighter facing the camera swings mirrored.</summary>
        public bool MirrorSides;

        Transform body;
        Transform bladePivot;
        Renderer[] bodyRenderers;
        Color flashColor;
        float flashTime;
        Quaternion bladeTarget = Quaternion.identity;
        float collapse;

        public static FighterView Build(string name, Fighter fighter, Color baseColor, Color accent, bool isLeone)
        {
            var root = new GameObject(name);
            var view = root.AddComponent<FighterView>();
            view.Fighter = fighter;
            view.BaseColor = baseColor;

            view.body = new GameObject("Body").transform;
            view.body.SetParent(root.transform, false);

            var torso = Part(PrimitiveType.Capsule, view.body, new Vector3(0, 1f, 0), new Vector3(0.8f, 1f, 0.6f), baseColor);
            var head = Part(PrimitiveType.Sphere, view.body, new Vector3(0, 2.15f, 0), Vector3.one * 0.5f, baseColor);
            var eye = Part(PrimitiveType.Cube, view.body, new Vector3(0, 2.2f, 0.22f), new Vector3(0.3f, 0.06f, 0.06f), accent);

            if (isLeone)
            {
                // A gear-like brass mane: Il Leone, the lion of da Vinci's workshop.
                var mane = Part(PrimitiveType.Cylinder, view.body, new Vector3(0, 2.15f, -0.12f), new Vector3(0.9f, 0.05f, 0.9f), accent);
                mane.localRotation = Quaternion.Euler(90, 0, 0);
            }
            else
            {
                // Training dummy: a post through a straw body.
                Part(PrimitiveType.Cylinder, view.body, new Vector3(0, 0.5f, 0), new Vector3(0.15f, 0.5f, 0.15f), new Color(0.3f, 0.2f, 0.1f));
            }

            view.bladePivot = new GameObject("BladePivot").transform;
            view.bladePivot.SetParent(view.body, false);
            view.bladePivot.localPosition = new Vector3(0.35f, 1.45f, 0.25f);
            Part(PrimitiveType.Cube, view.bladePivot, new Vector3(0, 0, 0.75f), new Vector3(0.07f, 0.14f, 1.4f), new Color(0.8f, 0.8f, 0.85f));
            Part(PrimitiveType.Cube, view.bladePivot, new Vector3(0, 0, 0.02f), new Vector3(0.3f, 0.06f, 0.06f), accent);

            view.bodyRenderers = new[] { torso.GetComponent<Renderer>(), head.GetComponent<Renderer>() };
            view.allRenderers = root.GetComponentsInChildren<Renderer>();
            view.baseColors = new Color[view.allRenderers.Length];
            for (int i = 0; i < view.allRenderers.Length; i++) view.baseColors[i] = view.allRenderers[i].material.color;
            return view;
        }

        Renderer[] allRenderers;
        Color[] baseColors;
        float opacity = 1f, targetOpacity = 1f;
        bool fadeMode;

        /// <summary>Fade the whole fighter, e.g. so the locked-on player never hides an attack.</summary>
        public void SetOpacity(float value)
        {
            targetOpacity = Mathf.Clamp01(value);
        }

        /// <summary>Switch the Built-in Standard material between opaque and fade rendering.</summary>
        static void SetFade(Material m, bool fade)
        {
            m.SetFloat("_Mode", fade ? 2f : 0f);
            m.SetInt("_SrcBlend", (int)(fade ? UnityEngine.Rendering.BlendMode.SrcAlpha : UnityEngine.Rendering.BlendMode.One));
            m.SetInt("_DstBlend", (int)(fade ? UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha : UnityEngine.Rendering.BlendMode.Zero));
            m.SetInt("_ZWrite", fade ? 0 : 1);
            if (fade) m.EnableKeyword("_ALPHABLEND_ON"); else m.DisableKeyword("_ALPHABLEND_ON");
            m.renderQueue = fade ? (int)UnityEngine.Rendering.RenderQueue.Transparent : -1;
        }

        void ApplyOpacity()
        {
            opacity = Mathf.MoveTowards(opacity, targetOpacity, Time.deltaTime * 4f);
            bool wantFade = opacity < 0.995f;
            if (wantFade != fadeMode)
            {
                fadeMode = wantFade;
                foreach (var r in allRenderers) SetFade(r.material, fadeMode);
            }
            for (int i = 0; i < allRenderers.Length; i++)
            {
                var r = allRenderers[i];
                bool isBody = System.Array.IndexOf(bodyRenderers, r) >= 0;
                Color c = isBody ? r.material.color : baseColors[i];
                c.a = opacity;
                r.material.color = c;
            }
        }

        static Transform Part(PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Color color)
        {
            var go = GameObject.CreatePrimitive(type);
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().material.color = color;
            return go.transform;
        }

        public void Flash(Color color, float seconds = 0.25f)
        {
            flashColor = color;
            flashTime = seconds;
        }

        void Update()
        {
            if (Fighter == null) return;

            // Body colour: flash > counter glow > wound down > base
            Color c = BaseColor;
            if (Fighter.WoundDown) c = Color.Lerp(BaseColor, Color.gray, 0.6f);
            if (Fighter.State == FighterState.Windup && Fighter.CurrentAttack.Unblockable) c = new Color(1f, 0.5f, 0.1f);
            if (Fighter.State == FighterState.Staggered) c = Color.Lerp(BaseColor, Color.yellow, 0.5f);
            if (flashTime > 0f)
            {
                flashTime -= Time.deltaTime;
                c = Color.Lerp(c, flashColor, Mathf.Clamp01(flashTime / 0.25f));
            }
            foreach (var r in bodyRenderers) r.material.color = c;
            ApplyOpacity();

            // Collapse when defeated
            collapse = Mathf.MoveTowards(collapse, Fighter.State == FighterState.Defeated ? 1f : 0f, Time.deltaTime * 3f);
            body.localRotation = Quaternion.Euler(-80f * collapse, 0, 0);

            // Blade pose
            bladeTarget = PoseFor(Fighter, MirrorSides ? -1f : 1f);
            float speed = Fighter.State == FighterState.Recovery ? 30f : 14f;
            bladePivot.localRotation = Quaternion.Slerp(bladePivot.localRotation, bladeTarget, 1f - Mathf.Exp(-speed * Time.deltaTime));
        }

        static float Side(Stance s)
        {
            return s == Stance.Left ? -1f : s == Stance.Right ? 1f : 0f;
        }

        static Quaternion PoseFor(Fighter f, float mirror)
        {
            switch (f.State)
            {
                case FighterState.Windup:
                {
                    float side = Side(f.CurrentAttack.Direction) * mirror;
                    float t = f.CurrentAttack.ImpactFrame > 0 ? f.StateFrame / (float)f.CurrentAttack.ImpactFrame : 1f;
                    // Pull back toward the attack side, more the closer to impact.
                    float pitch = side == 0f ? Mathf.Lerp(-60f, -150f, t) : -45f;
                    float yaw = side * Mathf.Lerp(40f, 100f, t);
                    float roll = side * -60f;
                    return Quaternion.Euler(pitch, yaw, roll);
                }
                case FighterState.Recovery:
                {
                    float side = Side(f.CurrentAttack.Direction) * mirror;
                    // Swung through to the opposite side.
                    return Quaternion.Euler(side == 0f ? 50f : 10f, -side * 70f, side * 30f);
                }
                case FighterState.Staggered:
                case FighterState.HitStun:
                    return Quaternion.Euler(30f, 60f, 0f);
                default:
                {
                    // Guard: blade held across the body on the guarded side.
                    float side = Side(f.GuardStance) * mirror;
                    float pitch = side == 0f ? -75f : -30f;
                    return Quaternion.Euler(pitch, side * 35f, -side * 70f + (side == 0f ? 90f : 0f));
                }
            }
        }
    }
}
