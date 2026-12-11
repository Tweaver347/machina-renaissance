using UnityEngine;

namespace Machina.Game.Arena
{
    /// <summary>
    /// Builds the training coliseum at runtime: a sand floor, a stone podium wall with two gates,
    /// stepped seating, an outer arcade against a late-afternoon sky, banners, braziers and
    /// props dressed around the edge. Art comes from <see cref="ArenaArt"/>; whatever is missing
    /// falls back to plain colours, so the arena always builds.
    ///
    /// Layout (metres, angles from +X towards +Z): fighters start near the centre facing +Z and
    /// the player is kept within <see cref="PlayRadius"/>. The main gate (lion over it) is at 90
    /// degrees, behind the dummy; the second gate is at 270, behind the player.
    /// Nothing built here, apart from the floor and the walls the camera must not pass, has a collider.
    /// </summary>
    public static class ArenaBuilder
    {
        public const float PlayRadius = 9.5f;      // DuelDirector keeps the player inside this
        const float RingIn = 10.0f, RingOut = 10.5f;
        const float WallIn = 14.0f, WallOut = 14.8f, WallHeight = 3.6f;
        const float GateHalfDeg = 7.2f, GateHeight = 3.0f;
        const int Tiers = 6;
        const float TierDepth = 1.0f, TierRise = 0.55f;
        const float ArcadeTop = 10.6f;

        public const string FloorName = "Arena Floor";
        public const string WallName = "Arena Wall";

        static Transform root;

        public static Transform Build()
        {
            root = new GameObject("Arena").transform;

            var sand = ArenaArt.Surface("sand_01", 4f, new Color(0.76f, 0.66f, 0.48f));
            var wallStone = ArenaArt.Surface("old_sandstone_02", 2.5f, new Color(0.78f, 0.62f, 0.42f));
            var seatStone = ArenaArt.Surface("large_sandstone_blocks", 3f, new Color(0.72f, 0.68f, 0.6f), new Color(1f, 0.93f, 0.82f));
            var trim = ArenaArt.Surface("stone_tiles_02", 1.5f, new Color(0.55f, 0.55f, 0.55f), new Color(0.95f, 0.88f, 0.78f));
            var wood = ArenaArt.Surface("medieval_wood", 1.2f, new Color(0.45f, 0.33f, 0.22f));
            var tunnel = ArenaArt.Surface("old_sandstone_02", 2.5f, new Color(0.3f, 0.24f, 0.18f), new Color(0.35f, 0.3f, 0.26f));

            BuildFloor(sand, trim);
            BuildPodiumWall(wallStone, trim);
            BuildGate(90f, true, wallStone, tunnel);
            BuildGate(270f, false, wallStone, tunnel);
            BuildSeating(seatStone, wallStone);
            BuildBanners();
            BuildBraziers(trim);
            BuildProps(wood);
            return root;
        }

        /// <summary>
        /// Late-afternoon light: a warm low sun, the Poly Haven sky as skybox and ambient light,
        /// a light haze, and one reflection probe rendered once so metal and stone pick up the sky.
        /// </summary>
        public static void SetupAtmosphere(Camera cam)
        {
            Light sun = RenderSettings.sun;
            if (sun == null)
                foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (l.type == LightType.Directional) { sun = l; break; }
            if (sun == null)
            {
                sun = new GameObject("Sun").AddComponent<Light>();
                sun.type = LightType.Directional;
            }
            sun.color = new Color(1f, 0.89f, 0.74f);
            sun.intensity = 1.25f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.85f;
            sun.transform.rotation = Quaternion.Euler(38f, 35f, 0f); // from behind the player's left shoulder
            RenderSettings.sun = sun;
            QualitySettings.shadowDistance = Mathf.Max(QualitySettings.shadowDistance, 60f);

            var sky = ArenaArt.Sky("qwantani_late_afternoon_puresky", 1.0f, 0f);
            if (sky != null)
            {
                RenderSettings.skybox = sky;
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Skybox;
                RenderSettings.ambientIntensity = 1f;
                if (cam != null) cam.clearFlags = CameraClearFlags.Skybox;
            }
            else
            {
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = new Color(0.62f, 0.68f, 0.78f);
                RenderSettings.ambientEquatorColor = new Color(0.62f, 0.55f, 0.45f);
                RenderSettings.ambientGroundColor = new Color(0.35f, 0.28f, 0.2f);
                if (cam != null)
                {
                    cam.clearFlags = CameraClearFlags.SolidColor;
                    cam.backgroundColor = new Color(0.62f, 0.7f, 0.82f);
                }
            }
            DynamicGI.UpdateEnvironment();

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.78f, 0.72f, 0.62f);
            RenderSettings.fogStartDistance = 35f;
            RenderSettings.fogEndDistance = 180f;
            if (cam != null) cam.farClipPlane = Mathf.Max(cam.farClipPlane, 400f);

