// Ported from the raylib version (OgreFalls/Map.cs). Pure game logic: no engine code.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace OgreFalls
{
    public enum Tile : byte
    {
        // Overworld
        Ocean, Water, Grass, Forest, Sand, Mountain, Road, Bridge, Dock, TownSite, CaveSite, DungeonSite,
        // Towns
        Cobble, TownWall, HouseWall, HouseDoor, TownGate, TownTree,
        // Building interiors
        WoodFloor, Plaster, ExitDoor,
        // Underground
        CaveFloor, CaveWall, DungeonFloor, DungeonWall, Door, DoorOpen, Secret, TrapHidden, TrapShown, StairsUp, StairsDown,
        // Added later (kept at the end so saved tile numbers don't shift)
        Swamp, Desert, Tundra, Snow, Jungle, Ash, Lava, Volcano,
    }

    public enum MapStyle { Outdoor, Interior, Cave, Dungeon }

    static class Tiles
    {
        public static bool IsWater(Tile t) => t is Tile.Ocean or Tile.Water;

        /// <summary>Solid, rendered as a full-height block (mountains are drawn as peaks instead).</summary>
        public static bool IsBlock(Tile t) => t is Tile.Mountain or Tile.TownWall or Tile.HouseWall or Tile.HouseDoor
            or Tile.Plaster or Tile.ExitDoor or Tile.CaveWall or Tile.DungeonWall or Tile.Secret or Tile.Volcano;

        public static bool Walkable(Tile t) => t is Tile.Grass or Tile.Forest or Tile.Sand or Tile.Road or Tile.Bridge
            or Tile.Dock or Tile.TownSite or Tile.CaveSite or Tile.DungeonSite or Tile.Cobble or Tile.TownGate
            or Tile.WoodFloor or Tile.CaveFloor or Tile.DungeonFloor or Tile.DoorOpen or Tile.TrapHidden
            or Tile.TrapShown or Tile.StairsUp or Tile.StairsDown or Tile.Swamp or Tile.Desert or Tile.Tundra or Tile.Snow or Tile.Jungle or Tile.Ash or Tile.Lava;

        public static bool BlocksSight(Tile t) => IsBlock(t) || t is Tile.Door or Tile.TownTree;
    }

    public enum PlaceKind { Town, Cave, Dungeon }

    class Place
    {
        public int Index;
        public string Name = "";
        public PlaceKind Kind;
        public int X, Z, Continent;
        public int Island;            // on the Shattered Isles (continent 2): which island, 0-3 (WorldIsles.cs)
        public int Levels, Tier;
        public bool IsPort, IsHome, IsFinal;
        public int DockX, DockZ, LandX, LandZ, ShipX, ShipZ;
        public string Key => $"place{Index}";
    }

    public enum BuildingKind { House, Inn, Weapons, Armor, Magic, General, Temple }

    class Building
    {
        public int Index;
        public BuildingKind Kind;
        public int X, Z, W, H, DoorX, DoorZ;
    }

    public enum NpcRole { Villager, Innkeeper, Shopkeeper, Priest, Ferryman, Recruit, Captain, Boatman }

    /// <summary>A small jetty on one of the Shattered Isles, where a boatman rows you to the other islands (WorldIsles.cs).</summary>
    class Landing
    {
        public int Island;
        public string Name = "";
        public int DockX, DockZ, LandX, LandZ, BoatX, BoatZ;
    }

    class Npc
    {
        public NpcRole Role;
        public string Name = "";
        public string Sprite = "villager";
        public int X, Z;
        public Vector2 From, To;
        public string[] Lines = Array.Empty<string>();
        public int LineIndex;
        public bool Wanders;
        public BuildingKind Shop;
        public Place? Town;
        public Place? Port;
        public Landing? Landing;     // for boatmen on the Shattered Isles
        public Companion? Hire;      // for recruits: the adventurer you get
        public int HirePrice;
    }

    class Prop
    {
        public string Sprite = "";
        public float X, Z, Y, Size;
    }

    public enum ItemKind { Potion, Gold, Arrows, FireScroll, Chest, Seal }

    class Item
    {
        public int Id = -1;        // generation index, used to remember pickups across saves; -1 = runtime drop
        public ItemKind Kind;
        public int X, Z, Amount;
    }

    /// <summary>Everything about a map that differs from its freshly generated state. Saved to disk.</summary>
    class MapDelta
    {
        public HashSet<int> Taken = new();
        public Dictionary<int, byte> Tiles = new();
        public byte[]? Explored;
        public int W;   // the map's width when saved; 0 in saves from before 5.3, when the world was 96 wide
    }

    class GameMap
    {
        public string Key = "";
        public string Name = "";
        public MapStyle Style;
        public int W, H;
        public Tile[,] T = null!;
        public bool[,] Explored = null!;
        public Tile Edge = Tile.Ocean;
        public int Tier, Level;
        public Place? Place;

        public readonly List<Building> Buildings = new();
        public readonly List<Place> Places = new();
        public readonly List<Landing> Landings = new();
        public readonly List<Npc> Npcs = new();
        public readonly List<Prop> Props = new();
        public readonly HashSet<int> Blocked = new();
        public readonly List<Item> Items = new();
        public readonly List<Enemy> Enemies = new();

        public int StartX, StartZ, StartDir;
        public int UpX, UpZ, DownX, DownZ;
        public MapDelta Delta = new();

        public void Init(int w, int h, Tile fill)
        {
            W = w; H = h;
            T = new Tile[w, h];
            Explored = new bool[w, h];
            for (int x = 0; x < w; x++)
                for (int z = 0; z < h; z++)
                    T[x, z] = fill;
        }

        public bool In(int x, int z) => x >= 0 && z >= 0 && x < W && z < H;
        public Tile Get(int x, int z) => In(x, z) ? T[x, z] : Edge;

        /// <summary>A change the player made (opened door, revealed trap...) that must survive saving.</summary>
        public void Change(int x, int z, Tile t)
        {
            T[x, z] = t;
            Delta.W = W;
            Delta.Tiles[z * W + x] = (byte)t;
        }

        /// <summary>The pools in a cave are shallow enough to wade; the lakes and seas outdoors are not.</summary>
        public bool Walkable(int x, int z) => (Tiles.Walkable(Get(x, z)) || (Style == MapStyle.Cave && Get(x, z) == Tile.Water)) && !Blocked.Contains(z * W + x);

        public void ApplyDelta(MapDelta d)
        {
            Delta = d;
            // A world saved before the Shattered Isles was 96 tiles wide: move its changes to the same spots on the wider map.
            int was = d.W != 0 ? d.W : Key == "world" ? WorldGen.MainW : W;
            if (was != W)
            {
                d.Tiles = d.Tiles.ToDictionary(kv => kv.Key / was * W + kv.Key % was, kv => kv.Value);
                if (d.Explored != null && d.Explored.Length * 8 >= was * H)
                {
                    var bits = new byte[(W * H + 7) / 8];
                    for (int i = 0; i < was * H; i++)
                        if ((d.Explored[i >> 3] & (1 << (i & 7))) != 0) { int j = i / was * W + i % was; bits[j >> 3] |= (byte)(1 << (j & 7)); }
                    d.Explored = bits;
                }
            }
            d.W = W;
            foreach (var (idx, tile) in d.Tiles) T[idx % W, idx / W] = (Tile)tile;
            Items.RemoveAll(i => i.Id >= 0 && d.Taken.Contains(i.Id));
            if (d.Explored != null && d.Explored.Length * 8 >= W * H)
                for (int i = 0; i < W * H; i++)
                    Explored[i % W, i / W] = (d.Explored[i >> 3] & (1 << (i & 7))) != 0;
        }

        public void PackExplored()
        {
            var bits = new byte[(W * H + 7) / 8];
            for (int i = 0; i < W * H; i++)
                if (Explored[i % W, i / W]) bits[i >> 3] |= (byte)(1 << (i & 7));
            Delta.Explored = bits;
            Delta.W = W;
        }

        public bool LineOfSight(int x0, int z0, int x1, int z1)
        {
            int dx = Math.Abs(x1 - x0), dz = -Math.Abs(z1 - z0);
            int sx = x0 < x1 ? 1 : -1, sz = z0 < z1 ? 1 : -1;
            int err = dx + dz, x = x0, z = z0;
            while (true)
            {
                if (x == x1 && z == z1) return true;
                if ((x != x0 || z != z0) && Tiles.BlocksSight(Get(x, z))) return false;
                int e2 = 2 * err;
                if (e2 >= dz) { err += dz; x += sx; }
                if (e2 <= dx) { err += dx; z += sz; }
            }
        }

        /// <summary>Walking distance from (sx, sz), out to maxDist steps; -1 = unreachable or too far.</summary>
        public int[,] DistanceMap(int sx, int sz, int maxDist)
        {
            var d = new int[W, H];
            for (int x = 0; x < W; x++)
                for (int z = 0; z < H; z++)
                    d[x, z] = -1;
            var q = new Queue<(int, int)>();
            d[sx, sz] = 0;
            q.Enqueue((sx, sz));
            while (q.Count > 0)
            {
                var (x, z) = q.Dequeue();
                if (d[x, z] >= maxDist) continue;
                for (int k = 0; k < 4; k++)
                {
                    int nx = x + Dirs.DX[k], nz = z + Dirs.DZ[k];
                    if (In(nx, nz) && d[nx, nz] < 0 && Walkable(nx, nz))
                    {
                        d[nx, nz] = d[x, z] + 1;
                        q.Enqueue((nx, nz));
                    }
                }
            }
            return d;
        }

        public (int x, int z) RandomTile(Random rng, Func<int, int, bool> ok)
        {
            for (int i = 0; i < 4000; i++)
            {
                int x = rng.Next(W), z = rng.Next(H);
                if (ok(x, z)) return (x, z);
            }
            return (-1, -1);
        }
    }

    static class Dirs
    {
        public static readonly int[] DX = { 0, 1, 0, -1 };
        public static readonly int[] DZ = { -1, 0, 1, 0 };
        public static readonly string[] Names = { "N", "E", "S", "W" };

        // Eight directions, clockwise from north: N, NE, E, SE, S, SW, W, NW.
        public static readonly int[] DX8 = { 0, 1, 1, 1, 0, -1, -1, -1 };
        public static readonly int[] DZ8 = { -1, -1, 0, 1, 1, 1, 0, -1 };
        public static readonly string[] Names8 = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
    }

    static class Hashing
    {
        /// <summary>Stable string hash (string.GetHashCode is randomised per process).</summary>
        public static int Fnv(string s)
        {
            uint h = 2166136261;
            foreach (char c in s) { h ^= c; h *= 16777619; }
            return (int)(h & 0x7FFFFFFF);
        }

        public static float Rand01(int x, int y, int seed)
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 982451653);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (float)0xFFFFFF;
        }
    }
}
