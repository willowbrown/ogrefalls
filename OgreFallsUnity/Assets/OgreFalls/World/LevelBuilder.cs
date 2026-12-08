using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OgreFalls.World
{
    /// <summary>A built building inside, cave or dungeon level: its objects, wall torches and doors.</summary>
    sealed class Level
    {
        public GameObject Root;
        /// <summary>Where the wall torches' flames are (Unity coordinates); the nearest are lit by WorldBuilder.</summary>
        public readonly List<Vector3> Torches = new List<Vector3>();
        /// <summary>Door leaves by square (z * W + x).</summary>
        public readonly Dictionary<int, DoorSwing> Doors = new Dictionary<int, DoorSwing>();
    }

    /// <summary>
    /// Builds the inside of a building, a cave level or a dungeon level from its map, in the raylib game's layout
    /// (walls fill their square, one unit to a square) but made to look real: plank floors, plaster and beams, a
    /// fireplace, furniture and shop counters indoors; brick walls with skirting, cornices and torches in dungeons;
    /// lumpy rock in caves (every surface pushed about by one smooth 3D noise field, so the joins stay closed), with
    /// stalagmites, icicle-like stalactites and glowing crystals. Doors swing open; stairs go down a stairwell or up a
    /// ladder through a hole in the roof.
    /// </summary>
    sealed class LevelBuilder
    {
        const int Chunk = 12;

        readonly GameMap m;
        readonly int seed;
        readonly Level level;
        readonly Transform root, models;
        readonly Material[] mats;
        readonly bool cave, dungeon, inside;
        readonly float H;
        readonly int floorMat, wallMat, ceilMat;

        LevelBuilder(GameMap m, RoomShape shape, int seed, Transform parent)
        {
            this.m = m;
            this.seed = seed;
            mats = Surfaces.Make(m);
            cave = m.Style == MapStyle.Cave;
            dungeon = m.Style == MapStyle.Dungeon;
            inside = m.Style == MapStyle.Interior;
            H = shape.Height;
            floorMat = inside ? Surfaces.Planks : dungeon ? Surfaces.Flagstone : Surfaces.CaveFloor;
            wallMat = inside ? Surfaces.Plaster : dungeon ? Surfaces.Bricks : Surfaces.Rock;
            ceilMat = inside ? Surfaces.Ceiling : dungeon ? Surfaces.Flagstone : Surfaces.Rock;

            level = new Level();
            root = new GameObject(m.Name).transform;
            root.SetParent(parent, false);
            level.Root = root.gameObject;
            // Built in game coordinates and flipped into Unity's, like the outdoors (see GameSpace).
            models = new GameObject("Models").transform;
            models.SetParent(root, false);
            models.localScale = new Vector3(1f, 1f, -1f);
        }

        public static Level Build(GameMap m, RoomShape shape, int seed, Transform parent)
        {
            var b = new LevelBuilder(m, shape, seed, parent);
            b.BuildAll();
            return b.level;
        }

        void BuildAll()
        {
            for (int cz = 0; cz < m.H; cz += Chunk)
                for (int cx = 0; cx < m.W; cx += Chunk)
                {
                    var mb = new MeshBuilder(Surfaces.Count);
                    for (int z = cz; z < Mathf.Min(m.H, cz + Chunk); z++)
                        for (int x = cx; x < Mathf.Min(m.W, cx + Chunk); x++)
                            Square(mb, x, z);
                    Emit(mb, $"Chunk {cx},{cz}");
                }
            if (inside) Furnish();
        }

        void Emit(MeshBuilder mb, string name, Transform parent = null)
        {
            if (mb.Empty) return;
            var go = new GameObject(name);
            go.transform.SetParent(parent != null ? parent : models, false);
            go.AddComponent<MeshFilter>().sharedMesh = mb.ToMesh(name);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats;
            r.shadowCastingMode = ShadowCastingMode.TwoSided;
        }

        static bool Open(Tile t) => RoomShape.Open(t);
        float Hash(int x, int z, int k) => Noise.Hash(x * 4 + k, z, seed + 17 * k);

        // ------------------------------------------------------------------ one square

        void Square(MeshBuilder mb, int x, int z)
        {
            var t = m.Get(x, z);
            if (!Open(t)) return;
            var c = new Vector3(x, 0f, z);
            int nFloor = cave ? 3 : 1, nWall = cave ? 3 : 1, nUp = cave ? 5 : 1;

            if (t == Tile.Water)   // a pool you can wade, its surface just below the floor round it
                Surface(mb, Surfaces.CaveWater, c + new Vector3(-0.5f, -0.06f, -0.5f), Vector3.right, Vector3.forward, 1, 1, Vector3.up, p => new Vector2(p.x, p.z));
            else if (t != Tile.StairsDown)
                Surface(mb, floorMat, c + new Vector3(-0.5f, 0, -0.5f), Vector3.right, Vector3.forward, nFloor, nFloor, Vector3.up, p => new Vector2(p.x, p.z));
            if (t != Tile.StairsUp)
                Surface(mb, ceilMat, c + new Vector3(-0.5f, H, -0.5f), Vector3.right, Vector3.forward, nFloor, nFloor, Vector3.down, p => new Vector2(p.x, p.z));

            for (int d = 0; d < 4; d++)
            {
                int nx = x + Dirs.DX[d], nz = z + Dirs.DZ[d];
                var nt = m.Get(nx, nz);
                if (Open(nt)) continue;
                var n = new Vector3(-Dirs.DX[d], 0, -Dirs.DZ[d]);          // facing into this square
                var along = new Vector3(-Dirs.DZ[d], 0, Dirs.DX[d]);
                var e = c - n * 0.5f;                                       // the middle of the wall's foot
                int mat = nt == Tile.Secret && dungeon ? Surfaces.Cracked : wallMat;
                Surface(mb, mat, e - along * 0.5f, along, Vector3.up * H, nWall, nUp, n, p => new Vector2(Vector3.Dot(p, along), p.y));
                WallTrim(mb, x, z, d, e, n, along, nt);
            }

            switch (t)
            {
                case Tile.StairsDown: Stairwell(mb, x, z); break;
                case Tile.StairsUp: LadderShaft(mb, x, z); break;
                case Tile.Door: case Tile.DoorOpen: Door(mb, x, z, t == Tile.DoorOpen); break;
                case Tile.TrapShown: Spikes(mb, c); break;
            }
            if (cave) CaveDressing(mb, x, z);
        }

        /// <summary>Skirting, cornices and torches on dungeon walls; skirting, a top beam and the door indoors.</summary>
        void WallTrim(MeshBuilder mb, int x, int z, int d, Vector3 e, Vector3 n, Vector3 along, Tile wall)
        {
            if (dungeon)
            {
                AxisBox(mb, Surfaces.Flagstone, e + n * 0.03f + Vector3.up * 0.06f, along, n, 1f, 0.12f, 0.06f);
                AxisBox(mb, Surfaces.Flagstone, e + n * 0.035f + Vector3.up * (H - 0.05f), along, n, 1f, 0.1f, 0.07f);
                if (wall != Tile.Secret && Hash(x, z, d) < 0.07f) Torch(mb, e, n);
            }
            else if (inside)
            {
                AxisBox(mb, Surfaces.Beam, e + n * 0.015f + Vector3.up * 0.04f, along, n, 1f, 0.08f, 0.03f);
                AxisBox(mb, Surfaces.Beam, e + n * 0.04f + Vector3.up * (H - 0.06f), along, n, 1f, 0.12f, 0.08f);
                if (wall == Tile.ExitDoor) ExitDoor(mb, e, n, along);
            }
        }

        // ------------------------------------------------------------------ surfaces

        /// <summary>
        /// A flat patch from o spanned by u and v, split into nu by nv cells, facing n. In caves each point is pushed
        /// by the rock field (Rock), and its normal follows the pushed surface.
        /// </summary>
        void Surface(MeshBuilder mb, int sub, Vector3 o, Vector3 u, Vector3 v, int nu, int nv, Vector3 n, System.Func<Vector3, Vector2> uv)
        {
            int start = mb.VertexCount;
            var du = u / nu; var dv = v / nv;
            for (int j = 0; j <= nv; j++)
                for (int i = 0; i <= nu; i++)
                {
                    var p = o + du * i + dv * j;
                    var normal = n;
                    if (cave)
                    {
                        var g = Vector3.Cross(Rock(p + du * 0.5f) - Rock(p - du * 0.5f), Rock(p + dv * 0.5f) - Rock(p - dv * 0.5f)).normalized;
                        normal = Vector3.Dot(g, n) < 0 ? -g : g;
                    }
                    mb.Vertex(Rock(p), normal, uv(p));
                }
            bool front = Vector3.Dot(Vector3.Cross(u, v), n) > 0;
            for (int j = 0; j < nv; j++)
                for (int i = 0; i < nu; i++)
                {
                    int a = start + j * (nu + 1) + i, b = a + 1, c = b + nu + 1, d = a + nu + 1;
                    if (front) { mb.Tri(sub, a, b, c); mb.Tri(sub, a, c, d); }
                    else { mb.Tri(sub, a, d, c); mb.Tri(sub, a, c, b); }
                }
        }

        /// <summary>Caves: where a point of a flat wall, floor or roof really is. The floor stays nearly level.</summary>
        Vector3 Rock(Vector3 p)
        {
            if (!cave) return p;
            var big = new Vector3(N3(p * 0.8f, 1), N3(p * 0.8f, 2), N3(p * 0.8f, 3));
            var fine = new Vector3(N3(p * 2.9f, 4), N3(p * 2.9f, 5), N3(p * 2.9f, 6));
            var d = big * 0.17f + fine * 0.05f;
            d.y *= Mathf.Lerp(0.1f, 1f, Mathf.Clamp01(p.y / 0.5f)) * 0.8f;
            return p + d;
        }

        /// <summary>Smooth 3D value noise, -1..1.</summary>
        float N3(Vector3 p, int k)
        {
            int x0 = Mathf.FloorToInt(p.x), y0 = Mathf.FloorToInt(p.y), z0 = Mathf.FloorToInt(p.z);
            float fx = p.x - x0, fy = p.y - y0, fz = p.z - z0;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); fz = fz * fz * (3 - 2 * fz);
            float H3(int x, int y, int z) => Noise.Hash(x + z * 157, y + k * 311, seed + k) * 2f - 1f;
            float a = Mathf.Lerp(H3(x0, y0, z0), H3(x0 + 1, y0, z0), fx), b = Mathf.Lerp(H3(x0, y0 + 1, z0), H3(x0 + 1, y0 + 1, z0), fx);
            float c = Mathf.Lerp(H3(x0, y0, z0 + 1), H3(x0 + 1, y0, z0 + 1), fx), d = Mathf.Lerp(H3(x0, y0 + 1, z0 + 1), H3(x0 + 1, y0 + 1, z0 + 1), fx);
            return Mathf.Lerp(Mathf.Lerp(a, b, fy), Mathf.Lerp(c, d, fy), fz);
        }

        /// <summary>A box lying along a wall: length l along it, height h, depth dd out from it.</summary>
        static void AxisBox(MeshBuilder mb, int sub, Vector3 centre, Vector3 along, Vector3 n, float l, float h, float dd)
        {
            var size = new Vector3(Mathf.Abs(along.x) * l + Mathf.Abs(n.x) * dd, h, Mathf.Abs(along.z) * l + Mathf.Abs(n.z) * dd);
            mb.Box(sub, centre, size);
        }

        /// <summary>A round thing turned on a lathe: radii at heights, from the bottom up (barrels, candlesticks).</summary>
        internal static void Lathe(MeshBuilder mb, int sub, Vector3 at, float[] r, float[] y, int sides = 14, bool capTop = true)
        {
            int rows = r.Length, start = mb.VertexCount;
            for (int j = 0; j < rows; j++)
            {
                float dr = (j + 1 < rows ? r[j + 1] : r[j]) - (j > 0 ? r[j - 1] : r[j]);
                float dy = (j + 1 < rows ? y[j + 1] : y[j]) - (j > 0 ? y[j - 1] : y[j]);
                for (int s = 0; s <= sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2f;
                    var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    var nrm = (dir * dy - Vector3.up * dr).normalized;
                    mb.Vertex(at + dir * r[j] + Vector3.up * y[j], nrm, new Vector2(s / (float)sides * 2f, y[j] * 2f));
                }
            }
            for (int j = 0; j + 1 < rows; j++)
                for (int s = 0; s < sides; s++)
                {
                    int a = start + j * (sides + 1) + s, b = a + 1, c = a + sides + 1, d = c + 1;
                    mb.Tri(sub, a, c, d); mb.Tri(sub, a, d, b);
                }
            if (!capTop) return;
            int top = mb.Vertex(at + Vector3.up * y[rows - 1], Vector3.up, new Vector2(0.5f, 0.5f));
            int ring = start + (rows - 1) * (sides + 1);
            for (int s = 0; s < sides; s++) mb.Tri(sub, ring + s, top, ring + s + 1);
        }

        Light AddLight(Vector3 game, Color colour, float intensity, float range, bool shadows, float flicker)
        {
            var go = new GameObject("Light");
            go.transform.SetParent(root, false);
            go.transform.position = GameSpace.ToUnity(game.x, game.y, game.z);
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = colour;
            l.intensity = intensity;
            l.range = range;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            l.shadowNormalBias = 0.2f;
            if (flicker > 0)
            {
                var f = go.AddComponent<Flicker>();
                f.baseIntensity = intensity;
                f.amount = flicker;
            }
            return l;
        }

        // ------------------------------------------------------------------ dungeons

        /// <summary>An iron bracket holding a burning torch, the flame 0.12 out from the wall at 0.75 up (as raylib).</summary>
        void Torch(MeshBuilder mb, Vector3 e, Vector3 n)
        {
            AxisBox(mb, Surfaces.Iron, e + n * 0.03f + Vector3.up * 0.62f, Vector3.Cross(Vector3.up, n), n, 0.07f, 0.12f, 0.06f);
            mb.Tube(Surfaces.Beam, e + n * 0.05f + Vector3.up * 0.58f, e + n * 0.12f + Vector3.up * 0.76f, 0.022f, 0.028f, 6, 0f, 3);
            mb.Blob(Surfaces.Fire, e + n * 0.125f + Vector3.up * 0.83f, new Vector3(0.035f, 0.075f, 0.035f), 0.3f, 7, 2, false, 0.6f);
            level.Torches.Add(GameSpace.ToUnity(e.x + n.x * 0.2f, 0.85f, e.z + n.z * 0.2f));
        }

        /// <summary>A wooden door on iron hinges in a frame, with the wall above it; the leaf swings by itself.</summary>
        void Door(MeshBuilder mb, int x, int z, bool open)
        {
            // The door spans the passage between the two walls beside it.
            bool acrossX = !Open(m.Get(x - 1, z)) || !Open(m.Get(x + 1, z));
            var along = acrossX ? Vector3.right : Vector3.forward;
            var n = acrossX ? Vector3.forward : Vector3.right;
            var c = new Vector3(x, 0, z);
            const float DoorTop = 1.12f;
            const int frame = Surfaces.Beam;
            int stone = dungeon ? Surfaces.Bricks : Surfaces.Rock;
            AxisBox(mb, stone, c + Vector3.up * (DoorTop + (H - DoorTop) / 2f), along, n, 1f, H - DoorTop, 0.34f);
            AxisBox(mb, frame, c + Vector3.up * (DoorTop - 0.05f), along, n, 1f, 0.1f, 0.36f);
            AxisBox(mb, frame, c + along * 0.45f + Vector3.up * DoorTop / 2f, along, n, 0.1f, DoorTop, 0.36f);
            AxisBox(mb, frame, c - along * 0.45f + Vector3.up * DoorTop / 2f, along, n, 0.1f, DoorTop, 0.36f);

            // The leaf, made about its hinge: local x runs across the door from the hinge.
            var leaf = new MeshBuilder(Surfaces.Count);
            const float W = 0.8f, T = 0.07f, Ht = DoorTop - 0.12f;
            leaf.Box(Surfaces.DoorWood, new Vector3(W / 2f, Ht / 2f + 0.01f, 0), new Vector3(W, Ht, T));
            foreach (float y in new[] { 0.2f, Ht - 0.2f })
            {
                leaf.Box(Surfaces.Iron, new Vector3(W * 0.42f, y, T / 2f + 0.006f), new Vector3(W * 0.8f, 0.05f, 0.012f));
                leaf.Box(Surfaces.Iron, new Vector3(W * 0.42f, y, -T / 2f - 0.006f), new Vector3(W * 0.8f, 0.05f, 0.012f));
            }
            leaf.Tube(Surfaces.Iron, new Vector3(W - 0.12f, 0.52f, T / 2f + 0.03f), new Vector3(W - 0.12f, 0.46f, T / 2f + 0.03f), 0.03f, 0.03f, 8, 0, 1);
            leaf.Tube(Surfaces.Iron, new Vector3(W - 0.12f, 0.52f, -T / 2f - 0.03f), new Vector3(W - 0.12f, 0.46f, -T / 2f - 0.03f), 0.03f, 0.03f, 8, 0, 1);

            var hinge = new GameObject("Door").transform;
            hinge.SetParent(models, false);
            hinge.localPosition = c - along * 0.4f;
            Emit(leaf, "Leaf", hinge);
            // Unity's yaw turns +x to (cos, 0, -sin): 0 lays the leaf along +x, -90 along +z.
            float closed = acrossX ? 0f : -90f;
            var swing = hinge.gameObject.AddComponent<DoorSwing>();
            swing.closedYaw = closed;
            swing.openYaw = closed - 95f;
            swing.Set(open, true);
            level.Doors[z * m.W + x] = swing;
        }

        /// <summary>Iron spikes standing out of a plate: a sprung trap.</summary>
        void Spikes(MeshBuilder mb, Vector3 c)
        {
            mb.Box(Surfaces.Iron, c + Vector3.up * 0.012f, new Vector3(0.72f, 0.024f, 0.72f));
            for (int i = 0; i < 4; i++)
                for (int k = 0; k < 4; k++)
                    mb.Cone(Surfaces.Steel, c + new Vector3(-0.27f + i * 0.18f, 0.02f, -0.27f + k * 0.18f), 0.035f, 0.17f, 5, i * 4 + k);
        }

        /// <summary>The way down: a hole in the floor with steps going down into the dark.</summary>
        void Stairwell(MeshBuilder mb, int x, int z)
        {
            var c = new Vector3(x, 0, z);
            const float Depth = 1.5f;
            int wall = inside ? Surfaces.Plaster : wallMat;
            for (int d = 0; d < 4; d++)
            {
                var n = new Vector3(-Dirs.DX[d], 0, -Dirs.DZ[d]);
                var along = new Vector3(-Dirs.DZ[d], 0, Dirs.DX[d]);
                var e = c - n * 0.5f;
                Surface(mb, wall, e - along * 0.5f - Vector3.up * Depth, along, Vector3.up * Depth, 1, 2, n, p => new Vector2(Vector3.Dot(p, along), p.y));
                AxisBox(mb, dungeon ? Surfaces.Flagstone : Surfaces.Rock, e + n * 0.04f + Vector3.up * 0.015f, along, n, 1.04f, 0.05f, 0.1f);
            }
            Surface(mb, Surfaces.Dark, c + new Vector3(-0.5f, -Depth, -0.5f), Vector3.right, Vector3.forward, 1, 1, Vector3.up, p => new Vector2(p.x, p.z));
            // Steps go down towards a wall if there is one beside the hole (so you walk in from the open side).
            int down = 0;
            for (int d = 0; d < 4; d++) if (!Open(m.Get(x + Dirs.DX[d], z + Dirs.DZ[d]))) { down = d; break; }
            var f = new Vector3(Dirs.DX[down], 0, Dirs.DZ[down]);
            var side = new Vector3(Mathf.Abs(f.z), 0, Mathf.Abs(f.x));
            const int Steps = 7;
            for (int i = 0; i < Steps; i++)
            {
                float from = -0.5f + i * (1f / Steps), top = -(i + 1) * 0.19f;
                float len = 0.5f - from;
                var centre = c + f * (from + len / 2f) + Vector3.up * (top - Depth) / 2f;
                var size = side * 0.98f + new Vector3(Mathf.Abs(f.x), 0, Mathf.Abs(f.z)) * len + Vector3.up * (Depth + top);
                mb.Box(dungeon ? Surfaces.Flagstone : inside ? Surfaces.Planks : Surfaces.CaveFloor, centre, size);
            }
        }

        /// <summary>The way up: a ladder to a hole in the roof; on the first level, daylight falls through it.</summary>
        void LadderShaft(MeshBuilder mb, int x, int z)
        {
            var c = new Vector3(x, 0, z);
            const float Shaft = 2.2f;
            for (int d = 0; d < 4; d++)
            {
                var n = new Vector3(-Dirs.DX[d], 0, -Dirs.DZ[d]);
                var along = new Vector3(-Dirs.DZ[d], 0, Dirs.DX[d]);
                var e = c - n * 0.5f + Vector3.up * H;
                Surface(mb, wallMat, e - along * 0.5f, along, Vector3.up * Shaft, cave ? 3 : 1, cave ? 6 : 2, n, p => new Vector2(Vector3.Dot(p, along), p.y));
            }
            bool daylight = m.Level <= 1;
            // The ladder leans on the side with a wall, or the north.
            int back = 0;
            for (int d = 0; d < 4; d++) if (!Open(m.Get(x + Dirs.DX[d], z + Dirs.DZ[d]))) { back = d; break; }
            var b = new Vector3(Dirs.DX[back], 0, Dirs.DZ[back]);
            var s = new Vector3(Mathf.Abs(b.z), 0, Mathf.Abs(b.x));
            var foot = c + b * 0.3f;
            var top = c + b * 0.42f + Vector3.up * (H + Shaft);
            mb.Tube(Surfaces.Beam, foot + s * 0.18f, top + s * 0.18f, 0.03f, 0.03f, 6, 0f, 1);
            mb.Tube(Surfaces.Beam, foot - s * 0.18f, top - s * 0.18f, 0.03f, 0.03f, 6, 0f, 2);
            for (float y = 0.25f; y < H + Shaft; y += 0.27f)
            {
                var r = Vector3.Lerp(foot, top, y / (H + Shaft));
                r.y = y;
                mb.Tube(Surfaces.Beam, r - s * 0.18f, r + s * 0.18f, 0.018f, 0.018f, 5, 0f, (int)(y * 10));
            }
            if (daylight)
            {
                mb.Box(Surfaces.Window, c + Vector3.up * (H + Shaft + 0.02f), new Vector3(1f, 0.02f, 1f));
                var l = AddLight(c + Vector3.up * (H + Shaft - 0.2f), new Color(0.78f, 0.86f, 1f), 4f, 5f, false, 0f);
                l.type = LightType.Spot;
                l.spotAngle = 100f;
                l.innerSpotAngle = 40f;
                l.transform.rotation = Quaternion.LookRotation(Vector3.down);
            }
            else mb.Box(Surfaces.Dark, c + Vector3.up * (H + Shaft + 0.02f), new Vector3(1f, 0.02f, 1f));
        }

        // ------------------------------------------------------------------ caves

        /// <summary>Stalagmites in the corners by the walls, stalactites overhead, crystals here and there (as raylib).</summary>
        void CaveDressing(MeshBuilder mb, int x, int z)
        {
            var c = new Vector3(x, 0, z);
            for (int d = 0; d < 4; d++)
            {
                if (Open(m.Get(x + Dirs.DX[d], z + Dirs.DZ[d]))) continue;
                var n = new Vector3(-Dirs.DX[d], 0, -Dirs.DZ[d]);
                var along = new Vector3(-Dirs.DZ[d], 0, Dirs.DX[d]);
                var e = c - n * 0.5f;
                float h = Hash(x, z, d + 8);
                if (h < 0.22f)
                {
                    var at = e + along * (Hash(x, z, d + 12) - 0.5f) * 0.7f + n * 0.12f;
                    at = Rock(at) + n * 0.02f;
                    at.y = -0.02f;
                    float tall = 0.18f + Hash(x, z, d + 16) * 0.38f;
                    mb.Tube(Surfaces.Rock, at, at + Vector3.up * tall + n * 0.03f, 0.07f + tall * 0.12f, 0.008f, 7, 0.02f, x * 31 + z);
                }
                if (Hash(x, z, d + 20) < 0.06f) Crystals(mb, Rock(e + Vector3.up * 0.05f) + n * 0.06f, n, x * 7 + z * 13 + d);
            }
            if (Hash(x, z, 24) < 0.3f && m.Get(x, z) != Tile.StairsUp)
            {
                var at = c + new Vector3(Hash(x, z, 25) - 0.5f, 0, Hash(x, z, 26) - 0.5f) * 0.8f;
                at = Rock(at + Vector3.up * H);
                float len = 0.12f + Hash(x, z, 27) * 0.22f;
                mb.Tube(Surfaces.Rock, at + Vector3.up * 0.05f, at - Vector3.up * len, 0.06f, 0.006f, 6, 0.02f, x + z * 31);
            }
        }

        void Crystals(MeshBuilder mb, Vector3 at, Vector3 n, int k)
        {
            int count = 3 + (int)(Noise.Hash(k, 1, seed) * 4);
            for (int i = 0; i < count; i++)
            {
                float a = Noise.Hash(k, i + 2, seed) * 2f - 1f, b = Noise.Hash(k, i + 9, seed);
                var side = Vector3.Cross(Vector3.up, n);
                var dir = (Vector3.up * (0.6f + b) + n * 0.5f + side * a * 0.8f).normalized;
                float len = 0.12f + Noise.Hash(k, i + 17, seed) * 0.25f;
                var foot = at + side * a * 0.12f;
                mb.Tube(Surfaces.Crystal, foot, foot + dir * len, 0.028f + len * 0.06f, 0.004f, 5, 0f, k + i);
            }
        }

        // ------------------------------------------------------------------ building insides


        void Furnish()
        {
            var mb = new MeshBuilder(Surfaces.Count);
            int w = m.W, h = m.H;
            var kind = BuildingOf();
            bool shop = kind is BuildingKind.Weapons or BuildingKind.Armor or BuildingKind.Magic or BuildingKind.General;

            // Ceiling beams across the room and posts in the corners.
            for (int z = 1; z < h - 1; z += 2)
                mb.Box(Surfaces.Beam, new Vector3((w - 1) / 2f, H - 0.07f, z + 0.5f), new Vector3(w - 2, 0.12f, 0.12f));
            foreach (var (cx, cz) in new[] { (0.56f, 0.56f), (w - 1.56f, 0.56f), (0.56f, h - 1.56f), (w - 1.56f, h - 1.56f) })
                mb.Box(Surfaces.Beam, new Vector3(cx, H / 2f, cz), new Vector3(0.12f, H, 0.12f));

            // A rug in the middle of the floor.
            var mid = new Vector3((w - 1) / 2f, 0.006f, (h - 1) / 2f + 0.5f);
            float rw = kind == BuildingKind.Inn ? 3.2f : 2.4f, rd = 1.7f;
            var r0 = mid - new Vector3(rw / 2f, 0, rd / 2f);
            Surface(mb, Surfaces.Rug, r0, Vector3.right * rw, Vector3.forward * rd, 1, 1, Vector3.up, p => new Vector2((p.x - r0.x) / rw, (p.z - r0.z) / rd));   // one rug, not a tiling of them

            Windows(mb, w, h);
            if (kind == BuildingKind.Inn || kind == BuildingKind.House)
                Fireplace(mb, kind == BuildingKind.Inn ? 3 : w / 2 - 1 + (seed & 1) * 2);
            if (shop) Counter(mb, kind, w / 2);
            if (kind == BuildingKind.Temple) Altar(mb, w / 2);
            if (kind == BuildingKind.Inn) Counter(mb, kind, w / 2);

            foreach (var p in m.Props) Furniture(mb, p);

            // A lantern hangs from the middle beam.
            var lamp = new Vector3((w - 1) / 2f, H - 0.42f, (h - 1) / 2f);
            mb.Tube(Surfaces.Iron, lamp + Vector3.up * 0.42f, lamp + Vector3.up * 0.12f, 0.008f, 0.008f, 4, 0f, 1);
            mb.Box(Surfaces.Iron, lamp + Vector3.up * 0.1f, new Vector3(0.14f, 0.02f, 0.14f));
            mb.Box(Surfaces.Iron, lamp - Vector3.up * 0.06f, new Vector3(0.12f, 0.02f, 0.12f));
            mb.Blob(Surfaces.Fire, lamp, new Vector3(0.03f, 0.05f, 0.03f), 0.2f, 3, 2);
            AddLight(lamp - Vector3.up * 0.05f, new Color(1f, 0.72f, 0.42f), kind == BuildingKind.Inn ? 1.6f : 1.3f, 6.5f, false, 0.06f);
            Emit(mb, "Furnishings");
        }

        BuildingKind BuildingOf()
        {
            if (m.Name == "A cottage") return BuildingKind.House;
            if (m.W == 11) return BuildingKind.Inn;
            foreach (var p in m.Props)
                switch (p.Sprite)
                {
                    case "weaponrack": return BuildingKind.Weapons;
                    case "armorstand": return BuildingKind.Armor;
                    case "bookshelf": return BuildingKind.Magic;
                    case "candles": return BuildingKind.Temple;
                }
            return BuildingKind.General;
        }

        void Windows(MeshBuilder mb, int w, int h)
        {
            int wz = h / 2;
            foreach (var (x, n) in new[] { (0.5f, Vector3.right), (w - 1.5f, Vector3.left) })
            {
                var e = new Vector3(x, 0, wz);
                var along = Vector3.forward;
                AxisBox(mb, Surfaces.Window, e + n * 0.004f + Vector3.up * 0.72f, along, n, 0.46f, 0.44f, 0.008f);
                AxisBox(mb, Surfaces.Beam, e + n * 0.02f + Vector3.up * 0.96f, along, n, 0.58f, 0.06f, 0.04f);
                AxisBox(mb, Surfaces.Beam, e + n * 0.035f + Vector3.up * 0.48f, along, n, 0.64f, 0.05f, 0.07f);
                AxisBox(mb, Surfaces.Beam, e + n * 0.02f + Vector3.up * 0.72f + along * 0.26f, along, n, 0.06f, 0.5f, 0.04f);
                AxisBox(mb, Surfaces.Beam, e + n * 0.02f + Vector3.up * 0.72f - along * 0.26f, along, n, 0.06f, 0.5f, 0.04f);
                AxisBox(mb, Surfaces.Beam, e + n * 0.02f + Vector3.up * 0.72f, along, n, 0.03f, 0.44f, 0.03f);
                AxisBox(mb, Surfaces.Beam, e + n * 0.02f + Vector3.up * 0.72f, along, n, 0.46f, 0.03f, 0.03f);
                AddLight(e + n * 0.45f + Vector3.up * 0.8f, new Color(0.72f, 0.82f, 1f), 0.45f, 3f, false, 0f);
            }
        }

        /// <summary>A stone fireplace in the back wall with a fire burning (the light where raylib puts it).</summary>
        void Fireplace(MeshBuilder mb, int fx)
        {
            const float z0 = 0.5f;
            var c = new Vector3(fx, 0, z0);
            mb.Box(Surfaces.Hearth, c + new Vector3(-0.42f, 0.4f, 0.16f), new Vector3(0.22f, 0.8f, 0.32f));
            mb.Box(Surfaces.Hearth, c + new Vector3(0.42f, 0.4f, 0.16f), new Vector3(0.22f, 0.8f, 0.32f));
            mb.Box(Surfaces.Hearth, c + new Vector3(0, 0.7f, 0.16f), new Vector3(0.66f, 0.2f, 0.32f));
            mb.Box(Surfaces.Beam, c + new Vector3(0, 0.83f, 0.2f), new Vector3(1.2f, 0.07f, 0.42f));
            mb.Box(Surfaces.Hearth, c + new Vector3(0, (0.86f + H) / 2f, 0.12f), new Vector3(0.9f, H - 0.86f, 0.24f));
            mb.Box(Surfaces.Hearth, c + new Vector3(0, 0.02f, 0.3f), new Vector3(1.24f, 0.04f, 0.62f));
            mb.Box(Surfaces.Dark, c + new Vector3(0, 0.32f, 0.02f), new Vector3(0.64f, 0.62f, 0.04f));
            // Logs and flames.
            mb.Tube(Surfaces.Beam, c + new Vector3(-0.22f, 0.07f, 0.2f), c + new Vector3(0.2f, 0.08f, 0.14f), 0.045f, 0.04f, 7, 0.01f, 1);
            mb.Tube(Surfaces.Beam, c + new Vector3(-0.18f, 0.09f, 0.1f), c + new Vector3(0.22f, 0.07f, 0.22f), 0.04f, 0.04f, 7, 0.01f, 2);
            for (int i = 0; i < 5; i++)
                mb.Blob(Surfaces.Fire, c + new Vector3(-0.14f + i * 0.07f, 0.17f + (i % 2) * 0.03f, 0.17f),
                    new Vector3(0.04f, 0.09f + (i % 3) * 0.03f, 0.04f), 0.4f, i, 2, false, 0.8f);
            // Fire irons and a pot on the hearth.
            mb.Tube(Surfaces.Iron, c + new Vector3(0.55f, 0.02f, 0.4f), c + new Vector3(0.52f, 0.5f, 0.34f), 0.01f, 0.01f, 4, 0f, 3);
            Lathe(mb, Surfaces.Iron, c + new Vector3(-0.52f, 0.04f, 0.44f), new[] { 0.06f, 0.09f, 0.085f, 0.07f }, new[] { 0f, 0.06f, 0.12f, 0.14f });
            var fire = AddLight(new Vector3(fx, 0.25f, z0 + 0.25f), new Color(1f, 0.56f, 0.24f), 2.2f, 6f, true, 0.22f);
            fire.shadowBias = 0.05f;
        }

        /// <summary>A shop counter in front of the keeper, with shelves of goods on the wall behind.</summary>
        void Counter(MeshBuilder mb, BuildingKind kind, int keeperX)
        {
            float x0 = keeperX - 1.42f, x1 = keeperX + 1.42f, cx = (x0 + x1) / 2f;
            mb.Box(Surfaces.Planks, new Vector3(cx, 0.24f, 1.62f), new Vector3(x1 - x0, 0.48f, 0.22f));
            mb.Box(Surfaces.Beam, new Vector3(cx, 0.5f, 1.6f), new Vector3(x1 - x0 + 0.06f, 0.04f, 0.32f));
            // Shelves on the back wall.
            for (int i = 0; i < 3; i++)
            {
                float y = 0.32f + i * 0.3f;
                mb.Box(Surfaces.Beam, new Vector3(cx, y, 0.64f), new Vector3(x1 - x0 - 0.4f, 0.03f, 0.26f));
                for (float x = x0 + 0.3f; x < x1 - 0.3f; x += 0.17f)
                {
                    float r = Noise.Hash(Mathf.RoundToInt(x * 10), i, seed);
                    var at = new Vector3(x, y + 0.015f, 0.62f);
                    switch (kind)
                    {
                        case BuildingKind.Weapons:
                            mb.Box(Surfaces.Steel, at + new Vector3(0, 0.12f, 0), new Vector3(0.03f, 0.24f, 0.008f));
                            mb.Box(Surfaces.Brass, at + new Vector3(0, 0.02f, 0), new Vector3(0.08f, 0.015f, 0.02f));
                            break;
                        case BuildingKind.Armor:
                            if (r < 0.5f) mb.Blob(Surfaces.Steel, at + new Vector3(0, 0.06f, 0), new Vector3(0.06f, 0.06f, 0.06f), 0.05f, i, 2, true);
                            break;
                        case BuildingKind.Magic:
                            if (r < 0.6f) mb.Box(Surfaces.Books, at + new Vector3(0, 0.08f + r * 0.03f, 0), new Vector3(0.12f, 0.16f + r * 0.06f, 0.14f));
                            else mb.Blob(Surfaces.Crystal, at + new Vector3(0, 0.05f, 0), new Vector3(0.03f, 0.05f, 0.03f), 0.1f, i, 2, true);
                            break;
                        case BuildingKind.Inn:
                            Lathe(mb, r < 0.5f ? Surfaces.Bottle : Surfaces.Brass, at, new[] { 0.03f, 0.035f, 0.03f, 0.012f, 0.012f }, new[] { 0f, 0.06f, 0.12f, 0.15f, 0.19f }, 8);
                            break;
                        default:
                            if (r < 0.35f) mb.Box(Surfaces.Cloth, at + new Vector3(0, 0.05f, 0), new Vector3(0.13f, 0.1f, 0.15f));
                            else if (r < 0.7f) Lathe(mb, Surfaces.Planks, at, new[] { 0.05f, 0.06f, 0.05f }, new[] { 0f, 0.07f, 0.14f }, 8);
                            else mb.Box(Surfaces.Linen, at + new Vector3(0, 0.04f, 0), new Vector3(0.12f, 0.08f, 0.12f));
                            break;
                    }
                }
            }
            for (int s = -1; s <= 1; s += 2)
                mb.Box(Surfaces.Beam, new Vector3(cx + s * ((x1 - x0) / 2f - 0.2f), 0.55f, 0.64f), new Vector3(0.04f, 1.1f, 0.26f));
        }

        void Altar(MeshBuilder mb, int x)
        {
            mb.Box(Surfaces.Hearth, new Vector3(x, 0.24f, 1.6f), new Vector3(1.3f, 0.48f, 0.45f));
            mb.Box(Surfaces.Linen, new Vector3(x, 0.49f, 1.6f), new Vector3(1.36f, 0.02f, 0.5f));
            mb.Box(Surfaces.Cloth, new Vector3(x, 0.36f, 1.86f), new Vector3(0.4f, 0.26f, 0.012f));
            Lathe(mb, Surfaces.Brass, new Vector3(x, 0.5f, 1.6f), new[] { 0.06f, 0.04f, 0.015f, 0.05f, 0.06f }, new[] { 0f, 0.02f, 0.1f, 0.18f, 0.22f });
            CandleGroup(mb, new Vector3(x - 0.5f, 0.5f, 1.6f), 3);
            CandleGroup(mb, new Vector3(x + 0.5f, 0.5f, 1.6f), 3);
        }

        void CandleGroup(MeshBuilder mb, Vector3 at, int count)
        {
            for (int i = 0; i < count; i++)
            {
                float a = i * 2.4f, r = i == 0 ? 0 : 0.06f;
                var p = at + new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                float tall = 0.08f + (i % 3) * 0.04f;
                Lathe(mb, Surfaces.Linen, p, new[] { 0.016f, 0.016f }, new[] { 0f, tall }, 8);
                mb.Blob(Surfaces.Fire, p + Vector3.up * (tall + 0.022f), new Vector3(0.008f, 0.02f, 0.008f), 0.1f, i, 1, false, 0.5f);
            }
            AddLight(at + Vector3.up * 0.25f, new Color(1f, 0.7f, 0.4f), 0.6f, 2.5f, false, 0.25f);
        }

        void Furniture(MeshBuilder mb, Prop p)
        {
            var c = new Vector3(p.X, 0, p.Z);
            int w = m.W;
            // Things on the back row stand against the wall.
            if (p.Z <= 1) c.z = 0.5f + 0.3f;
            bool sideWall = p.X <= 1 || p.X >= w - 2;
            float sx = p.X <= 1 ? -1 : 1;   // which side wall
            switch (p.Sprite)
            {
                case "bed":
                {
                    c.x = sideWall ? (p.X <= 1 ? 0.5f + 0.33f : w - 1.5f - 0.33f) : c.x;
                    c.z = p.Z;
                    mb.Box(Surfaces.Beam, c + new Vector3(0, 0.15f, 0), new Vector3(0.6f, 0.14f, 0.96f));
                    foreach (var (lx, lz) in new[] { (-0.27f, -0.45f), (0.27f, -0.45f), (-0.27f, 0.45f), (0.27f, 0.45f) })
                        mb.Box(Surfaces.Beam, c + new Vector3(lx, 0.12f, lz), new Vector3(0.06f, 0.24f, 0.06f));
                    mb.Box(Surfaces.Beam, c + new Vector3(0, 0.3f, -0.47f), new Vector3(0.6f, 0.42f, 0.05f));
                    mb.Box(Surfaces.Linen, c + new Vector3(0, 0.27f, 0.01f), new Vector3(0.54f, 0.1f, 0.9f));
                    mb.Box(Surfaces.Cloth, c + new Vector3(0, 0.325f, 0.14f), new Vector3(0.58f, 0.03f, 0.64f));
                    mb.Box(Surfaces.Cloth, c + new Vector3(sx * -0.3f, 0.24f, 0.14f), new Vector3(0.02f, 0.16f, 0.64f));
                    mb.Blob(Surfaces.Linen, c + new Vector3(0, 0.35f, -0.32f), new Vector3(0.2f, 0.05f, 0.1f), 0.1f, 4, 2, true);
                    break;
                }
                case "table":
                {
                    c.z = p.Z;
                    mb.Box(Surfaces.Planks, c + new Vector3(0, 0.46f, 0), new Vector3(0.72f, 0.05f, 0.56f));
                    foreach (var (lx, lz) in new[] { (-0.3f, -0.22f), (0.3f, -0.22f), (-0.3f, 0.22f), (0.3f, 0.22f) })
                        mb.Box(Surfaces.Beam, c + new Vector3(lx, 0.22f, lz), new Vector3(0.05f, 0.44f, 0.05f));
                    for (int s = -1; s <= 1; s += 2)
                    {
                        var stool = c + new Vector3(s * 0.5f, 0, 0.05f);
                        Lathe(mb, Surfaces.Planks, stool + Vector3.up * 0.25f, new[] { 0.13f, 0.13f }, new[] { 0f, 0.04f }, 10);
                        foreach (float a in new[] { 0.4f, 2.5f, 4.6f })
                            mb.Tube(Surfaces.Beam, stool + Vector3.up * 0.25f + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 0.07f,
                                stool + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 0.1f, 0.014f, 0.016f, 5, 0f, (int)(a * 10));
                    }
                    Lathe(mb, Surfaces.Brass, c + new Vector3(0.15f, 0.485f, 0.08f), new[] { 0.03f, 0.032f, 0.034f }, new[] { 0f, 0.05f, 0.09f }, 10, false);
                    Lathe(mb, Surfaces.Planks, c + new Vector3(-0.12f, 0.485f, -0.06f), new[] { 0.02f, 0.09f, 0.1f }, new[] { 0f, 0.02f, 0.035f }, 12, false);
                    CandleGroup(mb, c + new Vector3(0.02f, 0.485f, -0.15f), 1);
                    break;
                }
                case "barrel":
                {
                    c.z = p.Z;
                    Lathe(mb, Surfaces.Planks, c, new[] { 0.17f, 0.195f, 0.21f, 0.195f, 0.17f }, new[] { 0f, 0.12f, 0.25f, 0.38f, 0.5f });
                    foreach (float y in new[] { 0.06f, 0.44f })
                    {
                        float r = Mathf.Lerp(0.172f, 0.2f, Mathf.Abs(0.25f - Mathf.Abs(y - 0.25f)) / 0.25f) + 0.004f;
                        Lathe(mb, Surfaces.Iron, c + Vector3.up * (y - 0.02f), new[] { r, r }, new[] { 0f, 0.04f }, 16, false);
                    }
                    break;
                }
                case "weaponrack":
                {
                    mb.Box(Surfaces.Beam, c + new Vector3(0, 0.7f, -0.12f), new Vector3(0.75f, 0.06f, 0.06f));
                    mb.Box(Surfaces.Beam, c + new Vector3(0, 0.12f, -0.02f), new Vector3(0.75f, 0.06f, 0.14f));
                    for (int s = -1; s <= 1; s += 2) mb.Box(Surfaces.Beam, c + new Vector3(s * 0.36f, 0.4f, -0.1f), new Vector3(0.05f, 0.8f, 0.1f));
                    for (int i = 0; i < 4; i++)
                    {
                        float x = -0.24f + i * 0.16f;
                        bool axe = i == 2;
                        mb.Box(Surfaces.Cloth, c + new Vector3(x, 0.2f, -0.04f), new Vector3(0.025f, 0.12f, 0.025f));
                        mb.Box(Surfaces.Brass, c + new Vector3(x, 0.27f, -0.04f), new Vector3(0.1f, 0.02f, 0.03f));
                        if (axe)
                        {
                            mb.Box(Surfaces.Beam, c + new Vector3(x, 0.5f, -0.06f), new Vector3(0.025f, 0.6f, 0.025f));
                            mb.Box(Surfaces.Steel, c + new Vector3(x + 0.05f, 0.74f, -0.06f), new Vector3(0.1f, 0.12f, 0.01f));
                        }
                        else mb.Box(Surfaces.Steel, c + new Vector3(x, 0.52f, -0.06f), new Vector3(0.04f, 0.5f, 0.008f));
                    }
                    break;
                }
                case "armorstand":
                {
                    mb.Box(Surfaces.Beam, c + new Vector3(0, 0.02f, 0), new Vector3(0.34f, 0.04f, 0.34f));
                    mb.Tube(Surfaces.Beam, c, c + Vector3.up * 0.95f, 0.025f, 0.025f, 6, 0f, 1);
                    mb.Blob(Surfaces.Steel, c + new Vector3(0, 0.68f, 0), new Vector3(0.17f, 0.2f, 0.11f), 0.04f, 2, 3);
                    mb.Blob(Surfaces.Steel, c + new Vector3(-0.17f, 0.82f, 0), new Vector3(0.08f, 0.06f, 0.08f), 0.04f, 3, 2);
                    mb.Blob(Surfaces.Steel, c + new Vector3(0.17f, 0.82f, 0), new Vector3(0.08f, 0.06f, 0.08f), 0.04f, 4, 2);
                    mb.Blob(Surfaces.Steel, c + new Vector3(0, 1.0f, 0), new Vector3(0.08f, 0.09f, 0.09f), 0.03f, 5, 2, true);
                    mb.Box(Surfaces.Cloth, c + new Vector3(0, 0.45f, 0.02f), new Vector3(0.3f, 0.12f, 0.16f));
                    break;
                }
                case "bookshelf":
                {
                    c.z = 0.5f + 0.15f;
                    mb.Box(Surfaces.Planks, c + new Vector3(0, 0.55f, -0.13f), new Vector3(0.8f, 1.1f, 0.03f));
                    for (int s = -1; s <= 1; s += 2) mb.Box(Surfaces.Planks, c + new Vector3(s * 0.39f, 0.55f, 0), new Vector3(0.03f, 1.1f, 0.28f));
                    for (int i = 0; i < 5; i++) mb.Box(Surfaces.Planks, c + new Vector3(0, 0.03f + i * 0.26f, 0), new Vector3(0.78f, 0.03f, 0.28f));
                    for (int i = 0; i < 4; i++)
                        for (float x = -0.35f; x < 0.33f;)
                        {
                            float r = Noise.Hash(Mathf.RoundToInt(x * 100), i, seed + p.Sprite.Length);
                            float bw = 0.035f + r * 0.03f, bh = 0.16f + r * 0.06f;
                            mb.Box(Surfaces.Books, c + new Vector3(x + bw / 2f, 0.045f + i * 0.26f + bh / 2f, 0.01f), new Vector3(bw, bh, 0.2f));
                            x += bw + 0.004f;
                        }
                    break;
                }
                case "candles":
                {
                    c.z = p.Z <= 1 ? 0.85f : p.Z;
                    Lathe(mb, Surfaces.Brass, c, new[] { 0.12f, 0.05f, 0.02f, 0.02f, 0.18f, 0.18f }, new[] { 0f, 0.03f, 0.08f, 0.6f, 0.62f, 0.64f });
                    CandleGroup(mb, c + Vector3.up * 0.64f, 5);
                    break;
                }
            }
        }

        void ExitDoor(MeshBuilder mb, Vector3 e, Vector3 n, Vector3 along)
        {
            AxisBox(mb, Surfaces.DoorWood, e + n * 0.02f + Vector3.up * 0.5f, along, n, 0.6f, 1.0f, 0.04f);
            AxisBox(mb, Surfaces.Beam, e + n * 0.04f + Vector3.up * 1.03f, along, n, 0.78f, 0.07f, 0.06f);
            AxisBox(mb, Surfaces.Beam, e + n * 0.04f + Vector3.up * 0.5f + along * 0.34f, along, n, 0.07f, 1.0f, 0.06f);
            AxisBox(mb, Surfaces.Beam, e + n * 0.04f + Vector3.up * 0.5f - along * 0.34f, along, n, 0.07f, 1.0f, 0.06f);
            AxisBox(mb, Surfaces.Iron, e + n * 0.045f + Vector3.up * 0.82f, along, n, 0.5f, 0.04f, 0.01f);
            AxisBox(mb, Surfaces.Iron, e + n * 0.045f + Vector3.up * 0.18f, along, n, 0.5f, 0.04f, 0.01f);
            mb.Blob(Surfaces.Brass, e + n * 0.06f + Vector3.up * 0.5f + along * 0.2f, new Vector3(0.025f, 0.025f, 0.025f), 0f, 1, 1);
            // Daylight through the gaps round the door.
            AddLight(e + n * 0.3f + Vector3.up * 0.6f, new Color(0.75f, 0.84f, 1f), 0.3f, 2f, false, 0f);
        }
    }
}
