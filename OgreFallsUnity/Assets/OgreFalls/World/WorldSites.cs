using UnityEngine;
using UnityEngine.Rendering;

namespace OgreFalls.World
{
    /// <summary>
    /// The landmarks on the outdoor map, as in the raylib game: each town, cave and dungeon is a small model on its one
    /// tile (you walk onto it to go in). Also bridges and docks over the water, ships at the ports, and glowing lava.
    /// </summary>
    static class WorldSites
    {
        public const int Stone = 0, Wood = 1, RoofTiles = 2, Plaster = 3, Dark = 4, Lava = 5, Sail = 6,
            Timber = 7, Glass = 8, Flame = 9, Flowers = 10, Water = 11, Moss = 12, FallWater = 13, Pool = 14, Count = 15;

        /// <summary>The whole village model, scaled up so it can be seen from a way off.</summary>
        public const float TownScale = 3f;
        /// <summary>
        /// How far from a town's tile the trees and bushes are cleared: the palisade's radius, plus 8 tiles of open ground
        /// (a tile is about 2 m, going by the player's eye height, so that's about 50 feet) beyond it.
        /// </summary>
        public const float TownClearing = 0.47f * TownScale + 8f;

        public static void Build(WorldShape shape, Material[] mats, Transform parent)
        {
            var map = shape.Map;
            var b = new MeshBuilder(Count);
            for (int z = 0; z < map.H; z++)
                for (int x = 0; x < map.W; x++)
                {
                    switch (map.T[x, z])
                    {
                        case Tile.Bridge: Deck(b, map, x, z, true); break;
                        case Tile.Dock: Deck(b, map, x, z, false); break;
                        case Tile.Lava: LavaPool(b, shape, x, z); break;
                    }
                }
            foreach (var p in map.Places)
            {
                var g = Ground(shape, p.X, p.Z);
                int seed = p.Index * 97 + 13;
                switch (p.Kind)
                {
                    case PlaceKind.Town: Town(b, g, seed); break;
                    case PlaceKind.Cave: Cave(b, g, seed); break;
                    default:
                        if (p.IsFinal) { float yaw = FacingYaw(map, p.X, p.Z); Falls(b, g, seed, yaw); FallsSheet(g, yaw, mats[FallWater], parent); }
                        else Tower(b, g, seed, false);
                        break;
                }
                if (p.IsPort && map.In(p.ShipX, p.ShipZ)) Ship(b, new Vector3(p.ShipX, 0f, p.ShipZ), seed);
            }
            for (int z = 0; z < map.H; z++)
                for (int x = 0; x < map.W; x++)
                    if (map.T[x, z] == Tile.Volcano && map.Get(x + 1, z) != Tile.Volcano && map.Get(x, z + 1) != Tile.Volcano)
                        b.Blob(Lava, new Vector3(x, shape.HeightAt(x, z) + 0.05f, z), new Vector3(0.7f, 0.08f, 0.7f), 0.2f, x + z, 2);

            var go = new GameObject("Sites");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = b.ToMesh("Sites");
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats;
            r.shadowCastingMode = ShadowCastingMode.On;
            go.isStatic = true;
        }

        static Vector3 Ground(WorldShape s, float x, float z)
        {
            // The lowest of a few points, so a model doesn't float on a slope.
            float y = Mathf.Min(s.HeightAt(x, z), Mathf.Min(Mathf.Min(s.HeightAt(x - 0.4f, z), s.HeightAt(x + 0.4f, z)), Mathf.Min(s.HeightAt(x, z - 0.4f), s.HeightAt(x, z + 0.4f))));
            return new Vector3(x, Mathf.Max(y, 0.05f), z);
        }

