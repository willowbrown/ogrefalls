using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OgreFalls.World
{
    /// <summary>
    /// A town's buildings in 3D, as Walls3D.cs and Buildings3D.cs in the raylib game: the palisade of sharpened logs
    /// with a gatehouse, and each building a timber-framed house on a stone footing, with a tiled roof, a door on its
    /// south side, framed windows with shutters, a chimney, and a sign for the shops. Plus the well in the square.
    /// Made in game coordinates (the Models object mirrors them into Unity's).
    /// </summary>
    static class TownSites
    {
        public const float WallHeight = 1.45f;   // the palisade's logs, to the tips
        public const float HouseWalls = 1.15f, HouseTop = 2.5f;

        public static void Build(WorldShape shape, Material[] mats, Transform parent)
        {
            var map = shape.Map;
            var b = new MeshBuilder(WorldSites.Count);
            float floor = shape.TownFloor;

            for (int x = 0; x < map.W; x++)
                for (int z = 0; z < map.H; z++)
                {
                    if (map.T[x, z] == Tile.TownWall) Palisade(b, shape, map, x, z);
                    if (map.T[x, z] == Tile.TownGate) Gatehouse(b, shape, map, x, z);
                }
            var signs = new List<TownSigns.Face>();
            foreach (var bd in map.Buildings) House(b, shape, bd, signs);
            foreach (var p in map.Props)
                if (p.Sprite == "well") Well(b, new Vector3(p.X, Low(shape, p.X, p.Z, 0.5f), p.Z));

            var go = new GameObject("Town");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = b.ToMesh("Town");
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats;
            r.shadowCastingMode = ShadowCastingMode.On;
            TownSigns.Build(signs, parent);
        }

        /// <summary>The lowest ground within reach of a point, so a model never floats on a bump.</summary>
        static float Low(WorldShape s, float x, float z, float reach)
        {
            float y = s.HeightAt(x, z);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f;
                y = Mathf.Min(y, s.HeightAt(x + Mathf.Cos(a) * reach, z + Mathf.Sin(a) * reach));
            }
            return y;
        }

        // ------------------------------------------------------------------ the palisade

        static void Palisade(MeshBuilder b, WorldShape s, GameMap map, int x, int z)
        {
            // Logs run along the wall: east-west on the north and south walls, north-south on the others.
            bool alongX = z == 0 || z == map.H - 1;
            for (int i = 0; i < 3; i++)
            {
                float o = -0.33f + i * 0.33f + (Noise.Hash(x, z, i) - 0.5f) * 0.05f;
                float px = x + (alongX ? o : 0f), pz = z + (alongX ? 0f : o);
                float y = s.HeightAt(px, pz) - 0.1f;
                float h = 1.2f + Noise.Hash(x * 3 + i, z, 7) * 0.15f;
                float r = 0.075f + Noise.Hash(x, z * 5 + i, 8) * 0.02f;
                var foot = new Vector3(px, y, pz);
                b.Tube(WorldSites.Wood, foot, foot + Vector3.up * h, r, r * 0.9f, 7, 0.02f, x * 17 + z * 31 + i);
                b.Cone(WorldSites.Wood, foot + Vector3.up * h, r * 0.95f, 0.2f, 7, x * 7 + z + i);
            }
            // Two lashed rails on the inside.
            float g = s.HeightAt(x, z);
            var inward = InwardOf(map, x, z);
            foreach (float ry in new[] { 0.35f, 0.95f })
            {
                var c = new Vector3(x, g + ry, z) + inward * 0.11f;
                b.Box(WorldSites.Timber, c, alongX ? new Vector3(1.02f, 0.07f, 0.05f) : new Vector3(0.05f, 0.07f, 1.02f));
            }
        }

        static Vector3 InwardOf(GameMap map, int x, int z)
        {
            var v = Vector3.zero;
            if (x == 0) v.x += 1; if (x == map.W - 1) v.x -= 1;
            if (z == 0) v.z += 1; if (z == map.H - 1) v.z -= 1;
            return v.normalized;
        }

        static void Gatehouse(MeshBuilder b, WorldShape s, GameMap map, int x, int z)
        {
            float g = s.HeightAt(x, z) - 0.1f;
            bool alongX = z == 0 || z == map.H - 1;
            var side = alongX ? Vector3.right : Vector3.forward;
            var across = alongX ? Vector3.forward : Vector3.right;
            var c = new Vector3(x, g, z);
            for (int k = -1; k <= 1; k += 2)
            {
                var post = c + side * (0.55f * k);
                b.Tube(WorldSites.Timber, post, post + Vector3.up * 1.95f, 0.1f, 0.09f, 8, 0f, x + k);
                // A torch on each post, facing out and in.
                for (int f = -1; f <= 1; f += 2)
                {
                    var t = post + Vector3.up * 1.25f + across * (0.13f * f);
                    b.Tube(WorldSites.Timber, t, t + Vector3.up * 0.16f + across * (0.05f * f), 0.02f, 0.025f, 5, 0f, x + k + f);
                    b.Blob(WorldSites.Flame, t + Vector3.up * 0.2f + across * (0.06f * f), new Vector3(0.035f, 0.06f, 0.035f), 0.2f, x * 3 + k + f, 1);
                }
            }
            b.Box(WorldSites.Timber, c + Vector3.up * 1.85f, alongX ? new Vector3(1.45f, 0.12f, 0.16f) : new Vector3(0.16f, 0.12f, 1.45f));
            b.Box(WorldSites.Timber, c + Vector3.up * 1.6f, alongX ? new Vector3(1.1f, 0.06f, 0.08f) : new Vector3(0.08f, 0.06f, 1.1f));
            b.Roof(WorldSites.RoofTiles, c + Vector3.up * 1.92f, 1.5f, 0.5f, 0.32f, alongX ? 0f : 90f);
            // The gates stand open against the inside of the wall.
            var inward = InwardOf(map, x, z);
            for (int k = -1; k <= 1; k += 2)
            {
                var leaf = c + side * (0.5f * k) + inward * 0.24f + Vector3.up * 0.72f;
                b.Box(WorldSites.Wood, leaf, alongX ? new Vector3(0.05f, 1.35f, 0.46f) : new Vector3(0.46f, 1.35f, 0.05f));
            }
        }

        // ------------------------------------------------------------------ the houses

        static void House(MeshBuilder b, WorldShape s, Building bd, List<TownSigns.Face> signs)
        {
            float x0 = bd.X - 0.5f + 0.06f, x1 = bd.X + bd.W - 0.5f - 0.06f;
            float z0 = bd.Z - 0.5f + 0.06f, z1 = bd.Z + bd.H - 0.5f - 0.06f;
            float cx = (x0 + x1) / 2f, cz = (z0 + z1) / 2f, w = x1 - x0, d = z1 - z0;
            float g = float.MaxValue;
            for (float x = x0; x <= x1 + 0.01f; x += 0.5f)
                for (float z = z0; z <= z1 + 0.01f; z += 0.5f)
                    g = Mathf.Min(g, s.HeightAt(x, z));
            g -= 0.05f;
            int seed = bd.Index * 131 + bd.X * 7 + bd.Z;
            bool temple = bd.Kind == BuildingKind.Temple;
            int wallMat = temple ? WorldSites.Stone : WorldSites.Plaster;
            float wallH = temple ? HouseWalls + 0.3f : HouseWalls;

            // Stone footing (sunk into the ground on a slope), then the walls.
            b.Box(WorldSites.Stone, new Vector3(cx, g + 0.02f, cz), new Vector3(w + 0.08f, 0.34f, d + 0.08f));
            b.Box(wallMat, new Vector3(cx, g + 0.19f + (wallH - 0.19f) / 2f, cz), new Vector3(w, wallH - 0.19f, d));
            float top = g + wallH;

            // The timber frame stands out from the plaster: corner posts, rails, studs.
            if (!temple)
            {
                const float T = 0.07f, Out = 0.025f;
                foreach (var (px, pz) in new[] { (x0, z0), (x1, z0), (x0, z1), (x1, z1) })
                    b.Box(WorldSites.Timber, new Vector3(px, g + 0.19f + (wallH - 0.19f) / 2f, pz), new Vector3(T + Out, wallH - 0.19f, T + Out));
                foreach (float ry in new[] { g + 0.2f, g + 0.62f, top - 0.03f })
                {
                    b.Box(WorldSites.Timber, new Vector3(cx, ry, z0 - Out / 2), new Vector3(w, 0.06f, T));
                    b.Box(WorldSites.Timber, new Vector3(cx, ry, z1 + Out / 2), new Vector3(w, 0.06f, T));
                    b.Box(WorldSites.Timber, new Vector3(x0 - Out / 2, ry, cz), new Vector3(T, 0.06f, d));
                    b.Box(WorldSites.Timber, new Vector3(x1 + Out / 2, ry, cz), new Vector3(T, 0.06f, d));
                }
                for (float x = x0 + 1f; x < x1 - 0.3f; x += 1f)
                {
                    b.Box(WorldSites.Timber, new Vector3(x, g + 0.19f + (wallH - 0.19f) / 2f, z0 - Out / 2), new Vector3(0.06f, wallH - 0.19f, T));
                    b.Box(WorldSites.Timber, new Vector3(x, g + 0.19f + (wallH - 0.19f) / 2f, z1 + Out / 2), new Vector3(0.06f, wallH - 0.19f, T));
                }
                for (float z = z0 + 1f; z < z1 - 0.3f; z += 1f)
                {
                    b.Box(WorldSites.Timber, new Vector3(x0 - Out / 2, g + 0.19f + (wallH - 0.19f) / 2f, z), new Vector3(T, wallH - 0.19f, 0.06f));
                    b.Box(WorldSites.Timber, new Vector3(x1 + Out / 2, g + 0.19f + (wallH - 0.19f) / 2f, z), new Vector3(T, wallH - 0.19f, 0.06f));
                }
            }

            // The roof: its ridge along the longer side.
            bool ridgeX = w >= d;
            float span = ridgeX ? d : w;
            b.Roof(WorldSites.RoofTiles, new Vector3(cx, top, cz), ridgeX ? w + 0.1f : d + 0.1f, span + 0.25f, span * (temple ? 0.5f : 0.42f), ridgeX ? 0f : 90f);
            if (!temple)
            {
                float chx = ridgeX ? x0 + w * 0.22f : cx + span * 0.18f, chz = ridgeX ? cz - span * 0.18f : z0 + d * 0.22f;
                b.Box(WorldSites.Stone, new Vector3(chx, top + span * 0.42f * 0.6f, chz), new Vector3(0.24f, span * 0.42f + 0.25f, 0.24f));
            }
            else
            {
                // A little bell turret standing on the ridge: over the door end, or above the door when the ridge runs sideways to it.
                var bt = ridgeX ? new Vector3(Mathf.Clamp(bd.DoorX, x0 + 0.5f, x1 - 0.5f), top + span * 0.5f, cz)
                                : new Vector3(cx, top + span * 0.5f, z1 - 0.4f);
                b.Box(WorldSites.Stone, bt + Vector3.up * 0.2f, new Vector3(0.36f, 0.5f, 0.36f));
                b.Roof(WorldSites.RoofTiles, bt + Vector3.up * 0.45f, 0.46f, 0.42f, 0.35f);
            }

            // The door, south side, with a frame and a stone step.
            float dx = bd.DoorX, dz = z1;
            b.Box(WorldSites.Timber, new Vector3(dx, g + 0.6f, dz + 0.01f), new Vector3(0.56f, 0.86f, 0.06f));
            b.Box(WorldSites.Wood, new Vector3(dx, g + 0.58f, dz + 0.035f), new Vector3(0.44f, 0.78f, 0.04f));
            b.Box(WorldSites.Dark, new Vector3(dx + 0.14f, g + 0.56f, dz + 0.06f), new Vector3(0.04f, 0.04f, 0.02f));   // the handle
            b.Box(WorldSites.Stone, new Vector3(dx, g + 0.17f, dz + 0.2f), new Vector3(0.6f, 0.1f, 0.3f));

            // Windows all round, except where the door is.
            float wy = g + 0.72f;
            for (float x = x0 + 0.5f; x < x1 - 0.3f; x += 1f)
            {
                if (Mathf.Abs(x - dx) > 0.55f) Window(b, new Vector3(x, wy, z1), Vector3.forward, seed + (int)(x * 5));
                Window(b, new Vector3(x, wy, z0), Vector3.back, seed + (int)(x * 7));
            }
            for (float z = z0 + 0.5f; z < z1 - 0.3f; z += 1f)
            {
                Window(b, new Vector3(x0, wy, z), Vector3.left, seed + (int)(z * 11));
                Window(b, new Vector3(x1, wy, z), Vector3.right, seed + (int)(z * 13));
            }

            // Shops and the temple hang a painted name board over the door, held out from the wall on two iron rods.
            if (bd.Kind != BuildingKind.House)
            {
                float sw = TownSigns.Width(bd.Kind), sh = TownSigns.Height, out_ = 0.2f;
                float sy = g + 1.0f + sh / 2f, sz = z1 + out_;
                b.Box(WorldSites.Timber, new Vector3(dx, sy, sz), new Vector3(sw + 0.05f, sh + 0.05f, 0.04f));   // the frame behind the face
                foreach (float rx in new[] { dx - sw / 2f + 0.05f, dx + sw / 2f - 0.05f })
                    b.Box(WorldSites.Dark, new Vector3(rx, sy + sh / 2f - 0.03f, z1 + out_ / 2f), new Vector3(0.025f, 0.025f, out_));
                signs.Add(new TownSigns.Face { LowerLeft = new Vector3(dx - sw / 2f, sy - sh / 2f, sz + 0.022f), Kind = bd.Kind });
            }
        }

        static void Window(MeshBuilder b, Vector3 c, Vector3 n, int seed)
        {
            var side = new Vector3(n.z, 0, -n.x);
            Vector3 Size(float along, float up, float depth) =>
                new Vector3(Mathf.Abs(side.x) * along + Mathf.Abs(n.x) * depth, up, Mathf.Abs(side.z) * along + Mathf.Abs(n.z) * depth);
            b.Box(WorldSites.Glass, c + n * 0.015f, Size(0.24f, 0.28f, 0.02f));
            b.Box(WorldSites.Timber, c + n * 0.03f, Size(0.3f, 0.04f, 0.03f));                  // the cross bars
            b.Box(WorldSites.Timber, c + n * 0.03f, Size(0.04f, 0.32f, 0.03f));
            b.Box(WorldSites.Timber, c + n * 0.03f + Vector3.down * 0.17f, Size(0.34f, 0.04f, 0.08f));   // the sill
            if (Noise.Hash(seed, 3, 4) > 0.4f)
                for (int k = -1; k <= 1; k += 2)
                    b.Box(WorldSites.Wood, c + n * 0.035f + side * (0.21f * k), Size(0.12f, 0.3f, 0.02f));   // open shutters
            if (Noise.Hash(seed, 5, 4) > 0.6f)
            {
                var box = c + n * 0.07f + Vector3.down * 0.22f;
                b.Box(WorldSites.Wood, box, Size(0.3f, 0.07f, 0.08f));
                b.Blob(WorldSites.Flowers, box + Vector3.up * 0.05f, Size(0.15f, 0.05f, 0.05f), 0.5f, seed, 1);
            }
        }

        static void Well(MeshBuilder b, Vector3 g)
        {
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI * 2f / 12f;
                b.Box(WorldSites.Stone, g + new Vector3(Mathf.Cos(a) * 0.3f, 0.17f, Mathf.Sin(a) * 0.3f), new Vector3(0.12f, 0.34f, 0.17f), -a * Mathf.Rad2Deg);
            }
            b.Box(WorldSites.Water, g + Vector3.up * 0.12f, new Vector3(0.48f, 0.02f, 0.48f));
            for (int k = -1; k <= 1; k += 2)
                b.Tube(WorldSites.Timber, g + new Vector3(0.3f * k, 0.2f, 0), g + new Vector3(0.3f * k, 0.95f, 0), 0.035f, 0.03f, 6, 0f, k);
            b.Tube(WorldSites.Timber, g + new Vector3(-0.34f, 0.78f, 0), g + new Vector3(0.34f, 0.78f, 0), 0.03f, 0.03f, 6, 0f, 3);
            b.Roof(WorldSites.RoofTiles, g + Vector3.up * 0.95f, 0.75f, 0.6f, 0.25f);
            b.Box(WorldSites.Wood, g + new Vector3(0.12f, 0.6f, 0), new Vector3(0.1f, 0.1f, 0.1f));   // the bucket
        }
    }
}
