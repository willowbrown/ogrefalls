using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OgreFalls.World
{
    /// <summary>
    /// Trees, bushes and boulders on the outdoor map, modelled in code and merged into 16-tile chunks (one draw per
    /// material per chunk). Forest tiles get a few trees each, the cold north gets conifers, jungle gets tall giants,
    /// the ash lands get dead trees; open grass gets the odd tree and bush.
    /// </summary>
    static class WorldFoliage
    {
        public const int Bark = 0, Leaves = 1, LeavesDark = 2, Needles = 3, Rock = 4, JungleLeaves = 5, Count = 6;
        const int Chunk = 16;

        /// <summary>Builds the foliage; returns the chunks, which can leave tiles out (key z * W + x; see FoliageChunk).</summary>
        public static List<FoliageChunk> Build(WorldShape shape, int seed, Material[] mats, Transform parent)
        {
            var map = shape.Map;
            current = shape;
            var chunks = new List<FoliageChunk>();
            var root = new GameObject("Foliage").transform;
            root.SetParent(parent, false);
            // A town also gets woods on the hills around it, out to the edge of the land drawn.
            bool town = map.Edge == Tile.TownWall;
            townGround = Tile.Grass;
            if (town)
                for (int x = 0; x < map.W; x++)
                    for (int z = 0; z < map.H; z++)
                        if (map.T[x, z] == Tile.Snow || map.T[x, z] == Tile.Ash) townGround = map.T[x, z];
            int lo = town ? -(int)WorldShape.Margin : 0;
            for (int cz = lo; cz < map.H - lo; cz += Chunk)
                for (int cx = lo; cx < map.W - lo; cx += Chunk)
                {
                    var b = new MeshBuilder(Count);
                    for (int z = cz; z < Mathf.Min(cz + Chunk, map.H - lo); z++)
                        for (int x = cx; x < Mathf.Min(cx + Chunk, map.W - lo); x++)
                        {
                            b.BeginGroup(map.In(x, z) ? z * map.W + x : -1);
                            if (town) PlantTown(b, shape, x, z, seed);
                            else Plant(b, shape, x, z, seed);
                            b.EndGroup();
                        }
                    if (b.Empty) continue;
                    var go = new GameObject($"Foliage {cx},{cz}");
                    go.transform.SetParent(root, false);
                    var mesh = b.ToMesh(go.name);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterials = mats;
                    r.shadowCastingMode = ShadowCastingMode.On;
                    var chunk = go.AddComponent<FoliageChunk>();
                    chunk.Init(mesh, b.Indices(), b.Groups);
                    chunks.Add(chunk);
                }
            return chunks;
        }

        static float R(int x, int z, int i, int seed) => Noise.Hash(x * 7 + i, z * 13 + i * 3, seed);

        static Tile townGround;

        /// <summary>
        /// In a town: a tree on each tree tile, bushes along the inside of the wall, and outside it woods that thicken up
        /// the hills (conifers around a snowy town, dead trees around one on the ash).
        /// </summary>
        static void PlantTown(MeshBuilder b, WorldShape shape, int x, int z, int seed)
        {
            var map = shape.Map;
            int s = seed + 2000;
            void Tree(Vector3 p, float scale, int k)
            {
                if (townGround == Tile.Snow) Conifer(b, p, scale, k);
                else if (townGround == Tile.Ash) DeadTree(b, p, scale, k, true);
                else if (R(x, z, 30, s) < 0.3f) Conifer(b, p, scale, k);
                else Broadleaf(b, p, scale, k, R(x, z, 31, s) > 0.5f);
            }
            if (map.In(x, z))
            {
                var t = map.T[x, z];
                if (t == Tile.TownTree)
                {
                    // TownGen says oak or pine.
                    var prop = map.Props.Find(p => Mathf.RoundToInt(p.X) == x && Mathf.RoundToInt(p.Z) == z);
                    var at = Spot(shape, x, z, 1, s, 0.12f);
                    float scale = 0.8f + R(x, z, 2, s) * 0.3f;
                    if (townGround == Tile.Grass && prop != null) { if (prop.Sprite == "pine") Conifer(b, at, scale, x * 31 + z * 17); else Broadleaf(b, at, scale, x * 31 + z * 17, R(x, z, 31, s) > 0.5f); }
                    else Tree(at, scale, x * 31 + z * 17);
                }
                else if (t == townGround && townGround != Tile.Ash && Near(map, x, z, Tile.TownWall) && R(x, z, 3, s) > 0.6f)
                    Bush(b, Spot(shape, x, z, 4, s, 0.3f), x * 5 + z * 3);
                return;
            }
            float d = Mathf.Max(Mathf.Max(-x, x - (map.W - 1)), Mathf.Max(-z, z - (map.H - 1)));
            if (d < 3f) return;
            float dense = Mathf.Clamp01((d - 3f) / 5f) * (0.45f + 0.6f * Noise.Fbm(x * 0.15f, z * 0.15f, s, 3));
            for (int i = 0; i < 2; i++)
                if (R(x, z, i, s) < dense * (i == 0 ? 0.9f : 0.5f))
                    Tree(Spot(shape, x, z, i, s, 0.4f), 0.8f + R(x, z, i + 20, s) * 0.5f, x * 31 + z * 17 + i);
            if (R(x, z, 9, s) < dense * 0.3f) Bush(b, Spot(shape, x, z, 9, s, 0.45f), x * 5 + z * 3);
        }

        static void Plant(MeshBuilder b, WorldShape shape, int x, int z, int seed)
        {
            var map = shape.Map;
            var t = map.T[x, z];
            // The woods are cleared away from each town on the map, so it stands in the open.
            foreach (var p in map.Places)
                if (p.Kind == PlaceKind.Town && (x - p.X) * (x - p.X) + (z - p.Z) * (z - p.Z) <= WorldSites.TownClearing * WorldSites.TownClearing) return;
            bool cold = WorldGen.Coldness(x, z, seed) > 0.12f || Near(map, x, z, Tile.Snow) || Near(map, x, z, Tile.Tundra);
            int s = seed + 1000;

            switch (t)
            {
                case Tile.Forest:
                {
                    int n = 1 + (int)(R(x, z, 0, s) * 2.2f);
                    for (int i = 0; i < n; i++)
                    {
                        var p = Spot(shape, x, z, i, s, 0.42f);
                        if (cold) Conifer(b, p, 0.85f + R(x, z, i + 20, s) * 0.5f, x * 31 + z * 17 + i);
                        else Broadleaf(b, p, 0.8f + R(x, z, i + 20, s) * 0.5f, x * 31 + z * 17 + i, R(x, z, i + 40, s) > 0.5f);
                    }
                    if (R(x, z, 9, s) > 0.75f) Bush(b, Spot(shape, x, z, 9, s, 0.45f), x * 5 + z * 3);
                    break;
                }
                case Tile.Jungle:
                {
                    int n = 1 + (int)(R(x, z, 0, s) * 2.2f);
                    for (int i = 0; i < n; i++) JungleTree(b, Spot(shape, x, z, i, s, 0.4f), 0.9f + R(x, z, i + 20, s) * 0.5f, x * 29 + z * 11 + i);
                    for (int i = 0; i < 2; i++) if (R(x, z, 10 + i, s) > 0.4f) Bush(b, Spot(shape, x, z, 10 + i, s, 0.45f), x * 5 + z * 3 + i);
                    break;
                }
                case Tile.Grass:
                    if (R(x, z, 0, s) > 0.93f)
                    {
                        if (cold) Conifer(b, Spot(shape, x, z, 1, s, 0.3f), 0.8f + R(x, z, 2, s) * 0.4f, x * 31 + z * 17);
                        else Broadleaf(b, Spot(shape, x, z, 1, s, 0.3f), 0.9f + R(x, z, 2, s) * 0.5f, x * 31 + z * 17, true);
                    }
                    else if (R(x, z, 3, s) > 0.9f) Bush(b, Spot(shape, x, z, 4, s, 0.4f), x * 5 + z * 3);
                    if (R(x, z, 5, s) > 0.96f) Boulder(b, Spot(shape, x, z, 6, s, 0.4f), 0.2f + R(x, z, 7, s) * 0.25f, x * 3 + z * 7);
                    break;
                case Tile.Tundra:
                case Tile.Snow:
                    if (R(x, z, 0, s) > (t == Tile.Snow ? 0.94f : 0.82f)) Conifer(b, Spot(shape, x, z, 1, s, 0.35f), 0.7f + R(x, z, 2, s) * 0.4f, x * 31 + z * 17);
                    if (R(x, z, 5, s) > 0.9f) Boulder(b, Spot(shape, x, z, 6, s, 0.4f), 0.2f + R(x, z, 7, s) * 0.3f, x * 3 + z * 7);
                    break;
                case Tile.Swamp:
                    if (R(x, z, 0, s) > 0.75f) DeadTree(b, Spot(shape, x, z, 1, s, 0.35f), 0.8f, x * 31 + z * 17, false);
                    if (R(x, z, 3, s) > 0.7f) Bush(b, Spot(shape, x, z, 4, s, 0.4f), x * 5 + z * 3);
                    break;
                case Tile.Ash:
                    if (R(x, z, 0, s) > 0.82f) DeadTree(b, Spot(shape, x, z, 1, s, 0.35f), 0.9f, x * 31 + z * 17, true);
                    if (R(x, z, 5, s) > 0.85f) Boulder(b, Spot(shape, x, z, 6, s, 0.4f), 0.25f + R(x, z, 7, s) * 0.3f, x * 3 + z * 7);
                    break;
                case Tile.Desert:
                case Tile.Sand:
                    if (R(x, z, 5, s) > 0.94f) Boulder(b, Spot(shape, x, z, 6, s, 0.4f), 0.2f + R(x, z, 7, s) * 0.3f, x * 3 + z * 7);
                    break;

            }
            // Boulders along the foot of the mountains.
            if (t != Tile.Mountain && !WorldShape.Wet(t) && Near(map, x, z, Tile.Mountain) && R(x, z, 12, s) > 0.7f)
                Boulder(b, Spot(shape, x, z, 12, s, 0.45f), 0.25f + R(x, z, 13, s) * 0.35f, x * 3 + z * 7 + 99);
        }

        static bool Near(GameMap m, int x, int z, Tile t)
        {
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    if (m.Get(x + dx, z + dz) == t) return true;
            return false;
        }

        static Vector3 Spot(WorldShape shape, int x, int z, int i, int seed, float spread)
        {
            float px = x + (R(x, z, i + 100, seed) - 0.5f) * 2f * spread;
            float pz = z + (R(x, z, i + 200, seed) - 0.5f) * 2f * spread;
            return new Vector3(px, shape.HeightAt(px, pz) - 0.04f, pz);
        }

        static void Broadleaf(MeshBuilder b, Vector3 p, float scale, int seed, bool dark)
        {
            float h = 3.1f * scale, r = 0.1f * scale;
            var top = p + Vector3.up * h;
            b.Tube(Bark, p + Vector3.down * 0.1f, top, r, r * 0.45f, 7, 0.06f, seed);
            // Two or three branches.
            for (int i = 0; i < 3; i++)
            {
                float ang = (seed * 0.7f + i * 2.1f);
                var from = p + Vector3.up * h * (0.62f + i * 0.1f);
                var to = from + new Vector3(Mathf.Cos(ang), 0.9f, Mathf.Sin(ang)) * 0.6f * scale;
                b.Tube(Bark, from, to, r * 0.45f, r * 0.15f, 5, 0.1f, seed + i);
            }
            int leaf = dark ? LeavesDark : Leaves;
            b.Blob(leaf, top + Vector3.up * 0.1f * scale, new Vector3(0.9f, 0.75f, 0.9f) * scale, 0.35f, seed, skyward: 0.9f);
            for (int i = 0; i < 3; i++)
            {
                float ang = seed * 0.7f + i * 2.1f;
                var c = top + new Vector3(Mathf.Cos(ang) * 0.6f, -0.2f + Noise.Hash(seed, i, 1) * 0.35f, Mathf.Sin(ang) * 0.6f) * scale;
                b.Blob(leaf, c, new Vector3(0.6f, 0.48f, 0.6f) * scale, 0.4f, seed + i * 13, 2, skyward: 0.9f);
            }
        }

        static void Conifer(MeshBuilder b, Vector3 p, float scale, int seed)
        {
            float h = 3.6f * scale;
            b.Tube(Bark, p + Vector3.down * 0.1f, p + Vector3.up * h * 0.95f, 0.1f * scale, 0.03f * scale, 6, 0.02f, seed);
            const int Tiers = 5;
            for (int i = 0; i < Tiers; i++)
            {
                float t = i / (float)(Tiers - 1);
                float y = Mathf.Lerp(0.55f, h * 0.8f, t);
                float rad = Mathf.Lerp(0.95f, 0.3f, t) * scale;
                b.Cone(Needles, p + Vector3.up * y, rad, Mathf.Lerp(1.3f, 0.9f, t) * scale, 11, seed + i * 7);
            }
        }

        static void JungleTree(MeshBuilder b, Vector3 p, float scale, int seed)
        {
            float h = 4.4f * scale;
            // Buttress roots.
            for (int i = 0; i < 4; i++)
            {
                float ang = seed * 0.3f + i * Mathf.PI / 2f;
                var foot = p + new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang)) * 0.4f * scale + Vector3.down * 0.1f;
                b.Tube(Bark, foot, p + Vector3.up * 0.9f * scale, 0.06f * scale, 0.1f * scale, 5, 0.15f, seed + i);
            }
            var top = p + Vector3.up * h;
            b.Tube(Bark, p, top, 0.17f * scale, 0.08f * scale, 8, 0.05f, seed);
            b.Blob(JungleLeaves, top + Vector3.up * 0.1f, new Vector3(1.6f, 0.55f, 1.6f) * scale, 0.35f, seed, 3, true, skyward: 0.9f);
            for (int i = 0; i < 4; i++)
            {
                float ang = seed * 0.5f + i * 1.6f;
                var c = top + new Vector3(Mathf.Cos(ang) * 1.1f, -0.15f, Mathf.Sin(ang) * 1.1f) * scale;
                b.Blob(i % 2 == 0 ? JungleLeaves : Leaves, c, new Vector3(0.9f, 0.4f, 0.9f) * scale, 0.4f, seed + i * 19, 2, true, skyward: 0.9f);
            }
        }

        static void DeadTree(MeshBuilder b, Vector3 p, float scale, int seed, bool charred)
        {
            float h = 2.2f * scale;
            var top = p + Vector3.up * h;
            b.Tube(Bark, p + Vector3.down * 0.1f, top, 0.1f * scale, 0.03f * scale, 6, 0.12f, seed);
            for (int i = 0; i < 4; i++)
            {
                float ang = seed * 0.9f + i * 1.7f;
                var from = p + Vector3.up * h * (0.45f + i * 0.12f);
                var to = from + new Vector3(Mathf.Cos(ang), 0.7f + Noise.Hash(seed, i, 2) * 0.6f, Mathf.Sin(ang)) * (charred ? 0.6f : 0.8f) * scale;
                b.Tube(Bark, from, to, 0.04f * scale, 0.01f * scale, 4, 0.2f, seed + i);
            }
        }

        static void Bush(MeshBuilder b, Vector3 p, int seed)
        {
            float s = 0.35f + Noise.Hash(seed, 0, 8) * 0.25f;
            b.Blob(Noise.Hash(seed, 1, 8) > 0.5f ? Leaves : LeavesDark, p + Vector3.up * s * 0.5f, new Vector3(s * 1.2f, s * 0.8f, s * 1.2f), 0.4f, seed, 2, true, skyward: 0.9f);
        }

        static WorldShape current;

        static void Boulder(MeshBuilder b, Vector3 p, float size, int seed)
        {
            // Only on gentle ground: on a steep slope it would hang off the hillside.
            float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI / 2f, y = current.HeightAt(p.x + Mathf.Cos(a) * 0.35f, p.z + Mathf.Sin(a) * 0.35f);
                lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y);
            }
            if (hi - lo > 0.3f) return;
            p.y = lo;
            var r = new Vector3(size * (0.9f + Noise.Hash(seed, 0, 6) * 0.5f), size * (0.6f + Noise.Hash(seed, 1, 6) * 0.4f), size * (0.9f + Noise.Hash(seed, 2, 6) * 0.5f));
            int key = b.EndGroup();   // boulders always show: only trees and bushes make way for the camera
            b.Blob(Rock, p + Vector3.up * r.y * 0.15f, r, 0.3f, seed, 2);   // sunk well in, so it sits on slopes
            if (key >= 0) b.BeginGroup(key);
        }
    }
}