        /// <summary>A walled village: a log palisade with a gate, cottages and a chapel with a spire.</summary>
        static void Town(MeshBuilder b, Vector3 g, int seed)
        {
            const int Posts = 26;
            const float S = TownScale;
            float r = 0.47f * S;
            for (int i = 0; i < Posts; i++)
            {
                if (i == 0 || i == Posts - 1) continue;   // the gate, facing south
                float a = -Mathf.PI / 2 + i / (float)Posts * Mathf.PI * 2f;
                var p = g + new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                float h = (0.2f + Noise.Hash(seed, i, 1) * 0.03f) * S;
                b.Tube(Wood, p + Vector3.down * 0.05f, p + Vector3.up * h, 0.028f * S, 0.02f * S, 5, 0f, seed + i);
            }
            var houses = new[] { new Vector3(-0.18f, 0, 0.14f), new Vector3(0.2f, 0, 0.12f), new Vector3(-0.2f, 0, -0.14f), new Vector3(0.12f, 0, -0.2f) };
            for (int i = 0; i < houses.Length; i++)
            {
                float yaw = (Noise.Hash(seed, i, 2) - 0.5f) * 40f + (i % 2) * 90f;
                var c = g + houses[i] * S;
                float w = (0.16f + Noise.Hash(seed, i, 3) * 0.05f) * S, d = 0.11f * S, hgt = 0.1f * S;
                b.Box(Plaster, c + Vector3.up * (hgt * 0.5f - 0.02f), new Vector3(w, hgt + 0.04f, d), yaw);
                b.Roof(RoofTiles, c + Vector3.up * (hgt - 0.02f), w, d, 0.08f * S, yaw);
            }
            // The chapel.
            var ch = g + new Vector3(0.02f, 0, 0.02f) * S;
            b.Box(Stone, ch + Vector3.up * 0.08f * S, new Vector3(0.12f, 0.2f, 0.12f) * S);
            b.Box(Stone, ch + Vector3.up * 0.24f * S, new Vector3(0.07f, 0.14f, 0.07f) * S);
            b.Cone(RoofTiles, ch + Vector3.up * 0.31f * S, 0.06f * S, 0.16f * S, 4, seed);
        }

        /// <summary>A rocky mound with a dark mouth facing south.</summary>
        static void Cave(MeshBuilder b, Vector3 g, int seed)
        {
            b.Blob(Stone, g + new Vector3(0, 0.08f, 0.08f), new Vector3(0.5f, 0.42f, 0.42f), 0.3f, seed, 3, true);
            b.Blob(Stone, g + new Vector3(-0.28f, 0.02f, -0.05f), new Vector3(0.18f, 0.15f, 0.16f), 0.35f, seed + 1, 2, true);
            b.Blob(Stone, g + new Vector3(0.3f, 0.02f, -0.02f), new Vector3(0.16f, 0.13f, 0.15f), 0.35f, seed + 2, 2, true);
            b.Blob(Dark, g + new Vector3(0, 0.1f, -0.27f), new Vector3(0.16f, 0.17f, 0.08f), 0.1f, seed + 3, 2);
        }

        /// <summary>A ruined stone keep for dungeons; the last one (the Ogre King's) is taller and darker.</summary>
        /// <summary>Which way a place opens onto walkable ground, as a yaw (0 faces +z).</summary>
        static float FacingYaw(GameMap map, int x, int z)
        {
            int k = GameMaps.OpenDir(map, x, z);
            return Mathf.Atan2(Dirs.DX[k], Dirs.DZ[k]) * Mathf.Rad2Deg;
        }

        // Ogre Falls (Sites3D.FallsVoxels): a tall mossy cliff with a channel cut in its top, the river pouring off the
        // lip down its face into a rocky pool, on the side that opens onto the land.
        const float FallsTop = 1.26f, FallsHalf = 0.17f, FS = 1.7f;   // FS: the whole thing, scaled up to stand among the trees

