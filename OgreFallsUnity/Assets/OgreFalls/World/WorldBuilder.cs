using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace OgreFalls.World
{
    /// <summary>
    /// Builds the outdoor world from a seed: terrain, water, trees and rocks, towns, caves and dungeons, and the light,
    /// sky, fog and post-processing. By default it uses the seed of your saved game (read-only), so it shows the same
    /// world you're playing in the raylib version. It also builds and shows the other maps of that world when you go
    /// into them (Show): a town, a building's inside, a cave or dungeon level, each with its own light.
    /// </summary>
    public sealed class WorldBuilder : MonoBehaviour
    {
        [Tooltip("Use the seed of the saved game if there is one.")]
        public bool useSaveSeed = true;
        public int seed = 1;
        public bool buildOnStart = true;
        [Tooltip("Every character model (people, creatures, and the things they hold), by file name. Filled by OgreFalls > Set Up Project.")]
        public CharacterModel[] characterModels = new CharacterModel[0];

        /// <summary>The model from Characters/(file).glb, or null.</summary>
        internal CharacterModel ModelFile(string file)
        {
            if (characterModels != null)
                foreach (var m in characterModels) if (m != null && m.key == file) return m;
            return null;
        }

        [Header("Look")]
        public Color skyHorizon = new Color(0.70f, 0.78f, 0.86f);
        public Color skyZenith = new Color(0.27f, 0.47f, 0.78f);
        [Range(0f, 0.05f)] public float fogDensity = 0.0045f;
        public Vector3 sunAngles = new Vector3(36f, -38f, 0f);

        /// <summary>The overworld and its shape (whatever map is shown).</summary>
        internal GameMap Map { get; private set; }
        internal WorldShape Shape { get; private set; }
        /// <summary>Every map of this world, made when first visited.</summary>
        internal GameMaps Maps { get; private set; }
        /// <summary>The map being shown and its shape.</summary>
        internal GameMap Current => shown != null ? shown.Map : Map;
        internal MapShape CurrentShape => shown != null ? shown.Shape : Shape;
        public int BuiltSeed { get; private set; }
        /// <summary>Goes up each time a new world is built.</summary>
        public int BuildCount { get; private set; }
        public Vector3 StartPosition { get; private set; }
        public float StartYaw { get; private set; }
        /// <summary>The start point in game coordinates (the home town's tile).</summary>
        public Vector2 StartTile { get; private set; }

        /// <summary>One built map: its objects, shape and moving parts.</summary>
        sealed class Built
        {
            public GameMap Map;
            public MapShape Shape;
            public GameObject Root;
            public List<FoliageChunk> Foliage = new List<FoliageChunk>();
            public Level Level;
        }

        readonly Dictionary<string, Built> built = new Dictionary<string, Built>();
        readonly List<string> recent = new List<string>();
        Built shown;
        Transform root, models, lights;
        Light sun, carried;
        ReflectionProbe skyProbe;
        Volume volume;
        Material skyMaterial;
        readonly List<Light> torchLights = new List<Light>();
        const int TorchLights = 6;
        const float TorchReach = 10f;

        /// <summary>Leaves out the trees and bushes on these tiles (key z * W + x) and puts back any others.</summary>
        public void ClearFoliage(HashSet<int> tiles)
        {
            if (shown == null) return;
            foreach (var c in shown.Foliage) if (c != null) c.Hide(tiles);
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

        public void Build(int worldSeed) => Build(worldSeed, false);

        /// <param name="fresh">A new adventure: the save on disk is not read (it's replaced at your first rest).</param>
        public void Build(int worldSeed, bool fresh)
        {
            Clear();
            BuiltSeed = worldSeed;
            BuildCount++;
            var t0 = Time.realtimeSinceStartup;
            Map = WorldGen.Overworld(worldSeed);
            Shape = new WorldShape(Map, worldSeed);
            SaveData save = null;
            try { if (!fresh && Storage.HasSave) save = Storage.Load(); }
            catch (System.Exception e) { Debug.LogWarning("OgreFalls: couldn't read the save: " + e.Message); }
            Maps = new GameMaps(Map, worldSeed, save);

            SetUpLighting();
            root = new GameObject("World").transform;
            root.SetParent(transform, false);
            // Models are made in game coordinates; this flips them into Unity's (see GameSpace). Unity draws mirrored
            // transforms correctly. The terrain can't be mirrored, so it samples the shape flipped instead.
            models = new GameObject("Models").transform;
            models.SetParent(root, false);
            models.localScale = new Vector3(1f, 1f, -1f);

            WorldTerrain.Build(Shape, TerrainMaterial(), root);
            BuildWater(Map, models);
            var world = new Built { Map = Map, Shape = Shape, Root = root.gameObject };
            world.Foliage = WorldFoliage.Build(Shape, worldSeed, FoliageMaterials(), models);
            WorldSites.Build(Shape, SiteMaterials(), models);
            built["world"] = world;
            shown = world;
            ApplyLook(MapStyle.Outdoor);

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
            foreach (var b in built.Values) Kill(b.Root);
            built.Clear();
            recent.Clear();
            shown = null;
            if (lights != null) Kill(lights.gameObject);
            lights = null;
            torchLights.Clear();
            root = null;
        }

        static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        // ------------------------------------------------------------------ other maps

        /// <summary>Shows a map of this world (built the first time; the last few are kept, hidden, for going back).</summary>
        internal void Show(GameMap m)
        {
            if (shown != null && shown.Map == m) return;
            if (!built.TryGetValue(m.Key, out var b) || b.Root == null)
            {
                var t0 = Time.realtimeSinceStartup;
                b = Make(m);
                built[m.Key] = b;
                Debug.Log($"OgreFalls: built {m.Key} ({m.Name}, {m.W}x{m.H}) in {Time.realtimeSinceStartup - t0:0.00}s");
            }
            if (shown != null && shown.Root != null) shown.Root.SetActive(false);
            shown = b;
            b.Root.SetActive(true);
            recent.Remove(m.Key);
            recent.Add(m.Key);
            // Keep the world and the last four places; build the rest again if they're visited.
            while (recent.Count > 5)
            {
                string old = recent.Find(k => k != "world" && k != m.Key);
                if (old == null) break;
                recent.Remove(old);
                if (built.TryGetValue(old, out var gone)) { Kill(gone.Root); built.Remove(old); }
            }
            ApplyLook(m.Style);
        }

        Built Make(GameMap m)
        {
            int s = Maps.SeedOf(m.Key);
            var b = new Built { Map = m };
            if (m.Style == MapStyle.Outdoor)
            {
                var shape = new WorldShape(m, s);
                b.Shape = shape;
                var r = new GameObject(m.Name).transform;
                r.SetParent(transform, false);
                var mod = new GameObject("Models").transform;
                mod.SetParent(r, false);
                mod.localScale = new Vector3(1f, 1f, -1f);
                WorldTerrain.Build(shape, TerrainMaterial(), r);
                bool wet = false;
                for (int x = 0; x < m.W && !wet; x++)
                    for (int z = 0; z < m.H && !wet; z++)
                        wet = WorldShape.Wet(m.T[x, z]);
                if (wet) BuildWater(m, mod);
                b.Foliage = WorldFoliage.Build(shape, s, FoliageMaterials(), mod);
                WorldSites.Build(shape, SiteMaterials(), mod);
                TownSites.Build(shape, SiteMaterials(), mod);
                b.Root = r.gameObject;
            }
            else
            {
                var shape = new RoomShape(m);
                b.Shape = shape;
                b.Level = LevelBuilder.Build(m, shape, s, transform);
                b.Root = b.Level.Root;
            }
            return b;
        }

        /// <summary>A square of the shown map changed: a door swings open, or a secret wall is gone (rebuilt).</summary>
        internal void TileChanged(int x, int z)
        {
            var b = shown;
            if (b?.Level == null) return;
            var m = b.Map;
            if (b.Level.Doors.TryGetValue(z * m.W + x, out var door) && door != null)
            {
                door.Set(m.Get(x, z) == Tile.DoorOpen, false);
                return;
            }
            Kill(b.Root);
            b.Level = LevelBuilder.Build(m, (RoomShape)b.Shape, Maps.SeedOf(m.Key), transform);
            b.Root = b.Level.Root;
        }

        /// <summary>
        /// Each frame from the player: underground you carry a torch (at hand, Unity coordinates), and the wall torches
        /// nearest you burn (the raylib game lights the nearest six within ten squares).
        /// </summary>
        internal void Follow(Vector3 focus, Vector3 hand)
        {
            if (carried != null && carried.enabled) carried.transform.position = hand;
            var level = shown?.Level;
            int used = 0;
            if (level != null && level.Torches.Count > 0)
            {
                var near = new List<(float d, Vector3 p)>();
                foreach (var t in level.Torches)
                {
                    float d = (t - focus).sqrMagnitude;
                    if (d < TorchReach * TorchReach) near.Add((d, t));
                }
                near.Sort((a, b) => a.d.CompareTo(b.d));
                for (; used < Mathf.Min(TorchLights, near.Count); used++)
                {
                    var l = TorchLight(used);
                    l.transform.position = near[used].p;
                    l.enabled = true;
                }
            }
            for (int i = used; i < torchLights.Count; i++) torchLights[i].enabled = false;
        }

        Light TorchLight(int i)
        {
            while (torchLights.Count <= i)
            {
                var go = new GameObject("Wall torch");
                go.transform.SetParent(lights, false);
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(1f, 0.58f, 0.26f);
                l.intensity = 1.6f;
                l.range = 4.5f;
                l.shadows = LightShadows.None;
                var f = go.AddComponent<Flicker>();
                f.baseIntensity = l.intensity;
                f.amount = 0.2f;
                torchLights.Add(l);
            }
            return torchLights[i];
        }

        // ------------------------------------------------------------------ light, sky, fog, post-processing

        void SetUpLighting()
        {
            lights = new GameObject("Lighting").transform;
            lights.SetParent(transform, false);
            sun = null;
            foreach (var l in FindObjectsByType<Light>())
                if (l.type == LightType.Directional) { sun = l; break; }
            if (sun == null)
            {
                sun = new GameObject("Sun").AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.transform.SetParent(lights, false);
            }
            sun.transform.rotation = Quaternion.Euler(sunAngles);
            sun.color = new Color(1f, 0.94f, 0.84f);
            sun.intensity = 1.5f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.85f;
            sun.shadowNormalBias = 0.3f;
            RenderSettings.sun = sun;

            skyMaterial = Resources.Load<Material>("OgreFalls/Sky");
            if (skyMaterial == null)
            {
                skyMaterial = new Material(Shader.Find("Skybox/Procedural"));
                skyMaterial.SetFloat("_SunSize", 0.035f);
                skyMaterial.SetFloat("_AtmosphereThickness", 0.9f);
                skyMaterial.SetColor("_SkyTint", new Color(0.52f, 0.55f, 0.6f));
                skyMaterial.SetColor("_GroundColor", new Color(0.4f, 0.42f, 0.44f));
                skyMaterial.SetFloat("_Exposure", 1.25f);
            }

            // Reflections of the sky for shiny things (wet rock, snow, the ships' paint).
            skyProbe = new GameObject("Sky Reflection").AddComponent<ReflectionProbe>();
            skyProbe.transform.SetParent(lights, false);
            skyProbe.transform.position = GameSpace.ToUnity(Map.W / 2f, 20f, Map.H / 2f);
            skyProbe.mode = ReflectionProbeMode.Realtime;
            skyProbe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            skyProbe.clearFlags = ReflectionProbeClearFlags.Skybox;
            skyProbe.cullingMask = 0;
            skyProbe.size = new Vector3(4000, 4000, 4000);
            skyProbe.resolution = 128;

            volume = new GameObject("Post-processing").AddComponent<Volume>();
            volume.transform.SetParent(lights, false);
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

            // The torch you carry underground: warm, wavering, and it throws your shadow on the walls.
            carried = new GameObject("Carried torch").AddComponent<Light>();
            carried.transform.SetParent(lights, false);
            carried.type = LightType.Point;
            carried.color = new Color(1f, 0.66f, 0.36f);
            carried.intensity = 2.2f;
            carried.range = 8f;
            carried.shadows = LightShadows.Soft;
            carried.shadowNormalBias = 0.25f;
            var fl = carried.gameObject.AddComponent<Flicker>();
            fl.baseIntensity = carried.intensity;
            fl.amount = 0.12f;
            carried.enabled = false;

            var cam = Camera.main;
            if (cam != null)
            {
                cam.nearClipPlane = 0.03f;
                var data = cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = true;
                data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                data.antialiasingQuality = AntialiasingQuality.High;
            }
        }

        static Cubemap roomReflection;

        /// <summary>Sun, sky and fog outdoors; indoors a dim warm room lit by its fire and lamps; underground darkness.</summary>
        void ApplyLook(MapStyle style)
        {
            bool outdoors = style == MapStyle.Outdoor, under = style is MapStyle.Cave or MapStyle.Dungeon;
            sun.enabled = outdoors;
            skyProbe.gameObject.SetActive(outdoors);
            carried.enabled = under;
            foreach (var l in torchLights) l.enabled = false;
            var cam = Camera.main;
            if (outdoors)
            {
                RenderSettings.skybox = skyMaterial;
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = skyZenith * 1.05f;
                RenderSettings.ambientEquatorColor = Color.Lerp(skyHorizon, new Color(0.45f, 0.48f, 0.4f), 0.4f) * 0.9f;
                RenderSettings.ambientGroundColor = new Color(0.33f, 0.34f, 0.29f);
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.Exponential;
                RenderSettings.fogDensity = Current.Edge == Tile.TownWall ? fogDensity * 1.6f : fogDensity;
                RenderSettings.fogColor = skyHorizon;
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
                RenderSettings.reflectionIntensity = 1f;
                skyProbe.RenderProbe();
                if (cam != null) { cam.clearFlags = CameraClearFlags.Skybox; cam.farClipPlane = 1500f; }
            }
            else
            {
                RenderSettings.skybox = null;
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = style == MapStyle.Interior ? new Color(0.13f, 0.1f, 0.075f)
                    : style == MapStyle.Cave ? new Color(0.085f, 0.085f, 0.1f) : new Color(0.045f, 0.04f, 0.036f);
                RenderSettings.fog = under;
                RenderSettings.fogMode = FogMode.Exponential;
                RenderSettings.fogDensity = style == MapStyle.Cave ? 0.05f : 0.07f;
                RenderSettings.fogColor = Color.black;
                // Reflections of a dim room, not the sky.
                if (roomReflection == null)
                {
                    roomReflection = new Cubemap(8, TextureFormat.RGBA32, false) { name = "Room reflection" };
                    var px = new Color[64];
                    for (int f = 0; f < 6; f++)
                    {
                        var c = f == (int)CubemapFace.NegativeY ? new Color(0.06f, 0.045f, 0.03f) : new Color(0.1f, 0.075f, 0.05f);
                        for (int i = 0; i < px.Length; i++) px[i] = c;
                        roomReflection.SetPixels(px, (CubemapFace)f);
                    }
                    roomReflection.Apply();
                }
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                RenderSettings.customReflectionTexture = roomReflection;
                RenderSettings.reflectionIntensity = under ? 0.3f : 1f;
                if (cam != null)
                {
                    cam.clearFlags = CameraClearFlags.SolidColor;
                    cam.backgroundColor = Color.black;
                    cam.farClipPlane = 120f;
                }
            }
        }

        // ------------------------------------------------------------------ water

        void BuildWater(GameMap map, Transform parent)
        {
            const float Step = 0.5f;
            float x0 = -0.5f - WorldShape.Margin, z0 = -0.5f - WorldShape.Margin;
            int nx = Mathf.CeilToInt((map.W + 2 * WorldShape.Margin) / Step), nz = Mathf.CeilToInt((map.H + 2 * WorldShape.Margin) / Step);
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
            mat.SetVector("_CalmRect", new Vector4(-calmAt, -(map.H + calmAt), map.W + calmAt, calmAt));   // Unity x and z

            var go = new GameObject("Water");
            go.transform.SetParent(parent, false);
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
            sea.transform.SetParent(parent, false);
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
            System.Func<float, float, float> stoneF = (u, v) => 0.65f + 0.4f * Noise.Fbm(u * 20f, v * 20f, 8, 4, 20),
                woodF = (u, v) => 0.65f + 0.35f * Noise.Fbm(u * 3f, v * 30f, 9, 4, 3);
            var stone = Pattern("Stone", 3, stoneF);
            var wood = Pattern("Wood", 4, woodF);
            var stoneN = Bump("Stone", stoneF, 10f); var woodN = Bump("Wood", woodF, 6f);
            var m = new Material[WorldSites.Count];
            m[WorldSites.Stone] = WithBump(Lit("Stone", new Color(0.58f, 0.56f, 0.52f), 0.2f, stone), stoneN);
            m[WorldSites.Wood] = WithBump(Lit("Wood", new Color(0.45f, 0.32f, 0.2f), 0.15f, wood), woodN);
            // Rows of overlapping clay tiles, every other row shifted half a tile (4 rows and 4 tiles per unit).
            System.Func<float, float, float> tilesF = (u, v) =>
            {
                float row = v * 4f, fr = row - Mathf.Floor(row);
                float col = u * 4f + (Mathf.Floor(row) % 2f) * 0.5f, fc = col - Mathf.Floor(col);
                float edge = Mathf.Min(Mathf.Min(fc, 1f - fc) * 6f, 1f) * Mathf.Lerp(0.55f, 1f, fr);
                return (0.55f + 0.45f * edge) * (0.85f + 0.3f * Noise.Hash(Mathf.FloorToInt(col), Mathf.FloorToInt(row), 5));
            };
            var tiles = Pattern("RoofTiles", 5, tilesF);
            var plaster = Pattern("Plaster", 6, (u, v) => 0.86f + 0.14f * Noise.Fbm(u * 12f, v * 12f, 10, 4, 12));
            m[WorldSites.RoofTiles] = WithBump(Lit("Roof", new Color(0.6f, 0.27f, 0.16f), 0.25f, tiles), Bump("RoofTiles", tilesF, 8f));
            m[WorldSites.Plaster] = Lit("Plaster", new Color(0.88f, 0.83f, 0.72f), 0.08f, plaster);
            m[WorldSites.Timber] = WithBump(Lit("Timber", new Color(0.24f, 0.16f, 0.1f), 0.15f, wood), woodN);
            m[WorldSites.Glass] = Lit("Window glass", new Color(0.08f, 0.1f, 0.12f), 0.92f);
            m[WorldSites.Flame] = Lit("Flame", new Color(1f, 0.6f, 0.2f), 0f, null, new Color(6f, 2.6f, 0.6f));
            m[WorldSites.Flowers] = Lit("Flowers", new Color(0.75f, 0.2f, 0.3f), 0.1f, Pattern("Petals", 7, (u, v) => 0.5f + 0.7f * Noise.Value(u * 32f, v * 32f, 11, 32)));
            m[WorldSites.Water] = Lit("Well water", new Color(0.03f, 0.06f, 0.07f), 0.95f);
            m[WorldSites.Dark] = Lit("Darkness", new Color(0.01f, 0.01f, 0.01f), 0f);
            m[WorldSites.Lava] = Lit("Lava", new Color(0.3f, 0.06f, 0.01f), 0.6f, null, new Color(4f, 1.3f, 0.25f));
            m[WorldSites.Sail] = Lit("Sail", new Color(0.88f, 0.85f, 0.78f), 0.05f, wood);
            m[WorldSites.Moss] = WithBump(Lit("Moss", new Color(0.27f, 0.42f, 0.2f), 0.1f, stone), stoneN);
            var streaks = Pattern("FallStreaks", 8, (u, v) => 0.55f + 0.5f * Noise.Fbm(u * 24f, v * 3f, 13, 3, 3));
            m[WorldSites.FallWater] = Lit("Falling water", new Color(0.78f, 0.88f, 1f), 0.85f, streaks, new Color(0.08f, 0.12f, 0.18f));
            m[WorldSites.FallWater].SetFloat("_Cull", 0f);   // both sides of the sheet
            m[WorldSites.Pool] = Lit("Pool", new Color(0.12f, 0.3f, 0.55f), 0.9f);
            return siteMats = m;
        }

        /// <summary>A normal map from the same pattern, read as height: gives stone, wood and tiles some relief.</summary>
        static Texture2D Bump(string name, System.Func<float, float, float> f, float strength)
        {
            const int S = 256;
            var h = new float[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++) h[y * S + x] = Mathf.Clamp01(f(x / (float)S, y / (float)S));
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float hl = h[y * S + (x + S - 1) % S], hr = h[y * S + (x + 1) % S];
                    float hd = h[((y + S - 1) % S) * S + x], hu = h[((y + 1) % S) * S + x];
                    var n = new Vector3((hl - hr) * strength, (hd - hu) * strength, 1f).normalized;
                    px[y * S + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            var t = new Texture2D(S, S, TextureFormat.RGBA32, true, true) { name = name + "_N", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        static Material WithBump(Material m, Texture2D bump)
        {
            m.EnableKeyword("_NORMALMAP");
            m.SetTexture("_BumpMap", bump);
            m.SetFloat("_BumpScale", 1f);
            return m;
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
