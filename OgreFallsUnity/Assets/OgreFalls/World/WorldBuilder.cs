using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace OgreFalls.World
{
    /// <summary>
    /// Builds the outdoor world from a seed: terrain, water, trees and rocks, towns, caves and dungeons, and the light,
    /// sky, fog and post-processing. By default it uses the seed of your saved game (read-only), so it shows the same
    /// world you're playing in the raylib version.
    /// </summary>
    public sealed class WorldBuilder : MonoBehaviour
    {
        [Tooltip("Use the seed of the saved game if there is one.")]
        public bool useSaveSeed = true;
        public int seed = 1;
        public bool buildOnStart = true;

        [Header("Look")]
        public Color skyHorizon = new Color(0.70f, 0.78f, 0.86f);
        public Color skyZenith = new Color(0.27f, 0.47f, 0.78f);
        [Range(0f, 0.05f)] public float fogDensity = 0.0045f;
        public Vector3 sunAngles = new Vector3(36f, -38f, 0f);

        internal GameMap Map { get; private set; }
        internal WorldShape Shape { get; private set; }
        public int BuiltSeed { get; private set; }
        public Vector3 StartPosition { get; private set; }
        public float StartYaw { get; private set; }
        /// <summary>The start point in game coordinates (the home town's tile).</summary>
        public Vector2 StartTile { get; private set; }

        Transform root, models;
        System.Collections.Generic.List<FoliageChunk> foliage = new System.Collections.Generic.List<FoliageChunk>();

        /// <summary>Leaves out the trees and bushes on these tiles (key z * W + x) and puts back any others.</summary>
        public void ClearFoliage(System.Collections.Generic.HashSet<int> tiles)
        {
            foreach (var c in foliage) if (c != null) c.Hide(tiles);
        }

        void Start()
        {
            if (buildOnStart) Build();
        }

        /// <summary>The seed to build: the saved game's, if asked for and there is one; otherwise the seed field.</summary>
        public int ChooseSeed()
        {
            if (useSaveSeed && Storage.HasSave)
            {
                var save = Storage.Load();
                if (save != null) return save.Seed;
            }
            return seed;
        }

        public void Build() => Build(ChooseSeed());

        public void Build(int worldSeed)
        {
            Clear();
            BuiltSeed = worldSeed;
            var t0 = Time.realtimeSinceStartup;
            Map = WorldGen.Overworld(worldSeed);
            Shape = new WorldShape(Map, worldSeed);

            root = new GameObject("World").transform;
            root.SetParent(transform, false);
            // Models are made in game coordinates; this flips them into Unity's (see GameSpace). Unity draws mirrored
            // transforms correctly. The terrain can't be mirrored, so it samples the shape flipped instead.
            models = new GameObject("Models").transform;
            models.SetParent(root, false);
            models.localScale = new Vector3(1f, 1f, -1f);

            SetUpLighting();
            WorldTerrain.Build(Shape, TerrainMaterial(), root);
            BuildWater();
            foliage = WorldFoliage.Build(Shape, worldSeed, FoliageMaterials(), models);
            WorldSites.Build(Shape, SiteMaterials(), models);

            // The game starts you in your home town; out here that's its tile. Face the middle of the continent.
            var home = Map.Places.Find(p => p.IsHome) ?? (Map.Places.Count > 0 ? Map.Places[0] : null);
            var at = home != null ? new Vector2(home.X, home.Z) : new Vector2(Map.W / 2f, Map.H / 2f);
            var inland = new Vector2(WorldGen.ContinentOf((int)at.x) == 0 ? WorldGen.W * 0.27f : WorldGen.W * 0.73f, Map.H * 0.5f) - at;
            StartYaw = inland.sqrMagnitude > 0.01f ? GameSpace.YawOf(inland) : 0f;
            StartTile = at;
            StartPosition = GameSpace.ToUnity(at, Shape.HeightAt(at.x, at.y));
            Debug.Log($"OgreFalls: built world {worldSeed} ({Map.W}x{Map.H} tiles, {Map.Places.Count} places) in {Time.realtimeSinceStartup - t0:0.0}s");
        }

        public void Clear()
        {
            if (root == null) return;
            if (Application.isPlaying) Destroy(root.gameObject); else DestroyImmediate(root.gameObject);
            root = null;
        }

        // ------------------------------------------------------------------ light, sky, fog, post-processing

        void SetUpLighting()
        {
            var sun = FindAnyObjectByType<Light>();
            if (sun == null || sun.type != LightType.Directional)
            {
                sun = new GameObject("Sun").AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.transform.SetParent(root, false);
            }
            sun.transform.rotation = Quaternion.Euler(sunAngles);
            sun.color = new Color(1f, 0.94f, 0.84f);
            sun.intensity = 1.5f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.85f;
            sun.shadowNormalBias = 0.3f;
            RenderSettings.sun = sun;

            var sky = Resources.Load<Material>("OgreFalls/Sky");
            if (sky == null)
            {
                sky = new Material(Shader.Find("Skybox/Procedural"));
                sky.SetFloat("_SunSize", 0.035f);
                sky.SetFloat("_AtmosphereThickness", 0.9f);
                sky.SetColor("_SkyTint", new Color(0.52f, 0.55f, 0.6f));
                sky.SetColor("_GroundColor", new Color(0.4f, 0.42f, 0.44f));
                sky.SetFloat("_Exposure", 1.25f);
            }
            RenderSettings.skybox = sky;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = skyZenith * 1.05f;
            RenderSettings.ambientEquatorColor = Color.Lerp(skyHorizon, new Color(0.45f, 0.48f, 0.4f), 0.4f) * 0.9f;
            RenderSettings.ambientGroundColor = new Color(0.33f, 0.34f, 0.29f);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = fogDensity;
            RenderSettings.fogColor = skyHorizon;

            // Reflections of the sky for shiny things (wet rock, snow, the ships' paint).
            var probe = new GameObject("Sky Reflection").AddComponent<ReflectionProbe>();
            probe.transform.SetParent(root, false);
            probe.transform.position = GameSpace.ToUnity(Map.W / 2f, 20f, Map.H / 2f);
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.clearFlags = ReflectionProbeClearFlags.Skybox;
            probe.cullingMask = 0;
            probe.size = new Vector3(4000, 4000, 4000);
            probe.resolution = 128;
            probe.RenderProbe();

            var volume = new GameObject("Post-processing").AddComponent<Volume>();
            volume.transform.SetParent(root, false);
            volume.isGlobal = true;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);
            var bloom = profile.Add<Bloom>(true);
            bloom.intensity.Override(0.45f);
            bloom.threshold.Override(1.05f);
            bloom.scatter.Override(0.65f);
            var grade = profile.Add<ColorAdjustments>(true);
            grade.postExposure.Override(0.35f);
            grade.contrast.Override(14f);
            grade.saturation.Override(10f);
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.2f);
            vignette.smoothness.Override(0.45f);
            var white = profile.Add<WhiteBalance>(true);
            white.temperature.Override(4f);
            volume.sharedProfile = profile;

            var cam = Camera.main;
            if (cam != null)
            {
                cam.farClipPlane = 1500f;
                cam.nearClipPlane = 0.03f;
                cam.clearFlags = CameraClearFlags.Skybox;
                var data = cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = true;
                data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                data.antialiasingQuality = AntialiasingQuality.High;
            }
        }

        // ------------------------------------------------------------------ water

        void BuildWater()
        {
            const float Step = 0.5f;
            float x0 = -0.5f - WorldShape.Margin, z0 = -0.5f - WorldShape.Margin;
            int nx = Mathf.CeilToInt((Map.W + 2 * WorldShape.Margin) / Step), nz = Mathf.CeilToInt((Map.H + 2 * WorldShape.Margin) / Step);
            var verts = new Vector3[(nx + 1) * (nz + 1)];
            for (int z = 0; z <= nz; z++)
                for (int x = 0; x <= nx; x++)
                    verts[z * (nx + 1) + x] = new Vector3(x0 + x * Step, 0f, z0 + z * Step);
            var tris = new int[nx * nz * 6];
            int k = 0;
            for (int z = 0; z < nz; z++)
                for (int x = 0; x < nx; x++)
                {
                    int i = z * (nx + 1) + x;
                    tris[k++] = i; tris[k++] = i + nx + 1; tris[k++] = i + 1;
                    tris[k++] = i + 1; tris[k++] = i + nx + 1; tris[k++] = i + nx + 2;
                }
            var mesh = new Mesh { name = "Water", indexFormat = IndexFormat.UInt32, vertices = verts, triangles = tris };
            mesh.RecalculateNormals();
            mesh.bounds = new Bounds(mesh.bounds.center, mesh.bounds.size + Vector3.up * 2f);

            var mat = Resources.Load<Material>("OgreFalls/Water");
            mat = mat != null ? new Material(mat) : new Material(Shader.Find("OgreFalls/Water"));
            mat.SetColor("_SkyHorizon", skyHorizon);
            mat.SetColor("_SkyZenith", skyZenith);
            float calmAt = WorldShape.Margin - 10f;   // waves fade out over the next 8 units, flat by the grid's edge
            mat.SetVector("_CalmRect", new Vector4(-calmAt, -(Map.H + calmAt), Map.W + calmAt, calmAt));   // Unity x and z

            var go = new GameObject("Water");
            go.transform.SetParent(models, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;

            // Open sea out to the horizon: a coarse ring around the detailed water (deep, so no shore effects).
            const float Far = 1500f;
            float x1 = x0 + nx * Step, z1 = z0 + nz * Step;
            var ring = new Mesh { name = "Open sea" };
            ring.vertices = new[]
            {
                new Vector3(-Far, 0, -Far), new Vector3(Far, 0, -Far), new Vector3(Far, 0, Far), new Vector3(-Far, 0, Far),
                new Vector3(x0, 0, z0), new Vector3(x1, 0, z0), new Vector3(x1, 0, z1), new Vector3(x0, 0, z1),
            };
            ring.triangles = new[] { 0, 4, 1, 1, 4, 5, 1, 5, 2, 2, 5, 6, 2, 6, 3, 3, 6, 7, 3, 7, 0, 0, 7, 4 };
            ring.RecalculateNormals();
            var sea = new GameObject("Open sea");
            sea.transform.SetParent(models, false);
            sea.AddComponent<MeshFilter>().sharedMesh = ring;
            var sr = sea.AddComponent<MeshRenderer>();
            sr.sharedMaterial = mat;
            sr.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ------------------------------------------------------------------ materials

        static Material terrainMat;
        static Material TerrainMaterial()
        {
            if (terrainMat != null) return terrainMat;
            var m = Resources.Load<Material>("OgreFalls/Terrain");
            terrainMat = m != null ? m : new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit"));
            return terrainMat;
        }

        static Material Lit(string name, Color c, float smooth, Texture2D tex = null, Color? emission = null)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", 0f);
            if (tex != null) m.SetTexture("_BaseMap", tex);
            if (emission != null)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            return m;
        }

        static Material[] foliageMats, siteMats;

        static Material[] FoliageMaterials()
        {
            if (foliageMats != null) return foliageMats;
            var bark = Pattern("Bark", 0, (u, v) => 0.65f + 0.35f * Noise.Fbm(u * 24f, v * 3f, 5, 4, 24));
            var leaf = Pattern("Leaves", 1, (u, v) => 0.6f + 0.55f * Noise.Fbm(u * 16f, v * 16f, 6, 4, 16));
            var m = new Material[WorldFoliage.Count];
            m[WorldFoliage.Bark] = Lit("Bark", new Color(0.36f, 0.27f, 0.19f), 0.12f, bark);
            m[WorldFoliage.Leaves] = Lit("Leaves", new Color(0.27f, 0.42f, 0.13f), 0.2f, leaf);
            m[WorldFoliage.LeavesDark] = Lit("Leaves dark", new Color(0.17f, 0.31f, 0.11f), 0.2f, leaf);
            m[WorldFoliage.Needles] = Lit("Needles", new Color(0.11f, 0.24f, 0.14f), 0.15f, leaf);
            m[WorldFoliage.Rock] = Lit("Boulder", new Color(0.5f, 0.48f, 0.45f), 0.22f, Pattern("Boulder", 2, (u, v) => 0.6f + 0.5f * Noise.Ridged(u * 12f, v * 12f, 7, 4, 12)));
            m[WorldFoliage.JungleLeaves] = Lit("Jungle leaves", new Color(0.24f, 0.46f, 0.12f), 0.3f, leaf);
            return foliageMats = m;
        }

        static Material[] SiteMaterials()
        {
            if (siteMats != null) return siteMats;
            var stone = Pattern("Stone", 3, (u, v) => 0.65f + 0.4f * Noise.Fbm(u * 20f, v * 20f, 8, 4, 20));
            var wood = Pattern("Wood", 4, (u, v) => 0.65f + 0.35f * Noise.Fbm(u * 3f, v * 30f, 9, 4, 3));
            var m = new Material[WorldSites.Count];
            m[WorldSites.Stone] = Lit("Stone", new Color(0.58f, 0.56f, 0.52f), 0.2f, stone);
            m[WorldSites.Wood] = Lit("Wood", new Color(0.45f, 0.32f, 0.2f), 0.15f, wood);
            m[WorldSites.RoofTiles] = Lit("Roof", new Color(0.55f, 0.24f, 0.15f), 0.25f, stone);
            m[WorldSites.Plaster] = Lit("Plaster", new Color(0.86f, 0.81f, 0.7f), 0.1f, stone);
            m[WorldSites.Dark] = Lit("Darkness", new Color(0.01f, 0.01f, 0.01f), 0f);
            m[WorldSites.Lava] = Lit("Lava", new Color(0.3f, 0.06f, 0.01f), 0.6f, null, new Color(4f, 1.3f, 0.25f));
            m[WorldSites.Sail] = Lit("Sail", new Color(0.88f, 0.85f, 0.78f), 0.05f, wood);
            return siteMats = m;
        }

        /// <summary>A small tileable greyscale pattern used as a material's base map (its colour tints it).</summary>
        static Texture2D Pattern(string name, int seed, System.Func<float, float, float> f)
        {
            const int S = 256;
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float v = Mathf.Clamp01(f(x / (float)S, y / (float)S));
                    byte b = (byte)(v * 255);
                    px[y * S + x] = new Color32(b, b, b, 255);
                }
            var t = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }
    }
}