        static void Falls(MeshBuilder b, Vector3 g, int seed, float yaw)
        {
            var rot = Quaternion.Euler(0f, yaw, 0f);
            Vector3 At(float x, float y, float z) => g + rot * (FS * new Vector3(x, y, z));
            // The cliff: columns of rock behind the falls, stepping down at the shoulders, mossy on top.
            for (int i = 0; i < 9; i++)
            {
                float x = -0.52f + i * 0.13f;
                bool channel = Mathf.Abs(x) < FallsHalf;
                float h = channel ? FallsTop : FallsTop + 0.06f + Noise.Hash(seed, i, 21) * 0.24f;
                if (Mathf.Abs(x) > 0.42f) h -= 0.34f;
                float depth = 0.5f + Noise.Hash(seed, i, 22) * 0.12f;
                b.Box(Stone, At(x, h / 2f - 0.05f, -depth / 2f - 0.02f), FS * new Vector3(0.14f, h + 0.1f, depth), yaw);
                if (!channel) b.Box(Moss, At(x, h + 0.02f, -depth / 2f - 0.02f), FS * new Vector3(0.15f, 0.05f, depth + 0.01f), yaw);
                else b.Box(Pool, At(x, h + 0.01f, -depth / 2f), FS * new Vector3(0.14f, 0.03f, depth), yaw);   // the river, running to the edge
                for (int j = 0; j < 3; j++)   // rough faces
                    b.Blob(Stone, At(x + (Noise.Hash(seed, i, 30 + j) - 0.5f) * 0.08f, 0.15f + j * h * 0.3f, 0.005f), FS * Vector3.one * (0.05f + Noise.Hash(seed, i, 40 + j) * 0.04f), 0.35f, seed + i * 7 + j, 1);
            }
            // The pool and its rocky rim, and foam where the water lands.
            b.Blob(Pool, At(0f, 0.035f, 0.26f), FS * new Vector3(0.36f, 0.02f, 0.3f), 0.05f, seed + 3, 2, true);
            for (int i = 0; i < 11; i++)
            {
                float a = Mathf.PI * (0.05f + 0.9f * i / 10f);
                b.Blob(Stone, At(Mathf.Cos(a) * 0.42f, 0.04f, 0.26f + Mathf.Sin(a) * 0.34f), FS * Vector3.one * (0.05f + Noise.Hash(seed, i, 50) * 0.05f), 0.35f, seed + 60 + i, 1, true);
            }
            for (int i = 0; i < 6; i++)
                b.Blob(Plaster, At((i - 2.5f) * 0.06f, 0.06f, 0.1f + Noise.Hash(seed, i, 70) * 0.05f), FS * new Vector3(0.05f, 0.03f, 0.04f), 0.4f, seed + 80 + i, 1, true);
        }

        /// <summary>The falling water: a sheet that bows out over the lip and drops into the pool, its streaks flowing down.</summary>
        static void FallsSheet(Vector3 g, float yaw, Material mat, Transform parent)
        {
            var rot = Quaternion.Euler(0f, yaw, 0f);
            const int Rows = 14;
            var verts = new System.Collections.Generic.List<Vector3>();
            var uvs = new System.Collections.Generic.List<Vector2>();
            var tris = new System.Collections.Generic.List<int>();
            float v = 0f;
            Vector3 last = Vector3.zero;
            for (int r = 0; r <= Rows; r++)
            {
                float t = r / (float)Rows;
                // Out over the lip, then falling ever more steeply: a curve like a real fall's.
                float y = FallsTop + 0.02f - t * (FallsTop - 0.03f);
                float z = 0.03f + 0.11f * Mathf.Sqrt(t) - 0.03f * t;
                float spread = FallsHalf * (1f + 0.25f * t);
                var mid = new Vector3(0f, y, z);
                if (r > 0) v += Vector3.Distance(mid, last) * 2.2f;
                last = mid;
                verts.Add(g + rot * (FS * new Vector3(-spread, y, z))); uvs.Add(new Vector2(0f, v));
                verts.Add(g + rot * (FS * new Vector3(spread, y, z))); uvs.Add(new Vector2(1f, v));
                if (r > 0)
                {
                    int i = r * 2;
                    tris.AddRange(new[] { i - 2, i, i - 1, i - 1, i, i + 1 });       // front
                }
            }
            var mesh = new Mesh { name = "Ogre Falls water" };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var go = new GameObject("Ogre Falls water");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            go.AddComponent<FallsFlow>().Mat = mat;
        }

