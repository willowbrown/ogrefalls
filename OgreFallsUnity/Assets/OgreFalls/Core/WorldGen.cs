// Ported from the raylib version (OgreFalls/WorldGen.cs). Pure game logic: no engine code.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OgreFalls
{
    /// <summary>
    /// Builds the overworld: two continents separated by an ocean channel, each with mountains,
    /// forests, lakes, rivers and beaches, plus two towns (one a port), a cavern and a dungeon,
    /// all linked by roads that bridge rivers and cut passes through mountains.
    /// </summary>
    static partial class WorldGen
    {
        /// <summary>
        /// W is the width of the two old continents (what the original generator lays out). The Shattered Isles are added
        /// east of them afterwards (WorldIsles.cs), so the finished world is WorldW wide, and the old lands come out exactly
        /// as they always did for a given seed.
        /// </summary>
        public const int W = 96, H = 64;
        public const int MainW = W;
        const float DesertThreshold = 0.5f;

        static readonly string[][] Names =
        {
            new[] { "Millbrook", "Saltmere", "Whisperhollow", "the Old Keep" },
            new[] { "Highcairn", "Thornwick", "Deepcrag", "Ogre Falls" },
        };

        static float Noise(float x, float y, int seed)
        {
            int xi = (int)MathF.Floor(x), yi = (int)MathF.Floor(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3 - 2 * fx);
            fy = fy * fy * (3 - 2 * fy);
            float a = Hashing.Rand01(xi, yi, seed), b = Hashing.Rand01(xi + 1, yi, seed);
            float c = Hashing.Rand01(xi, yi + 1, seed), d = Hashing.Rand01(xi + 1, yi + 1, seed);
            return (a + (b - a) * fx) + ((c + (d - c) * fx) - (a + (b - a) * fx)) * fy;
        }

        static float Fbm(float x, float y, int seed)
        {
            float s = 0, amp = 0.5f, f = 1, norm = 0;
            for (int i = 0; i < 4; i++)
            {
                s += Noise(x * f, y * f, seed + i * 31) * amp;
                norm += amp;
                amp *= 0.5f;
                f *= 2;
            }
            return s / norm;
        }

        static float Blob(float nx, float nz, float cx, float cz)
        {
            float dx = (nx - cx) / 0.19f, dz = (nz - cz) / 0.36f;
            return MathF.Exp(-(dx * dx + dz * dz));
        }

        static bool IsLand(Tile t) => t is Tile.Grass or Tile.Forest or Tile.Sand or Tile.Swamp or Tile.Desert or Tile.Tundra or Tile.Snow or Tile.Jungle or Tile.Ash or Tile.Lava;

        /// <summary>How hot and steamy a spot is: the far south of each continent, with a ragged edge.</summary>
        public static float Warmth(int x, int z, int seed) =>
            (z / (float)H - 0.64f) * 3.2f + (Fbm(x * 0.12f + 900, z * 0.12f + 900, seed + 23) - 0.5f) * 0.9f;

        /// <summary>How cold a spot is: the far north of each continent is cold, with a ragged edge.</summary>
        public static float Coldness(int x, int z, int seed) =>
            (0.34f - z / (float)H) * 3.2f + (Fbm(x * 0.12f + 700, z * 0.12f + 700, seed + 19) - 0.5f) * 0.9f;
        /// <summary>0 = the west, 1 = the east (the land of the ogres), 2 = the Shattered Isles.</summary>
        public static int ContinentOf(int x) => x >= W ? 2 : x < W / 2 ? 0 : 1;

        public static GameMap Overworld(int seed)
        {
            var rng = new Random(seed);
            var m = new GameMap { Key = "world", Name = "The Wilds", Style = MapStyle.Outdoor, Edge = Tile.Ocean, Tier = 1 };
            m.Init(W, H, Tile.Ocean);

            var height = new float[W, H];
            for (int x = 0; x < W; x++)
                for (int z = 0; z < H; z++)
                {
                    float nx = x / (float)W, nz = z / (float)H;
                    float h = MathF.Max(Blob(nx, nz, 0.27f, 0.5f), Blob(nx, nz, 0.73f, 0.5f)) + (Fbm(x * 0.09f, z * 0.09f, seed) - 0.5f) * 0.8f;
                    height[x, z] = h;
                    bool land = h > 0.45f && MathF.Abs(nx - 0.5f) > 0.06f && x > 2 && z > 2 && x < W - 3 && z < H - 3;
                    m.T[x, z] = land ? Tile.Grass : Tile.Ocean;
                }

            KeepLargestLandmass(m, 0, W / 2);
            KeepLargestLandmass(m, W / 2, W);

            for (int x = 0; x < W; x++)
                for (int z = 0; z < H; z++)
                {
                    if (m.T[x, z] != Tile.Grass) continue;
                    if (Fbm(x * 0.13f + 100, z * 0.13f, seed + 7) > 0.6f && height[x, z] > 0.62f) m.T[x, z] = Tile.Mountain;
                    else if (Fbm(x * 0.11f + 50, z * 0.11f + 50, seed + 3) > 0.55f) m.T[x, z] = Tile.Forest;
                }

            for (int c = 0; c < 2; c++)
            {
                for (int i = 0; i < 2; i++) Lake(m, rng, c);
                for (int i = 0; i < 2; i++) River(m, rng, c);
            }

            // Swamps: boggy ground in the low land around lakes and rivers. Uses only noise, never the
            // random generator, so towns, caves and dungeons in an existing save stay where they were.
            for (int x = 0; x < W; x++)
                for (int z = 0; z < H; z++)
                {
                    if (m.T[x, z] is not (Tile.Grass or Tile.Forest)) continue;
                    bool nearWater = false;
                    for (int dx = -3; dx <= 3 && !nearWater; dx++)
                        for (int dz = -3; dz <= 3; dz++)
                            if (m.Get(x + dx, z + dz) == Tile.Water) { nearWater = true; break; }
                    if (nearWater && Fbm(x * 0.16f + 300, z * 0.16f + 300, seed + 13) > 0.53f && height[x, z] < 0.75f) m.T[x, z] = Tile.Swamp;
                }

            // The cold north: tundra along its edge, deep snow further in. Noise only, like the swamps.
            for (int x = 0; x < W; x++)
                for (int z = 0; z < H; z++)
                {
                    if (m.T[x, z] is not (Tile.Grass or Tile.Swamp)) continue;
                    float cold = Coldness(x, z, seed);
                    if (cold > 0.22f) m.T[x, z] = Tile.Snow;
                    else if (cold > 0f) m.T[x, z] = Tile.Tundra;
                }

            // Jungle: the hot south, where forest and meadow grow thick and tangled. Noise only, like the swamps.
            for (int x = 0; x < W; x++)
                for (int z = 0; z < H; z++)
                    if (m.T[x, z] is Tile.Grass or Tile.Forest && Warmth(x, z, seed) > 0f) m.T[x, z] = Tile.Jungle;

            // Deserts: open plains far from any water. Noise only, like the swamps.
            for (int x = 0; x < W; x++)
                for (int z = 0; z < H; z++)
                {
                    if (m.T[x, z] != Tile.Grass) continue;
                    bool dry = true;
                    for (int dx = -3; dx <= 3 && dry; dx++)
                        for (int dz = -3; dz <= 3; dz++)
                            if (m.Get(x + dx, z + dz) is Tile.Water or Tile.Ocean or Tile.Swamp or Tile.Snow or Tile.Tundra or Tile.Jungle) { dry = false; break; }
                    if (dry && Fbm(x * 0.09f + 500, z * 0.09f + 500, seed + 17) > DesertThreshold) m.T[x, z] = Tile.Desert;
                }

            for (int c = 0; c < 2; c++) Volcano(m, c, seed);

            for (int x = 0; x < W; x++)
                for (int z = 0; z < H; z++)
                    if (IsLand(m.T[x, z]) && m.T[x, z] is not (Tile.Snow or Tile.Tundra or Tile.Ash or Tile.Lava) // frozen and burnt shores stay as they are
                        && Enumerable.Range(0, 4).Any(k => m.Get(x + Dirs.DX[k], z + Dirs.DZ[k]) == Tile.Ocean))
                        m.T[x, z] = Tile.Sand;

            for (int c = 0; c < 2; c++) PlaceSites(m, rng, c);

            // A town always gets open ground: any mountain or volcano within two tiles is levelled. No random numbers, so nothing else moves.
            foreach (var t in m.Places.Where(p => p.Kind == PlaceKind.Town))
            {
                float cold = Coldness(t.X, t.Z, seed);
                var ground = cold > 0.22f ? Tile.Snow : cold > 0f ? Tile.Tundra : Warmth(t.X, t.Z, seed) > 0f ? Tile.Jungle : Tile.Grass;
                for (int dx = -2; dx <= 2; dx++) for (int dz = -2; dz <= 2; dz++)
                    { var o = m.Get(t.X + dx, t.Z + dz); if (o == Tile.Mountain) m.T[t.X + dx, t.Z + dz] = ground; else if (o == Tile.Volcano) m.T[t.X + dx, t.Z + dz] = Tile.Ash; }
            }

            foreach (var p in m.Places.Where(p => p.Kind == PlaceKind.Town && p.IsPort))
                m.Npcs.Add(new Npc
                {
                    Role = NpcRole.Ferryman, Name = "Ferryman", Sprite = "ferryman", Port = p,
                    X = p.DockX, Z = p.DockZ, From = new(p.DockX, p.DockZ), To = new(p.DockX, p.DockZ),
                });

            for (int i = 0; i < 50; i++) SpawnWild(m, rng, -1, -1, 7);
            if (!SkipIsles) AddIsles(m, seed);   // last, with its own random numbers, so nothing above changes (WorldIsles.cs)
            return m;
        }

        /// <summary>
        /// Danger level of an overworld tile: rises with distance from the safe town of each continent
        /// (Millbrook in the west, the port of Thornwick where you land in the east).
        /// </summary>
        public static int DangerAt(GameMap world, int x, int z)
        {
            int c = ContinentOf(x);
            var safe = world.Places.First(p => p.Continent == c && p.Kind == PlaceKind.Town && (c == 0 ? p.IsHome : p.IsPort));
            int d = Math.Abs(safe.X - x) + Math.Abs(safe.Z - z);
            return c switch { 0 => Math.Min(6, 1 + d / 8), 1 => Math.Min(14, 7 + d / 7), _ => Math.Min(22, 15 + d / 7) };
        }

        public static Habitat HabitatAt(GameMap world, int x, int z)
        {
            var t = world.Get(x, z);
            if (t == Tile.Swamp) return Habitat.Swamp;
            if (t == Tile.Desert) return Habitat.Desert;
            if (t is Tile.Snow or Tile.Tundra) return Habitat.Cold;
            if (t == Tile.Jungle) return Habitat.Jungle;
            if (t is Tile.Ash or Tile.Lava) return Habitat.Volcanic;
            if (t == Tile.Forest) return Habitat.Forest;
            if (t == Tile.Sand) return Habitat.Coast;
            for (int dx = -2; dx <= 2; dx++)
                for (int dz = -2; dz <= 2; dz++)
                    if (world.Get(x + dx, z + dz) == Tile.Mountain) return Habitat.Highland;
            return Habitat.Plains;
        }

        /// <summary>Adds one creature suited to the terrain and danger zone, away from towns and the player.</summary>
        public static void SpawnWild(GameMap world, Random rng, int px, int pz, int minPlayerDist, int onlyContinent = -1, int maxPlayerDist = 0)
        {
            var (x, z) = world.RandomTile(rng, (x, z) =>
                (onlyContinent < 0 || ContinentOf(x) == onlyContinent) &&
                world.T[x, z] is Tile.Grass or Tile.Forest or Tile.Sand or Tile.Swamp or Tile.Desert or Tile.Tundra or Tile.Snow or Tile.Jungle or Tile.Ash &&
                world.Places.All(p => Math.Abs(p.X - x) + Math.Abs(p.Z - z) > 6) &&
                (px < 0 || Math.Abs(px - x) + Math.Abs(pz - z) >= minPlayerDist) &&
                (maxPlayerDist <= 0 || px < 0 || Math.Abs(px - x) + Math.Abs(pz - z) <= maxPlayerDist) &&
                !world.Enemies.Any(e => e.X == x && e.Z == z));
            if (x < 0) return;
            int danger = DangerAt(world, x, z);
            // The Ember Witch's raiders land on every island, in twos and threes; most of all on green Saltspray.
            var here = HabitatAt(world, x, z);
            if (ContinentOf(x) == 2 && rng.NextDouble() < (here is Habitat.Cold or Habitat.Volcanic ? 0.1 : 0.35))
            {
                var raider = Bestiary.Defs["raider"];
                int rb = Math.Max(0, danger - raider.Level);
                world.Enemies.Add(Bestiary.Make(raider, x, z, rb));
                for (int k = 0, more = rng.Next(1, 3); k < 4 && more > 0; k++)
                {
                    int wx = x + Dirs.DX[k], wz = z + Dirs.DZ[k];
                    if (!world.Walkable(wx, wz) || world.Enemies.Any(e => e.X == wx && e.Z == wz)) continue;
                    world.Enemies.Add(Bestiary.Make(raider, wx, wz, rb));
                    more--;
                }
                return;
            }
            // Rimeholm's own creatures: ice wolves hunt in packs, frost wisps drift over the snow, yetis prowl alone (the Shattered Isles).
            if (ContinentOf(x) == 2 && here == Habitat.Cold && rng.NextDouble() < 0.6)
            {
                int roll = rng.Next(6);
                bool wisp = roll < 2, yeti = roll == 2;
                var kind = Bestiary.Defs[yeti ? "yeti" : wisp ? "frostwisp" : "icewolf"];
                int bonus = Math.Max(0, danger - kind.Level);
                world.Enemies.Add(Bestiary.Make(kind, x, z, bonus));
                if (!wisp && !yeti)
                    for (int k = 0, more = rng.Next(1, 3); k < 4 && more > 0; k++)
                    {
                        int wx = x + Dirs.DX[k], wz = z + Dirs.DZ[k];
                        if (!world.Walkable(wx, wz) || world.Enemies.Any(e => e.X == wx && e.Z == wz)) continue;
                        world.Enemies.Add(Bestiary.Make(kind, wx, wz, bonus));
                        more--;
                    }
                return;
            }
            // Cinderreach's and Mount Kharun's: ash imps flit over the ash, lava hounds run in pairs.
            if (ContinentOf(x) == 2 && HabitatAt(world, x, z) == Habitat.Volcanic && rng.NextDouble() < 0.6)
            {
                bool imp = rng.Next(2) == 0;
                var kind = Bestiary.Defs[imp ? "ashimp" : "lavahound"];
                int bonus = Math.Max(0, danger - kind.Level);
                world.Enemies.Add(Bestiary.Make(kind, x, z, bonus));
                if (!imp)
                    for (int k = 0; k < 4; k++)
                    {
                        int wx = x + Dirs.DX[k], wz = z + Dirs.DZ[k];
                        if (!world.Walkable(wx, wz) || world.Enemies.Any(e => e.X == wx && e.Z == wz)) continue;
                        world.Enemies.Add(Bestiary.Make(kind, wx, wz, bonus));
                        break;
                    }
                return;
            }
            // No creature of the wilds is above level 14, so the Isles' are the toughest kinds, grown stronger still.
            var def = Bestiary.ForWild(HabitatAt(world, x, z), Math.Min(danger, 14), rng);
            world.Enemies.Add(Bestiary.Make(def, x, z, danger > 14 ? Math.Max(0, danger - def.Level - 1) : 0));
        }

        /// <summary>
        /// Adds a creature of one of <paramref name="species"/> (the kinds an open hunting task names), on the right ground,
        /// within reach of the player. Only the Isles' own kinds (ice wolves, yetis, raiders) are made this way; the
        /// others turn up on their own. Returns false if there was nowhere to put one.
        /// </summary>
        public static bool SpawnHunted(GameMap world, Random rng, string[] species, int px, int pz, int minPlayerDist, int onlyContinent, int maxPlayerDist)
        {
            var key = species.Where(k => k is "icewolf" or "yeti" or "raider").OrderBy(_ => rng.Next()).FirstOrDefault();
            if (key == null) return false;
            var (x, z) = world.RandomTile(rng, (x, z) =>
                ContinentOf(x) == onlyContinent &&
                world.T[x, z] is Tile.Grass or Tile.Forest or Tile.Sand or Tile.Tundra or Tile.Snow or Tile.Ash &&
                (key == "raider" || HabitatAt(world, x, z) == Habitat.Cold) &&
                world.Places.All(p => Math.Abs(p.X - x) + Math.Abs(p.Z - z) > 6) &&
                Math.Abs(px - x) + Math.Abs(pz - z) >= minPlayerDist && Math.Abs(px - x) + Math.Abs(pz - z) <= maxPlayerDist &&
                !world.Enemies.Any(e => e.X == x && e.Z == z));
            if (x < 0) return false;
            var kind = Bestiary.Defs[key];
            int bonus = Math.Max(0, DangerAt(world, x, z) - kind.Level);
            world.Enemies.Add(Bestiary.Make(kind, x, z, bonus));
            if (key != "yeti")   // wolves and raiders come in twos and threes
                for (int k = 0, more = rng.Next(1, 3); k < 4 && more > 0; k++)
                {
                    int wx = x + Dirs.DX[k], wz = z + Dirs.DZ[k];
                    if (!world.Walkable(wx, wz) || world.Enemies.Any(e => e.X == wx && e.Z == wz)) continue;
                    world.Enemies.Add(Bestiary.Make(kind, wx, wz, bonus));
                    more--;
                }
            return true;
        }

        static void KeepLargestLandmass(GameMap m, int x0, int x1)
        {
            var comp = new int[W, H];
            int id = 0, best = -1, bestSize = 0;
            for (int x = x0; x < x1; x++)
                for (int z = 0; z < H; z++)
                {
                    if (m.T[x, z] == Tile.Ocean || comp[x, z] != 0) continue;
                    id++;
                    int size = 0;
                    var q = new Queue<(int, int)>();
                    q.Enqueue((x, z));
                    comp[x, z] = id;
                    while (q.Count > 0)
                    {
                        var (cx, cz) = q.Dequeue();
                        size++;
                        for (int k = 0; k < 4; k++)
                        {
                            int nx = cx + Dirs.DX[k], nz = cz + Dirs.DZ[k];
                            if (nx < x0 || nx >= x1 || !m.In(nx, nz) || m.T[nx, nz] == Tile.Ocean || comp[nx, nz] != 0) continue;
                            comp[nx, nz] = id;
                            q.Enqueue((nx, nz));
                        }
                    }
                    if (size > bestSize) { bestSize = size; best = id; }
                }
            for (int x = x0; x < x1; x++)
                for (int z = 0; z < H; z++)
                    if (comp[x, z] != best) m.T[x, z] = Tile.Ocean;
        }

        static (int x, int z) RandomLand(GameMap m, Random rng, int continent, Func<int, int, bool> ok) =>
            m.RandomTile(rng, (x, z) => ContinentOf(x) == continent && IsLand(m.T[x, z]) && ok(x, z));

        static bool NearOcean(GameMap m, int x, int z, int r)
        {
            for (int dx = -r; dx <= r; dx++)
                for (int dz = -r; dz <= r; dz++)
                    if (m.Get(x + dx, z + dz) == Tile.Ocean) return true;
            return false;
        }

        static void Lake(GameMap m, Random rng, int c)
        {
            var (lx, lz) = RandomLand(m, rng, c, (x, z) => !NearOcean(m, x, z, 4));
            if (lx < 0) return;
            int r = rng.Next(1, 4);
            for (int dx = -r; dx <= r; dx++)
                for (int dz = -r; dz <= r; dz++)
                    if (dx * dx + dz * dz <= r * r + 1 && IsLand(m.Get(lx + dx, lz + dz)))
                        m.T[lx + dx, lz + dz] = Tile.Water;
        }

        static void River(GameMap m, Random rng, int c)
        {
            var (x, z) = RandomLand(m, rng, c, (x, z) => Enumerable.Range(0, 4).Any(k => m.Get(x + Dirs.DX[k], z + Dirs.DZ[k]) == Tile.Mountain));
            if (x < 0) return;

            int tx = -1, tz = -1, best = int.MaxValue;
            for (int ox = 0; ox < W; ox++)
                for (int oz = 0; oz < H; oz++)
                    if (m.T[ox, oz] == Tile.Ocean && ContinentOf(ox) == c)
                    {
                        int d = Math.Abs(ox - x) + Math.Abs(oz - z);
                        if (d < best) { best = d; tx = ox; tz = oz; }
                    }
            if (tx < 0) return;

            for (int step = 0; step < 140; step++)
            {
                if (m.T[x, z] == Tile.Ocean) return;
                if (IsLand(m.T[x, z])) m.T[x, z] = Tile.Water;
                int dx = Math.Sign(tx - x), dz = Math.Sign(tz - z);
                bool alongX = Math.Abs(tx - x) >= Math.Abs(tz - z);
                if (rng.NextDouble() < 0.3) alongX = !alongX;
                int nx = x, nz = z;
                if (alongX && dx != 0) nx += dx;
                else if (dz != 0) nz += dz;
                else nx += dx;
                if (rng.NextDouble() < 0.15) { if (alongX) nz += rng.Next(-1, 2); else nx += rng.Next(-1, 2); }
                if (!m.In(nx, nz) || m.T[nx, nz] == Tile.Mountain) { nx = x + rng.Next(-1, 2); nz = z + rng.Next(-1, 2); }
                if (!m.In(nx, nz)) return;
                x = nx; z = nz;
            }
        }

        /// <summary>
        /// One volcano per continent, rising out of its mountains: a 3x3 block of cone, a ring of ash
        /// wasteland around it, and a few lava flows running down from it. Chosen by hashing, not the
        /// random generator, so towns, caves and dungeons in an existing save stay where they were.
        /// </summary>
        static void Volcano(GameMap m, int c, int seed)
        {
            int bx = -1, bz = -1;
            float best = -1;
            for (int x = 5; x < W - 5; x++)
                for (int z = 5; z < H - 5; z++)
                {
                    if (ContinentOf(x) != c || m.T[x, z] != Tile.Mountain) continue;
                    int mountains = 0;
                    bool ok = true;
                    for (int dx = -2; dx <= 2; dx++)
                        for (int dz = -2; dz <= 2; dz++)
                        {
                            var t = m.Get(x + dx, z + dz);
                            if (t == Tile.Mountain) mountains++;
                            if (Math.Abs(dx) <= 1 && Math.Abs(dz) <= 1 && t is not Tile.Mountain && !IsLand(t)) ok = false;
                            if (Tiles.IsWater(t) || ContinentOf(x + dx) != c) ok = false;
                        }
                    if (!ok) continue;
                    float score = mountains + Hashing.Rand01(x, z, seed + 29) * 6f;
                    if (score > best) { best = score; bx = x; bz = z; }
                }
            if (bx < 0) return;

            // Ash first, so the cone and the lava can be laid over it.
            for (int dx = -5; dx <= 5; dx++)
                for (int dz = -5; dz <= 5; dz++)
                {
                    int x = bx + dx, z = bz + dz;
                    if (!m.In(x, z) || dx * dx + dz * dz > 22 - (int)(Hashing.Rand01(x, z, seed + 30) * 6)) continue;
                    if (IsLand(m.T[x, z])) m.T[x, z] = Tile.Ash;
                }
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                    m.T[bx + dx, bz + dz] = Tile.Volcano;

            // Three lava flows running out from the foot of the cone.
            int first = (int)(Hashing.Rand01(bx, bz, seed + 31) * 4);
            for (int f = 0; f < 3; f++)
            {
                int d = (first + f) % 4, x = bx + Dirs.DX[d] * 2, z = bz + Dirs.DZ[d] * 2;
                int len = 3 + (int)(Hashing.Rand01(bx + f, bz, seed + 32) * 3);
                for (int s = 0; s < len; s++)
                {
                    if (!m.In(x, z) || m.T[x, z] is not (Tile.Ash or Tile.Mountain)) break;
                    if (m.T[x, z] == Tile.Ash) m.T[x, z] = Tile.Lava;
                    if (Hashing.Rand01(x, z, seed + 33) < 0.3f) { int side = Hashing.Rand01(z, x, seed + 34) < 0.5f ? 1 : 3; x += Dirs.DX[(d + side) % 4]; z += Dirs.DZ[(d + side) % 4]; }
                    else { x += Dirs.DX[d]; z += Dirs.DZ[d]; }
                }
            }
        }

        static Place AddPlace(GameMap m, string name, PlaceKind kind, int x, int z, int continent)
        {
            var p = new Place { Index = m.Places.Count, Name = name, Kind = kind, X = x, Z = z, Continent = continent };
            m.Places.Add(p);
            m.T[x, z] = kind switch { PlaceKind.Town => Tile.TownSite, PlaceKind.Cave => Tile.CaveSite, _ => Tile.DungeonSite };
            return p;
        }

        static void PlaceSites(GameMap m, Random rng, int c)
        {
            int toward = c == 0 ? 1 : -1; // direction of the channel between the continents
            var names = Names[c];

            // Port: a coastal tile facing the other continent with solid land behind it.
            (int x, int z) dock = (-1, -1);
            int bestScore = int.MaxValue;
            for (int x = 0; x < W; x++)
                for (int z = 4; z < H - 4; z++)
                {
                    if (ContinentOf(x) != c || !IsLand(m.T[x, z]) || m.Get(x + toward, z) != Tile.Ocean) continue;
                    bool solid = true;
                    for (int k = 1; k <= 4; k++)
                        if (!IsLand(m.Get(x - toward * k, z)) && m.Get(x - toward * k, z) is not (Tile.Mountain or Tile.Volcano)) solid = false;
                    if (!solid) continue;
                    int score = Math.Abs(z - H / 2) * 4 + rng.Next(12);
                    if (score < bestScore) { bestScore = score; dock = (x, z); }
                }
            if (dock.x < 0) throw new InvalidOperationException("no port site"); // regenerated by caller
            for (int k = 1; k <= 2; k++) m.T[dock.x - toward * k, dock.z] = Tile.Road;
            var port = AddPlace(m, names[1], PlaceKind.Town, dock.x - toward * 3, dock.z, c);
            port.IsPort = true;
            port.DockX = dock.x; port.DockZ = dock.z;
            port.ShipX = dock.x + toward; port.ShipZ = dock.z;
            port.LandX = dock.x - toward; port.LandZ = dock.z;
            m.T[dock.x, dock.z] = Tile.Dock;

            Place Site(string name, PlaceKind kind, int minDist, Func<int, int, bool> extra)
            {
                for (int relax = 0; relax < 12; relax++)
                {
                    int need = Math.Max(3, minDist - relax * 2);
                    var (x, z) = RandomLand(m, rng, c, (x, z) =>
                        extra(x, z) && !NearOcean(m, x, z, 1) &&
                        m.Places.All(p => Math.Abs(p.X - x) + Math.Abs(p.Z - z) >= need));
                    if (x >= 0) return AddPlace(m, name, kind, x, z, c);
                    extra = (_, _) => true;
                }
                throw new InvalidOperationException("no site for " + name);
            }

            var home = Site(names[0], PlaceKind.Town, 16, (_, _) => true);
            home.IsHome = c == 0;
            var cave = Site(names[2], PlaceKind.Cave, 12, (x, z) => Enumerable.Range(0, 4).Any(k => m.Get(x + Dirs.DX[k], z + Dirs.DZ[k]) is Tile.Mountain or Tile.Volcano));
            cave.Levels = 2;
            cave.Tier = c == 0 ? 3 : 10;   // danger level of the first floor
            var dungeon = Site(names[3], PlaceKind.Dungeon, 14, (_, _) => true);
            dungeon.Levels = c == 0 ? 3 : 4;
            dungeon.Tier = c == 0 ? 5 : 13;
            dungeon.IsFinal = c == 1;

            BuildRoad(m, port.X, port.Z, home.X, home.Z);
            BuildRoad(m, home.X, home.Z, cave.X, cave.Z);
            BuildRoad(m, home.X, home.Z, dungeon.X, dungeon.Z);
        }

        static int Cost(Tile t) => t switch
        {
            Tile.Ocean or Tile.Dock or Tile.Volcano => -1,
            Tile.Lava => 25,
            Tile.Ash => 2,
            Tile.Water => 14,
            Tile.Mountain => 10,
            Tile.Forest => 3,
            Tile.Swamp => 4,
            Tile.Desert => 2,
            Tile.Tundra => 2,
            Tile.Snow => 3,
            Tile.Jungle => 3,
            Tile.Road or Tile.Bridge => 1,
            _ => 2,
        };

        /// <summary>A* between two sites; rivers and lakes on the way become bridges, mountains become passes.</summary>
        static void BuildRoad(GameMap m, int ax, int az, int bx, int bz)
        {
            int W = m.W, H = m.H;   // the old lands, or the whole wider world for the Isles
            var g = new int[W * H];
            var from = new int[W * H];
            Array.Fill(g, int.MaxValue);
            Array.Fill(from, -1);
            int start = az * W + ax, goal = bz * W + bx;
            var open = new PriorityQueue<int, int>();
            g[start] = 0;
            open.Enqueue(start, 0);
            while (open.TryDequeue(out int cur, out _))
            {
                if (cur == goal) break;
                int cx = cur % W, cz = cur / W;
                for (int k = 0; k < 4; k++)
                {
                    int nx = cx + Dirs.DX[k], nz = cz + Dirs.DZ[k];
                    if (!m.In(nx, nz)) continue;
                    int n = nz * W + nx;
                    int cost = n == goal ? 1 : Cost(m.T[nx, nz]);
                    if (cost < 0) continue;
                    int ng = g[cur] + cost;
                    if (ng >= g[n]) continue;
                    g[n] = ng;
                    from[n] = cur;
                    open.Enqueue(n, ng + Math.Abs(nx - bx) + Math.Abs(nz - bz));
                }
            }
            if (from[goal] < 0) return;
            for (int at = from[goal]; at != start && at >= 0; at = from[at])
            {
                int x = at % W, z = at / W;
                var t = m.T[x, z];
                if (t == Tile.Water) m.T[x, z] = Tile.Bridge;
                else if (t is Tile.Grass or Tile.Forest or Tile.Sand or Tile.Mountain or Tile.Swamp or Tile.Desert or Tile.Tundra or Tile.Snow or Tile.Jungle or Tile.Ash or Tile.Lava) m.T[x, z] = Tile.Road;
            }
        }
    }
}