            var probe = new GameObject("Arena Reflections").AddComponent<ReflectionProbe>();
            probe.transform.SetParent(root, false);
            probe.transform.localPosition = new Vector3(0f, 2f, 0f);
            probe.size = new Vector3(44f, 24f, 44f);
            probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Realtime;
            probe.refreshMode = UnityEngine.Rendering.ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = UnityEngine.Rendering.ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            probe.resolution = 128;
            probe.RenderProbe();
        }

        // ------------------------------------------------------------------ structure

        static void BuildFloor(Material sand, Material trim)
        {
            // Keeps a collider (CombatCamera ignores it by name) and extends under the gate tunnels.
            Solid(FloorName, ArenaMeshes.Annulus(0f, WallOut + 4.5f, 0f), sand, true);

            // Stone ring marking the edge of the fighting ground.
            Solid("Boundary Ring", ArenaMeshes.Annulus(RingIn, RingOut, 0.012f), trim, false);
        }

        static void BuildPodiumWall(Material stone, Material trim)
        {
            // Two long segments between the gates.
            float a0 = 90f + GateHalfDeg, a1 = 270f - GateHalfDeg;
            Solid(WallName, ArenaMeshes.WallSegment(WallIn, WallOut, 0f, WallHeight, a0, a1), stone, true);
            Solid(WallName, ArenaMeshes.WallSegment(WallIn, WallOut, 0f, WallHeight, 270f + GateHalfDeg, 450f - GateHalfDeg), stone, true);

            // Coping stones along the top, overhanging inward a little.
            Solid("Wall Coping", ArenaMeshes.WallSegment(WallIn - 0.15f, WallOut, WallHeight, WallHeight + 0.18f, 0f, 360f), trim, false);
            // A low plinth along the foot of the wall.
            Solid("Wall Plinth", ArenaMeshes.WallSegment(WallIn - 0.12f, WallIn, 0f, 0.35f, a0, a1), trim, false);
            Solid("Wall Plinth", ArenaMeshes.WallSegment(WallIn - 0.12f, WallIn, 0f, 0.35f, 270f + GateHalfDeg, 450f - GateHalfDeg), trim, false);

            // Pilasters for rhythm, skipping the gates.
            for (int i = 0; i < 24; i++)
            {
                float deg = i * 15f;
                if (Mathf.Abs(Mathf.DeltaAngle(deg, 90f)) < 14f || Mathf.Abs(Mathf.DeltaAngle(deg, 270f)) < 14f) continue;
                Box("Pilaster", Polar(WallIn - 0.12f, deg, WallHeight * 0.5f), new Vector3(0.55f, WallHeight, 0.3f), deg, stone);
            }
        }

