using System.Collections.Generic;
using UnityEngine;

namespace OgreFalls.World
{
    /// <summary>
    /// The shape of an outdoor map in 3D: ground height and which ground texture shows where, at any point.
    /// One tile is one unit, and tile (x, z) covers x-0.5..x+0.5 (as in the raylib game), so game positions carry over.
    /// The tiles decide everything; the noise only adds shape. Water is at y = 0.
    /// </summary>
    sealed class WorldShape : MapShape
    {
        public const float Margin = 24f;                  // open sea drawn around the map
        public const float MinY = -4f, MaxY = 16f;

        readonly bool town;                               // a town map: open land all round, not sea
        readonly float outsideBase;
        readonly float[] outsideW;
        readonly int seed;
        readonly float[,] baseH;                          // per tile, before mountains and detail
        readonly float[,] peak;                           // per tile: 0 off the mountains, growing towards the middle of a range
        readonly float[,][] wTile;                        // per tile: ground texture weights
        readonly List<Vector2> volcanoes = new List<Vector2>();

        public WorldShape(GameMap map, int seed)
        {
            Map = map;
            this.seed = seed;
            int w = map.W, h = map.H;
            town = map.Edge == Tile.TownWall;
            // Around a town: its own ground (meadow, or snow or ash on the Isles), rising into hills. Around the world: sea.
            var ground = Tile.Grass;
            if (town)
                for (int x = 0; x < w; x++)
                    for (int z = 0; z < h; z++)
                        if (map.T[x, z] == Tile.Snow || map.T[x, z] == Tile.Ash) ground = map.T[x, z];
            outsideBase = town ? 0.3f + 0.16f * 5 + Rise(ground) : -3.5f;
            outsideW = town ? TileWeights(ground) : TileWeights(Tile.Ocean);
            var water = Distance(map, (x, z) => Wet(map.T[x, z]));
            var land = Distance(map, (x, z) => !Wet(map.T[x, z]));
            var hills = Distance(map, (x, z) => map.T[x, z] != Tile.Mountain && map.T[x, z] != Tile.Volcano);
            baseH = new float[w, h];
            peak = new float[w, h];
            wTile = new float[w, h][];
            for (int x = 0; x < w; x++)
                for (int z = 0; z < h; z++)
                {
                    var t = map.T[x, z];
                    if (Wet(t)) baseH[x, z] = Mathf.Max(-0.3f - 0.8f * (land[x, z] - 1), -3.5f);
                    else baseH[x, z] = 0.3f + 0.16f * Mathf.Min(water[x, z] - 1, 5) + Rise(t);
                    if (t == Tile.Mountain) peak[x, z] = 0.45f + 0.38f * Mathf.Min(hills[x, z] - 1, 6);   // foothills at the edge of a range
                    if (t == Tile.Volcano) { peak[x, z] = 0.6f; volcanoes.Add(new Vector2(x, z)); }
                    wTile[x, z] = TileWeights(t);
                }
        }

        public static bool Wet(Tile t) => Tiles.IsWater(t) || t == Tile.Bridge || t == Tile.Dock;

        static float Rise(Tile t)
        {
            switch (t)
            {
                case Tile.Sand: return -0.12f;
                case Tile.Swamp: return -0.06f;
                case Tile.Lava: return -0.02f;
                case Tile.Forest: case Tile.Jungle: return 0.08f;
                case Tile.Desert: return 0.15f;
                case Tile.Snow: case Tile.Tundra: case Tile.Ash: return 0.12f;
                case Tile.Mountain: case Tile.Volcano: return 0.3f;
                default: return 0.05f;
            }
        }

