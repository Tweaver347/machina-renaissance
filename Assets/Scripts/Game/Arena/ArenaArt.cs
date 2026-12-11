using System.Collections.Generic;
using UnityEngine;

namespace Machina.Game.Arena
{
    /// <summary>
    /// Loads the free arena art (Poly Haven, CC0; see Assets/Resources/Arena/CREDITS.md) from
    /// Resources and builds Built-in Standard materials for it at runtime.
    ///
    /// Texture naming, per texture set S: S_diff (albedo), S_normal (normal map), S_ms (metallic in
    /// RGB, smoothness in A) and S_ao (occlusion). Every file is optional; anything missing falls
    /// back to a plain colour or is skipped, so the arena still builds from a bare checkout.
    /// </summary>
    public static class ArenaArt
    {
        const string Root = "Arena/";
        static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();
        static Shader standard;

        static Shader Standard
        {
            get
            {
                if (standard == null) standard = Shader.Find("Standard");
                return standard;
            }
        }

        /// <summary>A tiling ground or wall material. <paramref name="tileMeters"/> is the size of one texture repeat.</summary>
        public static Material Surface(string name, float tileMeters, Color fallback, Color tint = default(Color))
        {
            string key = "surface:" + name + ":" + tileMeters + ":" + tint;
            Material m;
            if (cache.TryGetValue(key, out m)) return m;
            m = BuildMaterial(Root + "Surfaces/" + name + "/textures/" + name, fallback);
            m.name = name;
            m.mainTextureScale = Vector2.one / tileMeters;
            if (tint != default(Color)) m.color = tint;
            cache[key] = m;
            return m;
        }

        /// <summary>Plain coloured Standard material (banners, cloth, recesses).</summary>
        public static Material Plain(Color color, float smoothness = 0.2f, float metallic = 0f)
        {
            var m = new Material(Standard) { color = color };
            m.SetFloat("_Glossiness", smoothness);
            m.SetFloat("_Metallic", metallic);
            return m;
        }

        /// <summary>
        /// Instantiates a prop model from Resources/Arena/Props/NAME/NAME and gives every slot its
        /// textured material. The model is scaled so its largest dimension along
        /// <paramref name="fitAxis"/> (x, y or z; y = height) equals <paramref name="size"/> metres,
        /// and placed so it sits on the ground at its pivot. Returns null if the model is missing.
        /// </summary>
        public static Transform Prop(string name, Transform parent, Vector3 position, float yaw, float size, int fitAxis = 1)
        {
            var prefab = Resources.Load<GameObject>(Root + "Props/" + name + "/" + name);
            if (prefab == null) return null;

            var holder = new GameObject(name).transform;
            holder.SetParent(parent, false);
            var model = Object.Instantiate(prefab, holder, false).transform;
            model.name = "Model";

            foreach (var col in model.GetComponentsInChildren<Collider>()) Object.Destroy(col);
            foreach (var r in model.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = PropMaterial(name, mats[i] != null ? mats[i].name : name);
                r.sharedMaterials = mats;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }

            // Fit to size and stand on the ground, centred on the holder.
            Bounds b;
            if (TryBounds(model, out b))
            {
                float dim = fitAxis == 0 ? b.size.x : fitAxis == 2 ? b.size.z : b.size.y;
                if (dim > 0.0001f) model.localScale *= size / dim;
                TryBounds(model, out b);
                model.position += new Vector3(-b.center.x, -b.min.y, -b.center.z);
            }

            holder.localPosition = position;
            holder.localRotation = Quaternion.Euler(0f, yaw, 0f);
            return holder;
        }

        /// <summary>World bounds of every renderer under <paramref name="t"/>.</summary>
        public static bool TryBounds(Transform t, out Bounds b)
        {
            b = new Bounds();
            bool any = false;
            foreach (var r in t.GetComponentsInChildren<Renderer>())
            {
                if (!any) { b = r.bounds; any = true; }
                else b.Encapsulate(r.bounds);
            }
            return any;
        }

        static Material PropMaterial(string asset, string slotName)
        {
            // FBX material names sometimes get " (Instance)" or ".001" style suffixes.
            string slot = slotName.Replace(" (Instance)", "");
            int dot = slot.IndexOf('.');
            if (dot > 0) slot = slot.Substring(0, dot);

            string key = "prop:" + asset + ":" + slot;
            Material m;
            if (cache.TryGetValue(key, out m)) return m;

            string folder = Root + "Props/" + asset + "/textures/";
            if (slot.EndsWith("_glass"))
            {
                m = Glass();
            }
            else
            {
                // Exact texture set for the slot, else the longest set name the slot starts with
                // (e.g. "horse_statue_01_base" shares "horse_statue_01"), else the asset's own set.
                string set = null;
                if (Resources.Load<Texture2D>(folder + slot + "_diff") != null) set = slot;
                else
                {
                    string probe = slot;
                    while (set == null && probe.LastIndexOf('_') > 0)
                    {
                        probe = probe.Substring(0, probe.LastIndexOf('_'));
                        if (Resources.Load<Texture2D>(folder + probe + "_diff") != null) set = probe;
                    }
                }
                if (set == null) set = asset;
                m = BuildMaterial(folder + set, new Color(0.6f, 0.5f, 0.4f));
            }
            m.name = slot;
            cache[key] = m;
            return m;
        }

        static Material BuildMaterial(string basePath, Color fallback)
        {
            var m = new Material(Standard);
            var diff = Resources.Load<Texture2D>(basePath + "_diff");
            var nrm = Resources.Load<Texture2D>(basePath + "_normal");
            var ms = Resources.Load<Texture2D>(basePath + "_ms");
            var ao = Resources.Load<Texture2D>(basePath + "_ao");

            if (diff != null) { m.mainTexture = diff; m.color = Color.white; }
            else m.color = fallback;
            if (nrm != null)
            {
                m.SetTexture("_BumpMap", nrm);
                m.SetFloat("_BumpScale", 1f);
                m.EnableKeyword("_NORMALMAP");
            }
            if (ms != null)
            {
                m.SetTexture("_MetallicGlossMap", ms);
                m.SetFloat("_GlossMapScale", 0.9f);
                m.EnableKeyword("_METALLICGLOSSMAP");
            }
            else
            {
                m.SetFloat("_Glossiness", 0.15f);
                m.SetFloat("_Metallic", 0f);
            }
            if (ao != null)
            {
                m.SetTexture("_OcclusionMap", ao);
                m.SetFloat("_OcclusionStrength", 1f);
            }
            return m;
        }

        static Material Glass()
        {
            var m = Plain(new Color(0.75f, 0.85f, 0.85f, 0.25f), 0.95f);
            m.SetFloat("_Mode", 3f); // Transparent
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            return m;
        }

        /// <summary>Equirectangular sky from Resources/Arena/Sky, or null if it is missing.</summary>
        public static Material Sky(string name, float exposure, float rotation)
        {
            var tex = Resources.Load<Texture>(Root + "Sky/" + name);
            var shader = Shader.Find("Skybox/Panoramic");
            if (tex == null || shader == null) return null;
            var m = new Material(shader) { name = name };
            m.SetTexture("_MainTex", tex);
            m.SetFloat("_Mapping", 1f);  // latitude-longitude layout
            m.EnableKeyword("_MAPPING_LATITUDE_LONGITUDE_LAYOUT");
            m.SetFloat("_ImageType", 0f); // 360 degrees
            m.SetFloat("_Exposure", exposure);
            m.SetFloat("_Rotation", rotation);
            return m;
        }
    }
}