        static void BuildGate(float deg, bool main, Material stone, Material tunnelMat)
        {
            float halfWidth = WallIn * GateHalfDeg * Mathf.Deg2Rad;     // about 1.75 m
            float gateTop = main ? WallHeight + 1.2f : WallHeight;

            // Lintel over the opening (and a raised gatehouse block over the main gate).
            Solid("Gate Lintel", ArenaMeshes.WallSegment(WallIn, WallOut, GateHeight, gateTop, deg - GateHalfDeg, deg + GateHalfDeg), stone, true);
            if (main)
                Solid("Gatehouse", ArenaMeshes.WallSegment(WallIn - 0.05f, WallOut, WallHeight, gateTop, deg - GateHalfDeg - 5f, deg + GateHalfDeg + 5f), stone, true);

            // Flanking pylons.
            foreach (float side in new[] { -1f, 1f })
            {
                float pd = deg + side * (GateHalfDeg + 1.6f);
                float h = gateTop + 0.4f;
                Box("Gate Pylon", Polar(WallIn - 0.2f, pd, h * 0.5f), new Vector3(0.8f, h, 0.55f), pd, stone);
                Box("Pylon Cap", Polar(WallIn - 0.2f, pd, h + 0.1f), new Vector3(1.0f, 0.2f, 0.75f), pd, stone);
            }

            // A short dark tunnel behind the opening so the gate doesn't show the void under the seats.
            float tunnelDepth = 3.5f;
            float rMid = WallOut + tunnelDepth * 0.5f;
            Box("Tunnel Wall", Polar(rMid, deg, GateHeight * 0.5f) + Tangent(deg) * (halfWidth + 0.1f), new Vector3(0.2f, GateHeight + 0.6f, tunnelDepth + 0.8f), deg, tunnelMat);
            Box("Tunnel Wall", Polar(rMid, deg, GateHeight * 0.5f) - Tangent(deg) * (halfWidth + 0.1f), new Vector3(0.2f, GateHeight + 0.6f, tunnelDepth + 0.8f), deg, tunnelMat);
            Box("Tunnel Roof", Polar(rMid, deg, GateHeight + 0.1f), new Vector3(halfWidth * 2f + 0.4f, 0.2f, tunnelDepth + 0.8f), deg, tunnelMat);
            Box("Tunnel End", Polar(WallOut + tunnelDepth, deg, GateHeight * 0.5f), new Vector3(halfWidth * 2f + 0.4f, GateHeight + 0.4f, 0.2f), deg, ArenaArt.Plain(new Color(0.04f, 0.03f, 0.025f)));
            Box("Tunnel Floor", Polar(rMid - 0.4f, deg, -0.04f), new Vector3(halfWidth * 2f + 0.4f, 0.06f, tunnelDepth + 1.2f), deg, tunnelMat);

            // Portcullis-style iron gate, half raised on the main gate.
            var gate = ArenaArt.Prop("large_iron_gate", root, Polar(WallIn + 0.4f, deg, 0f), Yaw(deg), halfWidth * 2f, 0);
            if (gate != null && main) gate.localPosition += Vector3.up * 1.1f;

            if (main)
            {
                // Il Leone's lion keeps watch over the main gate.
                ArenaArt.Prop("lion_head", root, Polar(WallIn - 0.15f, deg, GateHeight + 0.1f), Yaw(deg), 1.3f);

                // Statues on plinths either side.
                PlinthWithProp("marble_bust_01", deg + GateHalfDeg + 6.5f, 0.75f, stone);
                PlinthWithProp("horse_statue_01", deg - GateHalfDeg - 6.5f, 0.7f, stone);
            }
        }

        static void PlinthWithProp(string prop, float deg, float propHeight, Material stone)
        {
            const float plinthH = 1.25f;
            Box("Plinth", Polar(WallIn - 0.8f, deg, plinthH * 0.5f), new Vector3(0.75f, plinthH, 0.75f), deg, stone);
            ArenaArt.Prop(prop, root, Polar(WallIn - 0.8f, deg, plinthH), Yaw(deg), propHeight);
        }

