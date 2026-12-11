using UnityEngine;

namespace Machina.Game.Arena
{
    /// <summary>
    /// Fire in a brazier: a flickering warm point light and a small additive particle flame.
    /// Cosmetic only; nothing here touches the deterministic combat simulation.
    /// </summary>
    public sealed class BrazierFire : MonoBehaviour
    {
        public float BaseIntensity = 1.6f;
        Light glow;
        float seed;
        static Material flameMaterial;

        public static BrazierFire Create(Transform parent, Vector3 localPos, float scale = 1f)
        {
            var go = new GameObject("Fire");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var fire = go.AddComponent<BrazierFire>();
            fire.seed = Random.value * 100f;

            fire.glow = go.AddComponent<Light>();
            fire.glow.type = LightType.Point;
            fire.glow.color = new Color(1f, 0.62f, 0.3f);
            fire.glow.range = 7f * scale;
            fire.glow.intensity = fire.BaseIntensity;
            fire.glow.shadows = LightShadows.None;

            var mat = FlameMaterial();
            if (mat != null)
            {
                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.duration = 1f;
                main.loop = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.8f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f * scale, 1.3f * scale);
                main.startSize = new ParticleSystem.MinMaxCurve(0.35f * scale, 0.7f * scale);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.55f, 0.15f, 0.9f), new Color(1f, 0.8f, 0.35f, 0.9f));
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 80;

                var emission = ps.emission;
                emission.rateOverTime = 40f;

                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Circle;
                shape.radius = 0.25f * scale;
                shape.rotation = new Vector3(-90f, 0f, 0f);

                var size = ps.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.1f));

                var col = ps.colorOverLifetime;
                col.enabled = true;
                var g = new Gradient();
                g.SetKeys(
                    new[] { new GradientColorKey(new Color(1f, 0.85f, 0.4f), 0f), new GradientColorKey(new Color(1f, 0.35f, 0.08f), 0.6f), new GradientColorKey(new Color(0.3f, 0.1f, 0.05f), 1f) },
                    new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, 0.15f), new GradientAlphaKey(0f, 1f) });
                col.color = g;

                var renderer = go.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = mat;
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
                ps.Play();
            }
            return fire;
        }

        void Update()
        {
            float t = Time.time * 9f + seed;
            float n = Mathf.PerlinNoise(t, seed) * 0.6f + Mathf.PerlinNoise(t * 2.3f, seed + 7f) * 0.4f;
            glow.intensity = BaseIntensity * (0.75f + 0.5f * n);
        }

        static Material FlameMaterial()
        {
            if (flameMaterial != null) return flameMaterial;
            var shader = Shader.Find("Legacy Shaders/Particles/Additive");
            if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
            if (shader == null) return null;

            // Soft round sprite, so no texture asset is needed.
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "FlameSprite" };
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    a = a * a;
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            tex.SetPixels(px);
            tex.Apply();

            flameMaterial = new Material(shader) { name = "Flame" };
            flameMaterial.mainTexture = tex;
            if (flameMaterial.HasProperty("_TintColor")) flameMaterial.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
            return flameMaterial;
        }
    }
}