        static float[] TileWeights(Tile t)
        {
            var w = new float[GroundTextures.Count];
            void Set(int i, float v) => w[i] = v;
            switch (t)
            {
                case Tile.Grass: Set(GroundTextures.Grass, 1); break;
                case Tile.Forest: Set(GroundTextures.Forest, 0.8f); Set(GroundTextures.Grass, 0.2f); break;
                case Tile.Jungle: Set(GroundTextures.Forest, 0.55f); Set(GroundTextures.Grass, 0.45f); break;
                case Tile.Sand: Set(GroundTextures.Sand, 1); break;
                case Tile.Mountain: Set(GroundTextures.Rock, 0.85f); Set(GroundTextures.Dirt, 0.15f); break;
                case Tile.Road: case Tile.Bridge: case Tile.Dock: Set(GroundTextures.Dirt, 1); break;
                case Tile.Cobble: case Tile.TownGate: case Tile.TownSite: Set(GroundTextures.Dirt, 0.7f); Set(GroundTextures.Grass, 0.3f); break;
                case Tile.CaveSite: case Tile.DungeonSite: Set(GroundTextures.Dirt, 0.6f); Set(GroundTextures.Rock, 0.4f); break;
                case Tile.Swamp: Set(GroundTextures.Mud, 0.75f); Set(GroundTextures.Grass, 0.25f); break;
                case Tile.Desert: Set(GroundTextures.Desert, 1); break;
                case Tile.Tundra: Set(GroundTextures.Grass, 0.35f); Set(GroundTextures.Snow, 0.35f); Set(GroundTextures.Dirt, 0.3f); break;
                case Tile.Snow: Set(GroundTextures.Snow, 1); break;
                case Tile.Ash: case Tile.Lava: Set(GroundTextures.Ash, 1); break;
                case Tile.Volcano: Set(GroundTextures.Ash, 0.6f); Set(GroundTextures.Rock, 0.4f); break;
                case Tile.TownTree: Set(GroundTextures.Forest, 0.6f); Set(GroundTextures.Grass, 0.4f); break;
                case Tile.TownWall: case Tile.HouseWall: case Tile.HouseDoor: Set(GroundTextures.Dirt, 1); break;
                default: Set(GroundTextures.Sand, 0.6f); Set(GroundTextures.Mud, 0.4f); break;   // sea and lake beds
            }
            return w;
        }

        /// <summary>Tiles from each tile to the nearest tile where "from" holds (8 directions), at most 12.</summary>
        static int[,] Distance(GameMap m, System.Func<int, int, bool> from)
        {
            var d = new int[m.W, m.H];
            var q = new Queue<(int, int)>();
            for (int x = 0; x < m.W; x++)
                for (int z = 0; z < m.H; z++)
                {
                    if (from(x, z)) { d[x, z] = 0; q.Enqueue((x, z)); }
                    else d[x, z] = 12;
                }
            while (q.Count > 0)
            {
                var (x, z) = q.Dequeue();
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, nz = z + dz;
                        if (!m.In(nx, nz) || d[nx, nz] <= d[x, z] + 1) continue;
                        d[nx, nz] = d[x, z] + 1;
                        q.Enqueue((nx, nz));
                    }
            }
            return d;
        }

        float BaseAt(int x, int z) => Map.In(x, z) ? baseH[x, z] : outsideBase;
        float PeakAt(int x, int z) => Map.In(x, z) ? peak[x, z] : 0f;

        static float Smooth(float t) => t * t * (3f - 2f * t);

        float Interp(System.Func<int, int, float> f, float x, float z)
        {
            int x0 = Mathf.FloorToInt(x), z0 = Mathf.FloorToInt(z);
            float fx = Smooth(x - x0), fz = Smooth(z - z0);
            return Mathf.Lerp(Mathf.Lerp(f(x0, z0), f(x0 + 1, z0), fx), Mathf.Lerp(f(x0, z0 + 1), f(x0 + 1, z0 + 1), fx), fz);
        }