        static void BuildSeating(Material seat, Material wall)
        {
            float y = WallHeight + 0.18f;
            for (int i = 0; i < Tiers; i++)
            {
                float r = WallOut + i * TierDepth;
                Solid("Seat Riser", ArenaMeshes.CurvedFace(r, y, y + TierRise, 0f, 360f, true), seat, false);
                y += TierRise;
                Solid("Seat Tread", ArenaMeshes.Annulus(r, r + TierDepth, y), seat, false);
            }

            // Outer arcade: piers with open bays to the sky, under a continuous attic band.
            float rOuter = WallOut + Tiers * TierDepth;
            float bandBottom = ArcadeTop - 1.2f;
            Solid("Arcade Band", ArenaMeshes.WallSegment(rOuter, rOuter + 0.7f, bandBottom, ArcadeTop, 0f, 360f), wall, false);
            Solid("Arcade Cornice", ArenaMeshes.WallSegment(rOuter - 0.2f, rOuter + 0.9f, ArcadeTop, ArcadeTop + 0.25f, 0f, 360f), wall, false);
            float pierH = bandBottom - y;
            for (int i = 0; i < 48; i++)
            {
                float deg = i * 7.5f;
                Box("Arcade Pier", Polar(rOuter + 0.35f, deg, y + pierH * 0.5f), new Vector3(0.9f, pierH, 0.7f), deg, wall);
            }
            // A low parapet the "spectators" would lean on.
            Solid("Arcade Parapet", ArenaMeshes.WallSegment(rOuter, rOuter + 0.7f, y, y + 0.9f, 0f, 360f), wall, false);
        }

        // ------------------------------------------------------------------ dressing

        static void BuildBanners()
        {
            var tex = BannerTexture();
            var mat = ArenaArt.Plain(Color.white, 0.1f);
            mat.mainTexture = tex;
            mat.SetFloat("_Mode", 1f); // Cutout, for the swallowtail
            mat.SetFloat("_Cutoff", 0.5f);
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;

            for (int i = 0; i < 12; i++)
            {
                float deg = 7.5f + i * 30f;
                if (Mathf.Abs(Mathf.DeltaAngle(deg, 90f)) < 20f || Mathf.Abs(Mathf.DeltaAngle(deg, 270f)) < 20f) continue;
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Object.Destroy(q.GetComponent<Collider>());
                q.name = "Banner";
                q.transform.SetParent(root, false);
                q.transform.localPosition = Polar(WallIn - 0.03f, deg, WallHeight - 1.25f);
                q.transform.localRotation = Quaternion.LookRotation(Dir(deg));   // visible side faces the centre
                q.transform.localScale = new Vector3(1.1f, 2.4f, 1f);
                var r = q.GetComponent<Renderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                // Wooden pole the banner hangs from.
                var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Object.Destroy(pole.GetComponent<Collider>());
                pole.name = "Banner Pole";
                pole.transform.SetParent(root, false);
                pole.transform.localPosition = Polar(WallIn - 0.06f, deg, WallHeight - 0.03f);
                pole.transform.localRotation = Quaternion.LookRotation(Dir(deg)) * Quaternion.Euler(0f, 0f, 90f);
                pole.transform.localScale = new Vector3(0.05f, 0.65f, 0.05f);
                pole.GetComponent<Renderer>().sharedMaterial = ArenaArt.Plain(new Color(0.75f, 0.58f, 0.2f), 0.6f, 0.8f);
            }
        }