        static void Tower(MeshBuilder b, Vector3 g, int seed, bool final)
        {
            float h = final ? 0.95f : 0.65f, r = 0.2f;
            const int Sides = 10;
            b.Tube(Stone, g + Vector3.down * 0.05f, g + Vector3.up * h, r * 1.1f, r, Sides, 0f, seed);
            b.Box(Stone, g + Vector3.up * h, new Vector3(r * 1.9f, 0.02f, r * 1.9f));
            for (int i = 0; i < Sides; i += 2)
            {
                float a = i / (float)Sides * Mathf.PI * 2f;
                b.Box(Stone, g + new Vector3(Mathf.Cos(a) * r, h + 0.05f, Mathf.Sin(a) * r), new Vector3(0.06f, 0.08f, 0.06f), -a * Mathf.Rad2Deg);
            }
            b.Box(Dark, g + new Vector3(0, 0.09f, -r * 0.98f), new Vector3(0.09f, 0.16f, 0.03f));
            // Rubble around the foot.
            for (int i = 0; i < 4; i++)
            {
                float a = Noise.Hash(seed, i, 7) * Mathf.PI * 2f;
                b.Blob(Stone, g + new Vector3(Mathf.Cos(a) * 0.34f, 0.02f, Mathf.Sin(a) * 0.34f), Vector3.one * (0.05f + Noise.Hash(seed, i, 8) * 0.05f), 0.3f, seed + i, 1, true);
            }
        }

        static void Ship(MeshBuilder b, Vector3 p, int seed)
        {
            var hull = p + Vector3.up * 0.06f;
            b.Box(Wood, hull, new Vector3(0.36f, 0.14f, 0.9f));
            b.Box(Wood, hull + new Vector3(0, 0.02f, 0.5f), new Vector3(0.22f, 0.12f, 0.16f));
            b.Box(Wood, hull + new Vector3(0, 0.1f, -0.36f), new Vector3(0.34f, 0.1f, 0.18f));
            b.Tube(Wood, hull, hull + Vector3.up * 1.1f, 0.025f, 0.018f, 6, 0f, seed);
            b.Box(Sail, hull + new Vector3(0, 0.62f, 0.02f), new Vector3(0.5f, 0.5f, 0.015f));
        }

        static void Deck(MeshBuilder b, GameMap map, int x, int z, bool bridge)
        {
            // Planks run across the way the deck goes (a bridge spans its water; a dock juts out from land).
            bool alongX = map.Get(x - 1, z) is var w && (w == Tile.Bridge || w == Tile.Dock || !WorldShape.Wet(w)) &&
                          map.Get(x + 1, z) is var e && (e == Tile.Bridge || e == Tile.Dock || !WorldShape.Wet(e));
            float y = bridge ? 0.22f : 0.16f;
            for (int i = 0; i < 5; i++)
            {
                float o = -0.4f + i * 0.2f;
                var c = new Vector3(x + (alongX ? o : 0), y, z + (alongX ? 0 : o));
                b.Box(Wood, c, alongX ? new Vector3(0.18f, 0.04f, 0.9f) : new Vector3(0.9f, 0.04f, 0.18f));
            }
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    b.Tube(Wood, new Vector3(x + sx * 0.38f, -0.8f, z + sz * 0.38f), new Vector3(x + sx * 0.38f, y + (bridge ? 0.25f : 0.05f), z + sz * 0.38f), 0.04f, 0.035f, 5, 0f, x * 7 + z + sx + sz * 3);
            if (bridge)
                for (int s = -1; s <= 1; s += 2)
                {
                    var off = alongX ? new Vector3(0, 0, s * 0.4f) : new Vector3(s * 0.4f, 0, 0);
                    b.Box(Wood, new Vector3(x, y + 0.24f, z) + off, alongX ? new Vector3(1f, 0.04f, 0.04f) : new Vector3(0.04f, 0.04f, 1f));
                }
        }

        static void LavaPool(MeshBuilder b, WorldShape s, int x, int z)
        {
            float y = s.HeightAt(x, z) + 0.03f;
            b.Blob(Lava, new Vector3(x, y, z), new Vector3(0.55f, 0.04f, 0.55f), 0.25f, x * 11 + z, 2);
        }
    }
}
