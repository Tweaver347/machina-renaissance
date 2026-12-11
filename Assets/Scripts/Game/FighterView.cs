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
        /// <summary>Locked on: guarded stance and strafing. Not locked: relaxed walk, run and sprint.</summary>
        public bool LockedOn = true;

        Transform body;
        Transform bladePivot;
        Renderer[] bodyRenderers;
        Color flashColor;
        float flashTime;
        Quaternion bladeTarget = Quaternion.identity;
        float collapse;

        // Rigged-model mode (when a FighterMoveset exists in Resources/Fighters)
        FighterAnimator rigAnimator;
        Renderer[] modelRenderers;
        MaterialPropertyBlock tintBlock;

        public static FighterView Build(string name, Fighter fighter, Color baseColor, Color accent, bool isLeone)
        {
            var root = new GameObject(name);
            var view = root.AddComponent<FighterView>();
            view.Fighter = fighter;
            view.BaseColor = baseColor;

            view.body = new GameObject("Body").transform;
            view.body.SetParent(root.transform, false);

            var moveset = Resources.Load<FighterMoveset>(isLeone ? "Fighters/IlLeone" : "Fighters/TrainingAutomaton");
            if (moveset != null && moveset.ModelPrefab != null)
            {
                view.BuildRigged(moveset);
                return view;
            }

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

        void BuildRigged(FighterMoveset set)
        {
            var model = Instantiate(set.ModelPrefab, body, false);
            model.name = set.ModelPrefab.name;
            var animator = model.GetComponentInChildren<Animator>();
            if (animator == null) animator = model.AddComponent<Animator>();

            FitModel(model.transform, animator, set);
            AttachWeapon(animator, set);

            modelRenderers = body.GetComponentsInChildren<Renderer>(); // model and weapon
            allRenderers = modelRenderers;
            bodyRenderers = new Renderer[0];
            baseColors = new Color[0];
            tintBlock = new MaterialPropertyBlock();
            rigAnimator = animator.gameObject.AddComponent<FighterAnimator>();
            rigAnimator.Init(Fighter, set, this);
        }

        /// <summary>Scales the model to the target height and turns it to face +Z, measured in its bind pose.</summary>
        static void FitModel(Transform model, Animator animator, FighterMoveset set)
        {
            var renderers = model.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0 && set.TargetHeight > 0f)
            {
                Bounds b = renderers[0].bounds;
                foreach (var r in renderers) b.Encapsulate(r.bounds);
                if (b.size.y > 0.01f) model.localScale *= set.TargetHeight / b.size.y;
            }

            float yaw = set.ModelYaw;
            Transform foot = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.LeftFoot) : null;
            Transform toes = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.LeftToes) : null;
            if (foot != null && toes != null)
            {
                Vector3 fwd = toes.position - foot.position;
                fwd.y = 0f;
                if (fwd.sqrMagnitude > 1e-6f)
                    yaw += -Vector3.SignedAngle(model.parent.forward, fwd, Vector3.up);
            }
            model.localRotation = Quaternion.Euler(0f, yaw, 0f) * model.localRotation;
        }

        /// <summary>
        /// Puts the weapon in the right hand while the model is still in its bind pose: grip at the
        /// palm, blade pointing forward. WeaponOffset/WeaponEuler in the moveset fine-tune it.
        /// </summary>
        static void AttachWeapon(Animator animator, FighterMoveset set)
        {
            if (set.WeaponPrefab == null) return;
            Transform hand = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.RightHand) : FindDeep(animator.transform, "RightHand");
            Transform forearm = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.RightLowerArm) : FindDeep(animator.transform, "RightForeArm");
            if (hand == null)
            {
                Debug.LogWarning("No right hand bone found on " + animator.name + "; weapon not attached.");
                return;
            }
            Vector3 armDir = forearm != null ? (hand.position - forearm.position).normalized : Vector3.down;
            Vector3 forward = animator.transform.root.forward;
            var weapon = Instantiate(set.WeaponPrefab);
            weapon.name = set.WeaponPrefab.name;
            weapon.transform.localScale = Vector3.one * set.WeaponScale;
            // Weapon space: grip at the origin, blade along +Y.
            weapon.transform.rotation = Quaternion.LookRotation(armDir, forward);
            weapon.transform.position = hand.position + armDir * 0.07f;
            weapon.transform.SetParent(hand, true);
            weapon.transform.localPosition += set.WeaponOffset;
            weapon.transform.localRotation *= Quaternion.Euler(set.WeaponEuler);
        }

        static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t)
            {
                var r = FindDeep(c, name);
                if (r != null) return r;
            }
            return null;
        }

        /// <summary>Forwarded from the director so the rig can play block and parry reactions.</summary>
        public void OnHitResolved(HitResult r)
        {
            if (rigAnimator != null) rigAnimator.OnHitResolved(r);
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
            if (rigAnimator != null)
            {
                UpdateRigTint();
                return;
            }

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

        /// <summary>Textured models keep their colours; states and hits show as a tint over them.</summary>
        void UpdateRigTint()
        {
            opacity = Mathf.MoveTowards(opacity, targetOpacity, Time.deltaTime * 4f);
            bool wantFade = opacity < 0.995f;
            if (wantFade != fadeMode)
            {
                fadeMode = wantFade;
                foreach (var r in modelRenderers)
                    if (r != null) foreach (var m in r.materials) SetFade(m, fadeMode);
            }

            Color c = Color.white;
            if (Fighter.WoundDown) c = new Color(0.6f, 0.6f, 0.6f);
            if (Fighter.State == FighterState.Windup && Fighter.CurrentAttack.Unblockable) c = new Color(1f, 0.6f, 0.3f);
            if (Fighter.State == FighterState.Staggered) c = new Color(1f, 1f, 0.5f);
            if (flashTime > 0f)
            {
                flashTime -= Time.deltaTime;
                c = Color.Lerp(c, flashColor, Mathf.Clamp01(flashTime / 0.25f));
            }
            c.a = opacity;
            foreach (var r in modelRenderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(tintBlock);
                tintBlock.SetColor("_Color", c);
                tintBlock.SetColor("_BaseColor", c);
                r.SetPropertyBlock(tintBlock);
            }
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