        /// <summary>Crimson banner with a gold border and a gear: the automata workshops' colours.</summary>
        static Texture2D BannerTexture()
        {
            const int w = 96, h = 208;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "Banner", wrapMode = TextureWrapMode.Clamp };
            var crimson = new Color(0.48f, 0.06f, 0.07f);
            var gold = new Color(0.86f, 0.66f, 0.24f);
            var px = new Color[w * h];
            Vector2 c = new Vector2(w * 0.5f, h * 0.6f);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    Color col = crimson;
                    // Swallowtail notch at the bottom.
                    float notch = 26f * (1f - Mathf.Abs(x - w * 0.5f) / (w * 0.5f));
                    if (y < notch) { px[y * w + x] = new Color(0, 0, 0, 0); continue; }
                    bool border = x < 5 || x >= w - 5 || y >= h - 5 || (y < notch + 5);
                    // Gear: ring with 10 teeth and a hub.
                    Vector2 d = new Vector2(x + 0.5f, y + 0.5f) - c;
                    float r = d.magnitude;
                    float ang = Mathf.Atan2(d.y, d.x);
                    float toothR = 30f + (Mathf.Repeat(ang / (Mathf.PI * 2f) * 10f, 1f) < 0.5f ? 6f : 0f);
                    bool gear = (r < toothR && r > 18f) || r < 7f;
                    bool spoke = r < 20f && r > 6f && (Mathf.Abs(d.x) < 2.5f || Mathf.Abs(d.y) < 2.5f);
                    if (border || gear || spoke) col = gold;
                    // Soft vertical folds.
                    float fold = 0.88f + 0.12f * Mathf.Sin(x / (float)w * Mathf.PI * 5f);
                    col *= fold; col.a = 1f;
                    px[y * w + x] = col;
                }
            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }

        static void BuildBraziers(Material trim)
        {
            foreach (float deg in new[] { 45f, 135f, 225f, 315f })
            {
                var pos = Polar(WallIn - 1.4f, deg, 0f);
                // Fluted stone pedestal.
                var ped = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Object.Destroy(ped.GetComponent<Collider>());
                ped.name = "Brazier Pedestal";
                ped.transform.SetParent(root, false);
                ped.transform.localPosition = pos + Vector3.up * 0.5f;
                ped.transform.localScale = new Vector3(0.55f, 0.5f, 0.55f);
                ped.GetComponent<Renderer>().sharedMaterial = trim;

                var pit = ArenaArt.Prop("stone_fire_pit", root, pos + Vector3.up * 1.0f, deg, 1.1f, 0);
                float top = 1.0f + 0.25f;
                if (pit == null)
                {
                    var bowl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    Object.Destroy(bowl.GetComponent<Collider>());
                    bowl.name = "Brazier Bowl";
                    bowl.transform.SetParent(root, false);
                    bowl.transform.localPosition = pos + Vector3.up * 1.1f;
                    bowl.transform.localScale = new Vector3(1f, 0.1f, 1f);
                    bowl.GetComponent<Renderer>().sharedMaterial = ArenaArt.Plain(new Color(0.25f, 0.2f, 0.15f), 0.4f, 0.7f);
                }
                BrazierFire.Create(root, pos + Vector3.up * top);
            }
        }

        static void BuildProps(Material wood)
        {
            // Weapon wall (east): arms leaning against the wall, a low table in front.
            Lean("kite_shield", -9f, 1.39f, 12f);
            Lean("antique_estoc", -5f, 1.49f, 10f);
            Lean("ornate_war_hammer", -2.5f, 0.71f, 14f);
            Lean("ornate_medieval_mace", 0f, 0.63f, 14f);
            Lean("wooden_axe", 2.5f, 0.63f, 12f);
            Lean("kite_shield", 6f, 1.39f, 12f);
            var tablePos = Polar(12.4f, 0f, 0f);
            var table = ArenaArt.Prop("WoodenTable_01", root, tablePos, Yaw(0f), 1.8f, 0);
            float tableTop = 0.55f;
            if (table != null)
            {
                Bounds tb;
                if (ArenaArt.TryBounds(table, out tb)) tableTop = tb.max.y;
                ArenaArt.Prop("brass_goblets", root, tablePos + Tangent(0f) * 0.45f + Vector3.up * tableTop, Yaw(0f), 0.27f, 0);
                ArenaArt.Prop("wooden_lantern_01", root, tablePos - Tangent(0f) * 0.55f + Vector3.up * tableTop, Yaw(0f), 0.53f);
            }

            // Clockmaker's corner (north-east): the workshop that builds the automata.
            ArenaArt.Prop("vintage_grandfather_clock_01", root, Polar(WallIn - 0.55f, 24f, 0f), Yaw(24f), 2.19f);
            ArenaArt.Prop("spinning_wheel_01", root, Polar(12.6f, 32f, 0f), Yaw(32f) - 30f, 0.97f);
            ArenaArt.Prop("treasure_chest", root, Polar(13.0f, 16f, 0f), Yaw(16f), 0.62f);

            // Stores (west): barrels, crates and a bucket.
            ArenaArt.Prop("wooden_barrels_01", root, Polar(12.2f, 180f, 0f), Yaw(180f), 0.96f);
            ArenaArt.Prop("wine_barrel_01", root, Polar(13.0f, 160f, 0f), Yaw(160f), 0.87f);
            ArenaArt.Prop("wine_barrel_01", root, Polar(12.9f, 155.5f, 0f), Yaw(155.5f) + 40f, 0.87f);
            ArenaArt.Prop("wooden_crate_02", root, Polar(13.1f, 199f, 0f), Yaw(199f), 0.46f);
            ArenaArt.Prop("wooden_crate_01", root, Polar(13.1f, 199f, 0.46f), Yaw(199f) + 15f, 0.35f);
            ArenaArt.Prop("wooden_crate_01", root, Polar(12.5f, 204f, 0f), Yaw(204f) - 20f, 0.35f);
            ArenaArt.Prop("wooden_bucket_01", root, Polar(12.0f, 196f, 0f), 0f, 0.55f);

            // A cannon by the rear gate, for the age of gunpowder.
            ArenaArt.Prop("cannon_01", root, Polar(12.4f, 248f, 0f), Yaw(248f), 0.79f);

            // Training pells (south-east): plain wooden posts to practise cuts on.
            foreach (float deg in new[] { 289f, 296f, 303f })
            {
                var basePos = Polar(12.3f, deg, 0f);
                var post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Object.Destroy(post.GetComponent<Collider>());
                post.name = "Pell";
                post.transform.SetParent(root, false);
                post.transform.localPosition = basePos + Vector3.up * 0.9f;
                post.transform.localScale = new Vector3(0.28f, 0.9f, 0.28f);
                post.GetComponent<Renderer>().sharedMaterial = wood;
                Box("Pell Foot", basePos + Vector3.up * 0.08f, new Vector3(0.8f, 0.16f, 0.8f), deg + 45f, wood);
            }
        }

        /// <summary>A prop leaning back against the podium wall.</summary>
        static void Lean(string prop, float deg, float height, float tilt)
        {
            float r = WallIn - 0.12f - Mathf.Sin(tilt * Mathf.Deg2Rad) * height - 0.08f;
            var t = ArenaArt.Prop(prop, root, Polar(r, deg, 0f), Yaw(deg), height);
            if (t != null) t.localRotation = Quaternion.Euler(0f, Yaw(deg), 0f) * Quaternion.Euler(-tilt, 0f, 0f);
        }

        // ------------------------------------------------------------------ helpers

        static Vector3 Dir(float deg) { float a = deg * Mathf.Deg2Rad; return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); }
        static Vector3 Tangent(float deg) { float a = deg * Mathf.Deg2Rad; return new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)); }
        static Vector3 Polar(float r, float deg, float y) { return Dir(deg) * r + Vector3.up * y; }

        /// <summary>Yaw that turns a model's +Z to face the arena centre from angle <paramref name="deg"/>.</summary>
        static float Yaw(float deg) { Vector3 d = -Dir(deg); return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; }

        static GameObject Solid(string name, Mesh mesh, Material mat, bool collider)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            if (collider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            return go;
        }

        /// <summary>A box at <paramref name="pos"/>, its local Z pointing at the centre from angle <paramref name="deg"/>.</summary>
        static GameObject Box(string name, Vector3 pos, Vector3 size, float deg, Material mat)
        {
            var go = Solid(name, ArenaMeshes.Box(size), mat, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, Yaw(deg), 0f);
            return go;
        }
    }
}
