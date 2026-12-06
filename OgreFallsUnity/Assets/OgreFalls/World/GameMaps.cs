using System.Collections.Generic;

namespace OgreFalls.World
{
    /// <summary>
    /// Every map of one world, made on first visit and kept, as GetMap in the raylib game (Game.cs): the overworld,
    /// towns ("place3"), the buildings in them ("place3/b2") and cave and dungeon levels ("place5/L1"). If the save is
    /// for this world, its changes (opened doors, found secret rooms, taken items) are applied to each map, read-only.
    /// </summary>
    sealed class GameMaps
    {
        public readonly GameMap World;
        readonly int seed;
        SaveData save;
        readonly Dictionary<string, GameMap> cache = new Dictionary<string, GameMap>();

        public GameMaps(GameMap world, int seed, SaveData save)
        {
            World = world;
            this.seed = seed;
            this.save = save != null && save.Seed == seed ? save : null;
            Apply(world);
            cache["world"] = world;
        }

        public SaveData Save => save;

        /// <summary>Starts keeping a new save (a new game, or a world other than the save's) once you have one.</summary>
        public void Adopt(SaveData s) { if (save == null) save = s; }

        /// <summary>Your flags as they are now (bosses slain, recruits hired), for maps made from here on.</summary>
        public ICollection<string> LiveFlags;

        /// <summary>What has changed on every map, for saving: the save's own, then every map made since (SaveGame).</summary>
        public Dictionary<string, MapDelta> Deltas()
        {
            var d = save?.Deltas != null ? new Dictionary<string, MapDelta>(save.Deltas) : new Dictionary<string, MapDelta>();
            foreach (var m in cache.Values)
            {
                m.PackExplored();
                d[m.Key] = m.Delta;
            }
            return d;
        }

        /// <summary>The seed a map is made from (as GetMap).</summary>
        public int SeedOf(string key) => key == "world" ? seed : seed ^ Hashing.Fnv(key);

        public GameMap Get(string key)
        {
            if (cache.TryGetValue(key, out var m)) return m;
            var parts = key.Split('/');
            var place = World.Places[int.Parse(parts[0].Substring("place".Length))];
            int s = SeedOf(key);
            if (parts.Length == 1) { m = TownGen.Town(place, s); IsleGround(m, place); }
            else if (parts[1][0] == 'b')
            {
                var town = Get(parts[0]);
                m = TownGen.Interior(town.Buildings[int.Parse(parts[1].Substring(1))], place, key, s);
            }
            else m = Underground.Level(place, int.Parse(parts[1].Substring(1)), key, s);
            m.Key = key;
            Apply(m);
            cache[key] = m;
            return m;
        }

        /// <summary>True if key names a map of this world (a save's MapKey from another version could be odd).</summary>
        public bool TryGet(string key, out GameMap m)
        {
            m = null;
            if (string.IsNullOrEmpty(key)) return false;
            try { m = Get(key); return true; }
            catch (System.Exception) { return false; }
        }

        void Apply(GameMap m)
        {
            if (save?.Deltas != null && save.Deltas.TryGetValue(m.Key, out var d)) m.ApplyDelta(d);
            // As GetMap: bosses you have slain stay dead, and adventurers you hired have left the inn.
            ICollection<string> flags = LiveFlags ?? save?.Flags;
            if (flags == null || flags.Count == 0) return;
            m.Enemies.RemoveAll(e => e.Has(Trait.Boss) && flags.Contains("slain:" + e.Def.Key));
            if (flags.Contains("slain:morvanna")) m.Enemies.RemoveAll(e => e.Def.Key == "firecrystal");
            m.Npcs.RemoveAll(n => n.Role == NpcRole.Recruit && flags.Contains("hired:" + n.Name));
        }

        /// <summary>Towns on the snowy and volcanic islands stand on snow and ash, not meadow grass (GameIsles.cs).</summary>
        static void IsleGround(GameMap town, Place p)
        {
            if (p.Continent != 2) return;
            var ground = p.Island == WorldGen.Rimeholm ? Tile.Snow : p.Island == WorldGen.Cinderreach ? Tile.Ash : Tile.Grass;
            if (ground == Tile.Grass) return;
            for (int x = 0; x < town.W; x++)
                for (int z = 0; z < town.H; z++)
                    if (town.T[x, z] == Tile.Grass) town.T[x, z] = ground;
        }

        /// <summary>The direction (0 N, 1 E, 2 S, 3 W) with the longest clear run from a square, to face on arrival.</summary>
        public static int OpenDir(GameMap m, int x, int z)
        {
            int best = 0, bestRun = -1;
            for (int d = 0; d < 4; d++)
            {
                int run = 0;
                while (run < 6 && m.Walkable(x + Dirs.DX[d] * (run + 1), z + Dirs.DZ[d] * (run + 1))) run++;
                if (run > bestRun) { bestRun = run; best = d; }
            }
            return best;
        }
    }
}
