// Ported from the raylib version (OgreFalls/WorldIsles.cs). Pure game logic: no engine code.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OgreFalls
{
    /// <summary>
    /// The Shattered Isles (expansion, step 1): four islands far east of the land of the ogres, reached by Captain Brannoc's
    /// ship from the eastern port once you hold the sea chart from the Ogre King's hoard.
    ///
    /// They are added to the east edge of the world map after the old continents are made, using random numbers of their
    /// own, so every old save's world comes out exactly as before, just with more sea (and the Isles) to the east.
    ///
    ///   Saltspray (west, where you land): green and windy, the harbour town of Gullhaven.
    ///   Rimeholm (north): snow and tundra, the town of Frostmere and the Icewell Caverns.
    ///   Mount Kharun (centre): the great volcano, and the Titan's Forge.
    ///   Cinderreach (south): ash fields and lava, the mining town of Emberwatch and the Obsidian Halls.
    ///
    /// Small boats link the islands: each has a jetty (a Landing) with a boatman.
    /// </summary>
    static partial class WorldGen
    {
        public const int IslesW = 48, WorldW = W + IslesW;
        public static bool SkipIsles;   // testing aid (--islestest): the world as it was before the Isles
        public const int Saltspray = 0, Rimeholm = 1, Kharun = 2, Cinderreach = 3;

        record IsleShape(string Name, float Cx, float Cz, float Rx, float Rz, int Dx, int Dz);

        // Where each island lies, how big it is, and which way its jetty faces (towards the middle of the isles).
        static readonly IsleShape[] Isles =
        {
            new("Saltspray", W + 8, 32, 5.5f, 8.5f, 1, 0),
            new("Rimeholm", W + 26, 11, 11f, 6f, 0, 1),
            new("Mount Kharun", W + 35, 32, 8f, 7f, -1, 0),
            new("Cinderreach", W + 26, 52, 11f, 6f, 0, -1),
        };

        public static string IsleName(int island) => Isles[island].Name;

        /// <summary>Each island's name, the middle of it, and its half-height in tiles (for naming them on the big map).</summary>
        public static IEnumerable<(string Name, float X, float Z, float HalfDepth)> IsleLabels => Isles.Select(i => (i.Name, i.Cx, i.Cz, i.Rz));

        static void AddIsles(GameMap m, int seed)
        {
            // Widen the world: the old lands stay where they are, with open sea to the east.
            var old = m.T;
            int ow = m.W;
            m.Init(WorldW, H, Tile.Ocean);
            for (int x = 0; x < ow; x++)
                for (int z = 0; z < H; z++)
                    m.T[x, z] = old[x, z];

            var rng = new Random(seed * 31 + 7919);
            var isle = new int[WorldW, H];
            for (int x = 0; x < WorldW; x++)
                for (int z = 0; z < H; z++)
                    isle[x, z] = -1;

            // The shapes: rounded, with ragged coasts.
            for (int i = 0; i < Isles.Length; i++)
            {
                var s = Isles[i];
                for (int x = W + 3; x < WorldW - 3; x++)
                    for (int z = 3; z < H - 3; z++)
                    {
                        float dx = (x - s.Cx) / s.Rx, dz = (z - s.Cz) / s.Rz;
                        float n = Fbm(x * 0.21f + 1300, z * 0.21f + 1300, seed + 41) - 0.5f;
                        if (dx * dx + dz * dz < 1f + n * 0.8f) { m.T[x, z] = Tile.Grass; isle[x, z] = i; }
                    }
                KeepLargestIsle(m, isle, i);
            }

            // What each island is like.
            for (int x = W; x < WorldW; x++)
                for (int z = 0; z < H; z++)
                {
                    int i = isle[x, z];
                    if (i < 0) continue;
                    var s = Isles[i];
                    float dx = (x - s.Cx) / s.Rx, dz = (z - s.Cz) / s.Rz, d = dx * dx + dz * dz;
                    float trees = Fbm(x * 0.15f + 1500, z * 0.15f + 1500, seed + 43);
                    float rock = Fbm(x * 0.17f + 1700, z * 0.17f + 1700, seed + 47);
                    switch (i)
                    {
                        case Saltspray:
                            if (trees > 0.56f) m.T[x, z] = Tile.Forest;
                            break;
                        case Rimeholm:
                            if (rock > 0.6f && d < 0.7f) m.T[x, z] = Tile.Mountain;
                            else if (trees > 0.58f) m.T[x, z] = Tile.Forest;   // snowy pines
                            else m.T[x, z] = Coldness(x, z, seed) > 0.22f ? Tile.Snow : Tile.Tundra;
                            break;
                        case Kharun:
                            m.T[x, z] = d < 0.3f || (d < 0.55f && rock > 0.5f) ? Tile.Mountain : Tile.Ash;
                            break;
                        case Cinderreach:
                            if (rock > 0.64f && d < 0.7f) m.T[x, z] = Tile.Mountain;
                            else if (trees > 0.66f) m.T[x, z] = Tile.Lava;
                            else m.T[x, z] = Tile.Ash;
                            break;
                    }
                }

            // Mount Kharun's cone, and lava running down from it.
            {
                var s = Isles[Kharun];
                int cx = (int)MathF.Round(s.Cx), cz = (int)MathF.Round(s.Cz);
                for (int dx = -1; dx <= 1; dx++)
                    for (int dz = -1; dz <= 1; dz++)
                        m.T[cx + dx, cz + dz] = Tile.Volcano;
                int first = rng.Next(4);
                for (int f = 0; f < 3; f++)
                {
                    int d = (first + f) % 4, x = cx + Dirs.DX[d] * 2, z = cz + Dirs.DZ[d] * 2;
                    for (int step = 0, len = 4 + rng.Next(3); step < len; step++)
                    {
                        if (!m.In(x, z) || isle[x, z] != Kharun || m.T[x, z] is not (Tile.Ash or Tile.Mountain)) break;
                        if (m.T[x, z] == Tile.Ash || step >= 2) m.T[x, z] = Tile.Lava;
                        if (rng.NextDouble() < 0.3) { int side = rng.Next(2) == 0 ? 1 : 3; x += Dirs.DX[(d + side) % 4]; z += Dirs.DZ[(d + side) % 4]; }
                        else { x += Dirs.DX[d]; z += Dirs.DZ[d]; }
                    }
                }
            }

            // Saltspray has beaches; the frozen and burnt islands keep their own shores.
            for (int x = W; x < WorldW; x++)
                for (int z = 0; z < H; z++)
                    if (isle[x, z] == Saltspray && m.T[x, z] is Tile.Grass or Tile.Forest
                        && Enumerable.Range(0, 4).Any(k => m.Get(x + Dirs.DX[k], z + Dirs.DZ[k]) == Tile.Ocean))
                        m.T[x, z] = Tile.Sand;

            // Gullhaven, the harbour, faces west towards the old lands. Captain Brannoc's ship ties up there.
            var (gx, gz, gdx, gdz) = FindJetty(m, isle, Saltspray, -1, 0, Isles[Saltspray].Cz, rng);
            for (int k = 1; k <= 2; k++) m.T[gx - gdx * k, gz - gdz * k] = Tile.Road;
            var gull = AddPlace(m, "Gullhaven", PlaceKind.Town, gx - gdx * 3, gz - gdz * 3, 2);
            gull.IsPort = true;
            gull.DockX = gx; gull.DockZ = gz;
            gull.ShipX = gx + gdx; gull.ShipZ = gz + gdz;
            gull.LandX = gx - gdx; gull.LandZ = gz - gdz;
            m.T[gx, gz] = Tile.Dock;

            // A jetty and a boatman on every island.
            for (int i = 0; i < Isles.Length; i++)
            {
                var s = Isles[i];
                float along = s.Dx != 0 ? s.Cz : s.Cx;
                var (jx, jz, jdx, jdz) = FindJetty(m, isle, i, s.Dx, s.Dz, along, rng);
                var l = new Landing
                {
                    Island = i, Name = s.Name, DockX = jx, DockZ = jz,
                    LandX = jx - jdx, LandZ = jz - jdz, BoatX = jx + jdx, BoatZ = jz + jdz,
                };
                m.T[jx, jz] = Tile.Dock;
                m.T[l.LandX, l.LandZ] = Tile.Road;
                m.Landings.Add(l);
                m.Npcs.Add(new Npc
                {
                    Role = NpcRole.Boatman, Name = "Boatman", Sprite = "ferryman", Landing = l,
                    X = jx, Z = jz, From = new(jx, jz), To = new(jx, jz),
                });
            }

            // Towns, caves and dungeons. (In this first part of the expansion only the towns are open: see EnterPlace.)
            Place Site(string name, PlaceKind kind, int i, int minDist, Func<int, int, bool> extra, Func<int, int, bool>? loose = null)
            {
                for (int relax = 0; relax < 8; relax++)
                {
                    int need = Math.Max(2, minDist - relax);
                    var (x, z) = m.RandomTile(rng, (x, z) => isle[x, z] == i && IsLand(m.T[x, z]) && m.T[x, z] != Tile.Lava
                        && !NearOcean(m, x, z, 1) && (relax >= 4 ? loose?.Invoke(x, z) ?? true : extra(x, z))
                        && m.Places.All(p => Math.Abs(p.X - x) + Math.Abs(p.Z - z) >= need)
                        && m.Landings.All(l => Math.Abs(l.DockX - x) + Math.Abs(l.DockZ - z) >= need));
                    if (x >= 0) { var p = AddPlace(m, name, kind, x, z, 2); p.Island = i; return p; }
                }
                // Never fails: the middle of every island is always land. Take the land tile nearest the middle.
                var c = Isles[i];
                int bx = (int)c.Cx, bz = (int)c.Cz, best = int.MaxValue;
                for (int x = W; x < WorldW; x++)
                    for (int z = 0; z < H; z++)
                    {
                        if (isle[x, z] != i || !IsLand(m.T[x, z]) || m.Places.Any(p => p.X == x && p.Z == z)) continue;
                        int d = Math.Abs(x - (int)c.Cx) + Math.Abs(z - (int)c.Cz);
                        if (d < best) { best = d; bx = x; bz = z; }
                    }
                var q = AddPlace(m, name, kind, bx, bz, 2);
                q.Island = i;
                return q;
            }
            bool ByRock(int x, int z) => Enumerable.Range(0, 4).Any(k => m.Get(x + Dirs.DX[k], z + Dirs.DZ[k]) is Tile.Mountain or Tile.Volcano);
            // Towns keep clear of rock so they sit in the open, not inside a mountain.
            bool InTheOpen(int x, int z) { for (int dx = -2; dx <= 2; dx++) for (int dz = -2; dz <= 2; dz++) if (m.Get(x + dx, z + dz) is Tile.Mountain or Tile.Volcano) return false; return true; }

            // Whatever the placement had to settle for, a town (and the Titan's Forge) always gets open ground: rock within two tiles is levelled.
            Place Clearing(Place t)
            {
                var ground = t.Island == Rimeholm ? (Coldness(t.X, t.Z, seed) > 0.22f ? Tile.Snow : Tile.Tundra) : Tile.Ash;
                for (int dx = -2; dx <= 2; dx++) for (int dz = -2; dz <= 2; dz++)
                    if (m.Get(t.X + dx, t.Z + dz) is Tile.Mountain or Tile.Volcano) m.T[t.X + dx, t.Z + dz] = ground;
                return t;
            }
            var frost = Clearing(Site("Frostmere", PlaceKind.Town, Rimeholm, 6, InTheOpen, (x, z) => !ByRock(x, z)));
            var icewell = Site("the Icewell Caverns", PlaceKind.Cave, Rimeholm, 7, ByRock);
            icewell.Levels = 3; icewell.Tier = 16;
            var ember = Clearing(Site("Emberwatch", PlaceKind.Town, Cinderreach, 6, InTheOpen, (x, z) => !ByRock(x, z)));
            var halls = Site("the Obsidian Halls", PlaceKind.Dungeon, Cinderreach, 7, (_, _) => true);
            halls.Levels = 4; halls.Tier = 19;
            // The forge keeps at least six tiles from the volcano (the island has no room for more), so the cone does not tower over it.
        bool AwayFromCone(int x, int z, float tiles) { var k = Isles[Kharun]; float ddx = x - MathF.Round(k.Cx), ddz = z - MathF.Round(k.Cz); return ddx * ddx + ddz * ddz >= tiles * tiles; }
        var forge = Clearing(Site("the Titan's Forge", PlaceKind.Dungeon, Kharun, 4, (x, z) => AwayFromCone(x, z, 6f)));
            forge.Levels = 5; forge.Tier = 22;
            // The forge gets a wider clearing still: mountains rise steeply, so rock four tiles off would still tower over it. The volcano cone stays.
            for (int dx = -4; dx <= 4; dx++) for (int dz = -4; dz <= 4; dz++)
                if (m.Get(forge.X + dx, forge.Z + dz) == Tile.Mountain) m.T[forge.X + dx, forge.Z + dz] = Tile.Ash;

            // Roads from each jetty to the island's town, and on to its cave or dungeon.
            var jetty = m.Landings;
            BuildRoad(m, gull.X, gull.Z, jetty[Saltspray].LandX, jetty[Saltspray].LandZ);
            BuildRoad(m, jetty[Rimeholm].LandX, jetty[Rimeholm].LandZ, frost.X, frost.Z);
            BuildRoad(m, frost.X, frost.Z, icewell.X, icewell.Z);
            BuildRoad(m, jetty[Cinderreach].LandX, jetty[Cinderreach].LandZ, ember.X, ember.Z);
            BuildRoad(m, ember.X, ember.Z, halls.X, halls.Z);
            BuildRoad(m, jetty[Kharun].LandX, jetty[Kharun].LandZ, forge.X, forge.Z);

            // Captain Brannoc: at Gullhaven's dock to take you home, and beside the road to the eastern port's dock.
            m.Npcs.Add(new Npc
            {
                Role = NpcRole.Captain, Name = "Captain Brannoc", Sprite = "captain", Port = gull,
                X = gull.DockX, Z = gull.DockZ, From = new(gull.DockX, gull.DockZ), To = new(gull.DockX, gull.DockZ),
            });
            var east = m.Places.First(p => p.Continent == 1 && p.IsPort);
            foreach (var (cx, cz) in new[] { (east.LandX, east.DockZ + 1), (east.LandX, east.DockZ - 1), (east.DockX, east.DockZ + 1), (east.DockX, east.DockZ - 1) })
            {
                if (!IsLand(m.Get(cx, cz)) || m.Npcs.Any(n => n.X == cx && n.Z == cz)) continue;
                m.Npcs.Add(new Npc
                {
                    Role = NpcRole.Captain, Name = "Captain Brannoc", Sprite = "captain", Port = east,
                    X = cx, Z = cz, From = new(cx, cz), To = new(cx, cz),
                });
                break;
            }
        }

        /// <summary>Keeps only the biggest piece of island <paramref name="i"/>; stray rocks become sea.</summary>
        static void KeepLargestIsle(GameMap m, int[,] isle, int i)
        {
            var seen = new bool[WorldW, H];
            List<(int, int)>? best = null;
            for (int x = W; x < WorldW; x++)
                for (int z = 0; z < H; z++)
                {
                    if (isle[x, z] != i || seen[x, z]) continue;
                    var part = new List<(int, int)>();
                    var q = new Queue<(int, int)>();
                    q.Enqueue((x, z)); seen[x, z] = true;
                    while (q.Count > 0)
                    {
                        var (cx, cz) = q.Dequeue();
                        part.Add((cx, cz));
                        for (int k = 0; k < 4; k++)
                        {
                            int nx = cx + Dirs.DX[k], nz = cz + Dirs.DZ[k];
                            if (!m.In(nx, nz) || seen[nx, nz] || isle[nx, nz] != i) continue;
                            seen[nx, nz] = true;
                            q.Enqueue((nx, nz));
                        }
                    }
                    if (best == null || part.Count > best.Count) best = part;
                }
            var keep = best?.ToHashSet() ?? new();
            for (int x = W; x < WorldW; x++)
                for (int z = 0; z < H; z++)
                    if (isle[x, z] == i && !keep.Contains((x, z))) { isle[x, z] = -1; m.T[x, z] = Tile.Ocean; }
        }

        /// <summary>
        /// A coast tile on island <paramref name="i"/> with open sea on one side and solid land behind it, for a dock.
        /// Prefers the side facing (<paramref name="fdx"/>, <paramref name="fdz"/>) and the middle of that coast.
        /// Returns the dock and the direction from the land out to sea.
        /// </summary>
        static (int x, int z, int dx, int dz) FindJetty(GameMap m, int[,] isle, int i, int fdx, int fdz, float middle, Random rng)
        {
            (int, int, int, int) best = (-1, -1, 0, 0);
            int bestScore = int.MaxValue;
            for (int x = W; x < WorldW; x++)
                for (int z = 2; z < H - 2; z++)
                {
                    if (isle[x, z] != i || !IsLand(m.T[x, z]) || m.T[x, z] == Tile.Lava) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int dx = Dirs.DX[k], dz = Dirs.DZ[k];
                        if (m.Get(x + dx, z + dz) != Tile.Ocean || m.Get(x + dx * 2, z + dz * 2) != Tile.Ocean) continue;
                        bool solid = true;
                        for (int b = 1; b <= 4 && solid; b++)
                            if (!IsLand(m.Get(x - dx * b, z - dz * b)) || m.Get(x - dx * b, z - dz * b) == Tile.Lava) solid = false;
                        if (!solid || m.Places.Any(p => Math.Abs(p.X - x) + Math.Abs(p.Z - z) < 3) || m.T[x, z] is Tile.Dock or Tile.Road) continue;
                        float pos = dx != 0 ? z : x;
                        int score = (dx == fdx && dz == fdz ? 0 : 1000) + (int)(MathF.Abs(pos - middle) * 4) + rng.Next(4);
                        if (score < bestScore) { bestScore = score; best = (x, z, dx, dz); }
                    }
                }
            if (best.Item1 >= 0) return best;
            // No good spot (never seen): any shore tile at all, facing the sea.
            for (int x = W; x < WorldW; x++)
                for (int z = 0; z < H; z++)
                    if (isle[x, z] == i)
                        for (int k = 0; k < 4; k++)
                            if (m.Get(x + Dirs.DX[k], z + Dirs.DZ[k]) == Tile.Ocean) return (x, z, Dirs.DX[k], Dirs.DZ[k]);
            return ((int)Isles[i].Cx, (int)Isles[i].Cz, 1, 0);
        }
    }
}
