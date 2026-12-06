// Ported from the raylib version (OgreFalls/Underground.cs). Pure game logic: no engine code.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OgreFalls
{
    /// <summary>Cavern levels (cellular automata) and dungeon levels (rooms and corridors).</summary>
    static class Underground
    {
        public static string Region(Place p) => (p.Continent, p.Kind) switch
        {
            (0, PlaceKind.Cave) => "westcave",
            (0, _) => "keep",
            (1, PlaceKind.Cave) => "eastcave",
            (2, PlaceKind.Cave) => "icewell",   // the Shattered Isles
            (2, _) when p.Island == WorldGen.Cinderreach => "obsidian",
            (2, _) when p.Island == WorldGen.Kharun => "forge",
            _ => "falls",
        };

        public static string BossKey(Place p) => Bestiary.LairBoss(Region(p));

        /// <summary>
        /// The Titan's Forge, bottom floor: three fire crystals stand around the Ember Witch, a few steps from her, spread
        /// out. While they burn she can step between them, and once she's desperate they wake the titan's fists.
        /// </summary>
        static void AddFireCrystals(GameMap m, Random rng)
        {
            var picked = new List<(int x, int z)>();
            for (int ring = 3; ring <= 6 && picked.Count < 3; ring++)
            {
                float turn = (float)rng.NextDouble() * MathT.Tau;
                for (int i = 0; i < 24 && picked.Count < 3; i++)
                {
                    float a = turn + i * MathT.Tau / 24;
                    int x = m.DownX + (int)MathF.Round(MathF.Cos(a) * ring), z = m.DownZ + (int)MathF.Round(MathF.Sin(a) * ring);
                    if (!m.In(x, z) || !m.Walkable(x, z) || m.T[x, z] is Tile.StairsUp or Tile.StairsDown) continue;
                    if (!m.LineOfSight(m.DownX, m.DownZ, x, z)) continue;
                    if (picked.Any(p => Math.Abs(p.x - x) + Math.Abs(p.z - z) < 4)) continue;
                    picked.Add((x, z));
                }
            }
            foreach (var (x, z) in picked) m.Enemies.Add(Bestiary.Make(Bestiary.Defs["firecrystal"], x, z, 0));
        }

        public static GameMap Level(Place p, int level, string key, int seed)
        {
            var rng = new Random(seed);
            bool last = level == p.Levels;
            bool caveStyle = p.Kind == PlaceKind.Cave || p.IsFinal;
            var m = new GameMap
            {
                Key = key, Place = p, Level = level, Tier = p.Tier + level - 1,
                Name = p.Levels > 1 ? $"{Cap(p.Name)}, depth {level}" : Cap(p.Name),
                Style = caveStyle ? MapStyle.Cave : MapStyle.Dungeon,
                Edge = caveStyle ? Tile.CaveWall : Tile.DungeonWall,
            };
            var closets = new List<(int x, int z)>();
            if (caveStyle) Cave(m, rng, p.IsFinal);
            else Dungeon(m, rng, closets);

            m.T[m.UpX, m.UpZ] = Tile.StairsUp;
            if (!last) m.T[m.DownX, m.DownZ] = Tile.StairsDown;
            else m.Enemies.Add(Bestiary.Make(Bestiary.Defs[BossKey(p)], m.DownX, m.DownZ, 0)); // Game removes it if already slain
            if (last && Region(p) == "forge") AddFireCrystals(m, rng);   // Morvanna's fire crystals (her fight is in GameForge.cs)

            bool AwayFromStairs(int x, int z) => Math.Abs(x - m.UpX) + Math.Abs(z - m.UpZ) > 6;
            Bestiary.PopulateLair(m, rng, Region(p), 9 + level * 3, level - 1, AwayFromStairs, p.Continent == 2 ? m.Tier : 0);

            int id = 0;
            void Put(ItemKind k, int x, int z, int amount = 0)
            {
                if (x < 0) return;
                m.Items.Add(new Item { Id = id++, Kind = k, X = x, Z = z, Amount = amount });
            }
            bool FreeFloor(int x, int z) =>
                m.T[x, z] is Tile.CaveFloor or Tile.DungeonFloor && AwayFromStairs(x, z) && !m.Items.Any(i => i.X == x && i.Z == z);

            for (int i = rng.Next(3, 6); i > 0; i--) { var (x, z) = m.RandomTile(rng, FreeFloor); Put(ItemKind.Chest, x, z); }
            for (int i = rng.Next(1, 3); i > 0; i--) { var (x, z) = m.RandomTile(rng, FreeFloor); Put(ItemKind.Potion, x, z, 1); }
            for (int i = rng.Next(2, 5); i > 0; i--) { var (x, z) = m.RandomTile(rng, FreeFloor); Put(ItemKind.Gold, x, z, rng.Next(5, 15) * m.Tier); }
            { var (x, z) = m.RandomTile(rng, FreeFloor); Put(ItemKind.Arrows, x, z, 6); }
            foreach (var (cx, cz) in closets) Put(ItemKind.Chest, cx, cz);
            return m;
        }

        static string Cap(string s) => char.ToUpper(s[0]) + s[1..];

        // ------------------------------------------------------------------ caves

        static void Cave(GameMap m, Random rng, bool pools)
        {
            const int N = 46;
            m.Init(N, N, Tile.CaveWall);
            var open = new bool[N, N];
            for (int x = 1; x < N - 1; x++)
                for (int z = 1; z < N - 1; z++)
                    open[x, z] = rng.NextDouble() > 0.45;

            for (int it = 0; it < 5; it++)
            {
                var next = new bool[N, N];
                for (int x = 1; x < N - 1; x++)
                    for (int z = 1; z < N - 1; z++)
                    {
                        int walls = 0;
                        for (int dx = -1; dx <= 1; dx++)
                            for (int dz = -1; dz <= 1; dz++)
                                if ((dx != 0 || dz != 0) && !open[x + dx, z + dz]) walls++;
                        next[x, z] = walls < 5 && (walls < 4 || open[x, z]);
                    }
                open = next;
            }

            // Keep only the biggest connected cave.
            var comp = new int[N, N];
            int id = 0, best = 0, bestSize = 0;
            for (int x = 0; x < N; x++)
                for (int z = 0; z < N; z++)
                {
                    if (!open[x, z] || comp[x, z] != 0) continue;
                    id++;
                    int size = Flood(open, comp, x, z, id);
                    if (size > bestSize) { bestSize = size; best = id; }
                }
            for (int x = 0; x < N; x++)
                for (int z = 0; z < N; z++)
                    if (comp[x, z] == best) m.T[x, z] = Tile.CaveFloor;

            (m.UpX, m.UpZ) = m.RandomTile(rng, (x, z) => m.T[x, z] == Tile.CaveFloor);
            (m.DownX, m.DownZ) = Farthest(m, m.UpX, m.UpZ);

            if (!pools) return;
            int floorCount = bestSize;
            for (int i = 0; i < 8; i++)
            {
                var (px, pz) = m.RandomTile(rng, (x, z) => m.T[x, z] == Tile.CaveFloor &&
                    Math.Abs(x - m.UpX) + Math.Abs(z - m.UpZ) > 4 && Math.Abs(x - m.DownX) + Math.Abs(z - m.DownZ) > 4);
                if (px < 0) continue;
                int r = rng.Next(1, 3);
                var changed = new List<(int, int)>();
                for (int dx = -r; dx <= r; dx++)
                    for (int dz = -r; dz <= r; dz++)
                        if (dx * dx + dz * dz <= r * r && m.Get(px + dx, pz + dz) == Tile.CaveFloor)
                        {
                            m.T[px + dx, pz + dz] = Tile.Water;
                            changed.Add((px + dx, pz + dz));
                        }
                var d = m.DistanceMap(m.UpX, m.UpZ, 9999);
                int reach = 0;
                for (int x = 0; x < N; x++)
                    for (int z = 0; z < N; z++)
                        if (d[x, z] >= 0) reach++;
                if (d[m.DownX, m.DownZ] < 0 || reach < (floorCount - changed.Count) * 0.95f)
                    foreach (var (x, z) in changed) m.T[x, z] = Tile.CaveFloor;
                else floorCount -= changed.Count;
            }
        }

        static int Flood(bool[,] open, int[,] comp, int sx, int sz, int id)
        {
            int n = open.GetLength(0), size = 0;
            var q = new Queue<(int, int)>();
            q.Enqueue((sx, sz));
            comp[sx, sz] = id;
            while (q.Count > 0)
            {
                var (x, z) = q.Dequeue();
                size++;
                for (int k = 0; k < 4; k++)
                {
                    int nx = x + Dirs.DX[k], nz = z + Dirs.DZ[k];
                    if (nx < 0 || nz < 0 || nx >= n || nz >= n || !open[nx, nz] || comp[nx, nz] != 0) continue;
                    comp[nx, nz] = id;
                    q.Enqueue((nx, nz));
                }
            }
            return size;
        }

        static (int, int) Farthest(GameMap m, int sx, int sz)
        {
            var d = m.DistanceMap(sx, sz, 9999);
            int bx = sx, bz = sz, bd = -1;
            for (int x = 0; x < m.W; x++)
                for (int z = 0; z < m.H; z++)
                    if (d[x, z] > bd) { bd = d[x, z]; bx = x; bz = z; }
            return (bx, bz);
        }

        // ------------------------------------------------------------------ dungeons

        readonly struct Room   // a record struct in the raylib version; C# 9 has none
        {
            public readonly int X, Z, W, H;
            public Room(int x, int z, int w, int h) { X = x; Z = z; W = w; H = h; }
            public static bool operator ==(Room a, Room b) => a.X == b.X && a.Z == b.Z && a.W == b.W && a.H == b.H;
            public static bool operator !=(Room a, Room b) => !(a == b);
            public override bool Equals(object? o) => o is Room r && r == this;
            public override int GetHashCode() => HashCode.Combine(X, Z, W, H);
            public int CX => X + W / 2;
            public int CZ => Z + H / 2;
            public bool Overlaps(Room o, int pad) => X - pad < o.X + o.W && X + W + pad > o.X && Z - pad < o.Z + o.H && Z + H + pad > o.Z;
        }

        static void Dungeon(GameMap m, Random rng, List<(int, int)> closets)
        {
            const int N = 44;
            var rooms = new List<Room>();
            do
            {
                m.Init(N, N, Tile.DungeonWall);
                rooms.Clear();
                for (int attempt = 0; attempt < 300 && rooms.Count < 13; attempt++)
                {
                    int rw = rng.Next(4, 10), rh = rng.Next(4, 10);
                    var r = new Room(rng.Next(1, N - rw - 1), rng.Next(1, N - rh - 1), rw, rh);
                    if (rooms.Any(o => o.Overlaps(r, 1))) continue;
                    Fill(m, r.X, r.Z, r.W, r.H, Tile.DungeonFloor);
                    if (rooms.Count > 0) Corridor(m, rooms[^1].CX, rooms[^1].CZ, r.CX, r.CZ, rng);
                    rooms.Add(r);
                }
            } while (rooms.Count < 5);

            for (int i = 0; i < 3; i++)
            {
                var a = rooms[rng.Next(rooms.Count)];
                var b = rooms[rng.Next(rooms.Count)];
                if (a != b) Corridor(m, a.CX, a.CZ, b.CX, b.CZ, rng);
            }

            // Doors where a one-tile corridor meets a room.
            foreach (var r in rooms)
            {
                for (int x = r.X; x < r.X + r.W; x++) { TryDoor(m, x, r.Z - 1, true, rng); TryDoor(m, x, r.Z + r.H, true, rng); }
                for (int z = r.Z; z < r.Z + r.H; z++) { TryDoor(m, r.X - 1, z, false, rng); TryDoor(m, r.X + r.W, z, false, rng); }
            }

            // Secret closets behind a cracked wall.
            for (int attempt = 0, made = 0; attempt < 120 && made < 2; attempt++)
            {
                var r = rooms[rng.Next(1, rooms.Count)];
                int wx = rng.Next(r.X + 1, r.X + r.W - 1), wz = r.Z - 1;
                int cx = wx - 1, cz = wz - 3;
                if (rng.Next(2) == 0) { wz = r.Z + r.H; cz = wz + 1; }
                if (!AllWall(m, cx - 1, cz - 1, 5, 5)) continue;
                Fill(m, cx, cz, 3, 3, Tile.DungeonFloor);
                m.T[wx, wz] = Tile.Secret;
                closets.Add((cx + 1, cz + 1));
                made++;
            }

            // Spike traps.
            for (int i = 0, placed = 0; i < 400 && placed < 6; i++)
            {
                int x = rng.Next(N), z = rng.Next(N);
                if (m.T[x, z] != Tile.DungeonFloor || Math.Abs(x - rooms[0].CX) + Math.Abs(z - rooms[0].CZ) < 6) continue;
                if (closets.Any(c => Math.Abs(c.Item1 - x) <= 1 && Math.Abs(c.Item2 - z) <= 1)) continue;
                m.T[x, z] = Tile.TrapHidden;
                placed++;
            }

            m.UpX = rooms[0].CX; m.UpZ = rooms[0].CZ;
            m.DownX = rooms[^1].CX; m.DownZ = rooms[^1].CZ;
            m.T[m.DownX, m.DownZ] = Tile.DungeonFloor;
        }

        static void Fill(GameMap m, int x0, int z0, int w, int h, Tile t)
        {
            for (int x = x0; x < x0 + w; x++)
                for (int z = z0; z < z0 + h; z++)
                    m.T[x, z] = t;
        }

        static bool AllWall(GameMap m, int x0, int z0, int w, int h)
        {
            for (int x = x0; x < x0 + w; x++)
                for (int z = z0; z < z0 + h; z++)
                    if (!m.In(x, z) || m.T[x, z] != Tile.DungeonWall) return false;
            return true;
        }

        static void Corridor(GameMap m, int x1, int z1, int x2, int z2, Random rng)
        {
            if (rng.Next(2) == 0) { HLine(m, x1, x2, z1); VLine(m, z1, z2, x2); }
            else { VLine(m, z1, z2, x1); HLine(m, x1, x2, z2); }
        }

        static void HLine(GameMap m, int x1, int x2, int z)
        {
            for (int x = Math.Min(x1, x2); x <= Math.Max(x1, x2); x++) m.T[x, z] = Tile.DungeonFloor;
        }

        static void VLine(GameMap m, int z1, int z2, int x)
        {
            for (int z = Math.Min(z1, z2); z <= Math.Max(z1, z2); z++) m.T[x, z] = Tile.DungeonFloor;
        }

        static void TryDoor(GameMap m, int x, int z, bool horizontalEdge, Random rng)
        {
            if (m.Get(x, z) != Tile.DungeonFloor) return;
            bool narrow = horizontalEdge
                ? m.Get(x - 1, z) == Tile.DungeonWall && m.Get(x + 1, z) == Tile.DungeonWall
                : m.Get(x, z - 1) == Tile.DungeonWall && m.Get(x, z + 1) == Tile.DungeonWall;
            if (!narrow) return;
            for (int k = 0; k < 4; k++)
                if (m.Get(x + Dirs.DX[k], z + Dirs.DZ[k]) == Tile.Door) return;
            if (rng.NextDouble() < 0.5) m.T[x, z] = Tile.Door;
        }
    }
}