        /// <summary>Ground height at a point (world units; tile centres are at whole numbers).</summary>
        public float HeightAt(float x, float z)
        {
            // Wobble the tile grid a little so coasts and edges aren't square.
            float wx = x + (Noise.Fbm(x * 0.35f, z * 0.35f, seed + 11, 3) - 0.5f) * 0.6f;
            float wz = z + (Noise.Fbm(x * 0.35f + 40, z * 0.35f, seed + 12, 3) - 0.5f) * 0.6f;
            float h = Interp(BaseAt, wx, wz);

            float m = Interp(PeakAt, wx, wz);
            if (m > 0.01f)
            {
                float ridge = Noise.Ridged(x * 0.16f, z * 0.16f, seed + 21, 5);
                float rough = Noise.Fbm(x * 0.8f, z * 0.8f, seed + 22, 3);
                h += Mathf.Pow(m, 1.3f) * (1.4f + 4.6f * ridge) + m * (rough - 0.5f) * 0.6f;
            }
            foreach (var v in volcanoes)
            {
                float d = Vector2.Distance(new Vector2(x, z), v);
                if (d > 4.5f) continue;
                float cone = 9.5f * Mathf.Pow(1f - d / 4.5f, 1.35f) + (Noise.Fbm(x * 1.3f, z * 1.3f, seed + 31, 3) - 0.5f) * 0.5f;
                if (d < 0.9f) cone -= (0.9f - d) * 2.4f;   // the crater
                h = Mathf.Max(h, cone);
            }

            if (town)
            {
                // Past the town wall the land rolls up into wooded hills.
                float d = Mathf.Max(Mathf.Max(-0.5f - x, x - (Map.W - 0.5f)), Mathf.Max(-0.5f - z, z - (Map.H - 0.5f)));
                if (d > 0f) h += Smooth(Mathf.Clamp01((d - 3f) / 16f)) * (1f + 5f * Noise.Fbm(x * 0.07f, z * 0.07f, seed + 61, 4));
            }

            float landness = Mathf.Clamp01((h + 0.1f) / 0.3f);
            h += (Noise.Fbm(x * 0.7f, z * 0.7f, seed + 41, 4) - 0.5f) * 0.14f * landness;

            // Land tiles stay dry: the shore is drawn just past their edge.
            int tx = Mathf.RoundToInt(x), tz = Mathf.RoundToInt(z);
            if (Map.In(tx, tz) && !Wet(Map.T[tx, tz])) h = Mathf.Max(h, 0.08f);
            return Mathf.Clamp(h, MinY + 0.01f, MaxY - 0.01f);
        }

        /// <summary>Where feet stand at a point: the ground, or the planks on a bridge or dock (WorldSites.Deck).</summary>
        public override float WalkHeight(float x, float z)
        {
            float h = HeightAt(x, z);
            var t = Map.Get(Mathf.RoundToInt(x), Mathf.RoundToInt(z));
            if (t == Tile.Bridge) return Mathf.Max(h, 0.24f);
            if (t == Tile.Dock) return Mathf.Max(h, 0.18f);
            return Mathf.Max(h, 0f);
        }

        /// <summary>The town wall and the houses (TownSites) stand up from the ground; out in the world nothing does.</summary>
        public override float SolidTop(float x, float z)
        {
            if (!town) return float.MinValue;
            int tx = Mathf.RoundToInt(x), tz = Mathf.RoundToInt(z);
            switch (Map.Get(tx, tz))
            {
                case Tile.TownWall: return HeightAt(tx, tz) + TownSites.WallHeight;
                case Tile.HouseWall: case Tile.HouseDoor: return HeightAt(tx, tz) + TownSites.HouseTop;
                default: return float.MinValue;
            }
        }

        /// <summary>The height a town is built at: its ground before the bumps (houses and walls stand on it).</summary>
        public float TownFloor => outsideBase;

        /// <summary>Ground texture weights at a point, before slope and height (filled into w).</summary>
        public void WeightsAt(float x, float z, float[] w)
        {
            float wx = x + (Noise.Fbm(x * 0.5f, z * 0.5f, seed + 51, 3) - 0.5f) * 0.9f;
            float wz = z + (Noise.Fbm(x * 0.5f + 70, z * 0.5f, seed + 52, 3) - 0.5f) * 0.9f;
            int x0 = Mathf.FloorToInt(wx), z0 = Mathf.FloorToInt(wz);
            float fx = Smooth(wx - x0), fz = Smooth(wz - z0);
            System.Array.Clear(w, 0, w.Length);
            Add(w, x0, z0, (1 - fx) * (1 - fz));
            Add(w, x0 + 1, z0, fx * (1 - fz));
            Add(w, x0, z0 + 1, (1 - fx) * fz);
            Add(w, x0 + 1, z0 + 1, fx * fz);
        }

        void Add(float[] w, int x, int z, float k)
        {
            if (k <= 0) return;
            if (!Map.In(x, z)) { for (int i = 0; i < w.Length; i++) w[i] += outsideW[i] * k; return; }
            var t = wTile[x, z];
            for (int i = 0; i < t.Length; i++) w[i] += t[i] * k;
        }
    }
}
