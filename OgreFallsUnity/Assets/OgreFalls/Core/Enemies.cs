// Ported from the raylib version (OgreFalls/Enemies.cs). Pure game logic: no engine code.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace OgreFalls
{
    [Flags]
    public enum Trait { None = 0, Erratic = 1, Slow = 2, Ranged = 4, Regen = 8, Boss = 16, Flying = 32, Fast = 64, Still = 128 }   // Still: never moves or strikes (the Forge's fire crystals)

    /// <summary>Where a creature roams on the overworld.</summary>
    [Flags]
    public enum Habitat { None = 0, Plains = 1, Forest = 2, Coast = 4, Highland = 8, Swamp = 16, Desert = 32, Cold = 64, Jungle = 128, Volcanic = 256, Wild = Plains | Forest | Coast | Highland }

    record EnemyDef(string Key, string Name, int Level, int Hp, int Atk, int Def, int Xp, int GoldMin, int GoldMax,
        float Size, Trait Traits, Habitat Habitat);

    class Enemy
    {
        public EnemyDef Def = null!;   // "required" in the raylib version (C# 11); always set by Bestiary.Make
        public int Level, X, Z, Hp, MaxHp, Atk, Armor;
        public Vector2 From, To;
        public bool Awake;
        public float Hurt;
        public int NetId;   // co-op: lets the guest match this foe between snapshots (0 = not sent yet)
        // Real time: To is where it stands now (From is where it was last frame), timers count down in seconds.
        public bool Live;
        public float AtkCd, RangedCd;
        public float AttackAt = -10f;   // when it last struck or cast (game time), so its 3D model plays its attack
        public Vector2 NetGoal;   // co-op guest: the latest position from the host, glided towards
        // Bosses only (BossBrain.cs): 0 = calm, 1 = furious (below two thirds health), 2 = desperate (below one third).
        public int Phase;
        public float SpecialCd = 4f;     // seconds until its special move is ready
        public float SlamAt = -1f;       // Ogre King: when the raised club comes down (game time), or -1
        public float LungeUntil = -1f;   // Bandit Lord: charging at you until this time
        public float TrailAt;            // lava hound: when it next leaves fire on the ground (GameCinder.cs)
        public float Sink;               // Old Gnasher: 0 = risen out of the sea, 1 = dived under it (GameGnasher.cs)
        public float SurfaceUntil, DiveUntil;   // Old Gnasher: when he next dives, and when he next rises (game time)
        public float FrozenUntil;        // a Frost Scroll holds it still until then (game time)
        public string Name => Def.Name;
        public bool Has(Trait t) => (Def.Traits & t) != 0;
    }

    static class Bestiary
    {
        const Habitat P = Habitat.Plains, F = Habitat.Forest, C = Habitat.Coast, Hi = Habitat.Highland, S = Habitat.Swamp, D = Habitat.Desert, Co = Habitat.Cold, J = Habitat.Jungle, V = Habitat.Volcanic, None = Habitat.None;

        public static readonly Dictionary<string, EnemyDef> Defs = new EnemyDef[]
        {
            //  key            name             lv  hp   atk def xp   gold      size   traits                                habitat
            new("rat",        "giant rat",      1,  8,   3,  0,  3,   0, 2,    0.45f, Trait.None,                          P | F),
            new("wolf",       "wolf",           1,  11,  4,  0,  5,   0, 1,    0.6f,  Trait.None,                          P | Hi | Co),
            new("goblin",     "goblin",         2,  14,  5,  1,  7,   2, 7,    0.7f,  Trait.None,                          F | P),
            new("slime",      "slime",          2,  13,  5,  0,  6,   0, 4,    0.55f, Trait.Slow,                          F | S | J),
            new("bat",        "cave bat",       2,  8,   4,  0,  4,   0, 0,    0.45f, Trait.Erratic | Trait.Flying,        None),
            new("boar",       "wild boar",      3,  19,  6,  1,  10,  0, 3,    0.65f, Trait.None,                          F | P),
            new("bandit",     "bandit",         3,  21,  7,  2,  12,  6, 15,   0.9f,  Trait.None,                          P | Hi | D),
            new("spider",     "giant spider",   4,  22,  8,  1,  14,  0, 4,    0.65f, Trait.None,                          F | J),
            new("skeleton",   "skeleton",       4,  24,  9,  2,  15,  3, 9,    0.85f, Trait.None,                          None),
            new("crab",       "giant crab",     4,  20,  7,  4,  14,  2, 8,    0.6f,  Trait.Slow,                          C),
            new("hobgoblin",  "hobgoblin",      5,  30,  10, 2,  20,  6, 16,   0.85f, Trait.None,                          F | Hi),
            new("bear",       "cave bear",      5,  36,  11, 2,  22,  0, 4,    0.9f,  Trait.None,                          F | Hi),
            new("zombie",     "zombie",         6,  38,  11, 2,  24,  2, 10,   0.85f, Trait.Slow,                          None),
            new("direwolf",   "dire wolf",      7,  40,  13, 3,  30,  0, 6,    0.7f,  Trait.None,                          P | Hi | F | Co),
            new("harpy",      "harpy",          7,  32,  13, 2,  30,  4, 12,   0.75f, Trait.Flying | Trait.Erratic,        Hi | C),
            new("orc",        "orc",            8,  48,  15, 4,  38,  10, 24,  0.9f,  Trait.None,                          P | F),
            new("wraith",     "wraith",         8,  40,  15, 5,  40,  0, 12,   0.85f, Trait.Flying,                        None),
            new("seaserpent", "sea serpent",    9,  56,  16, 4,  46,  8, 20,   0.9f,  Trait.Regen,                         C),
            new("golem",      "rock golem",     9,  70,  16, 8,  50,  4, 16,   1.0f,  Trait.Slow,                          Hi),
            new("troll",      "troll",          10, 72,  18, 5,  58,  12, 30,  1.0f,  Trait.Regen,                         F | Hi),
            new("wyvern",     "wyvern",         11, 70,  20, 5,  70,  10, 30,  1.0f,  Trait.Flying,                        Hi | P),
            new("ogre",       "ogre",           12, 82,  21, 6,  80,  16, 36,  1.0f,  Trait.None,                          P | F),
            new("shaman",     "ogre shaman",    13, 66,  16, 5,  90,  18, 40,  0.9f,  Trait.Ranged,                        None),
            new("brute",      "ogre brute",     14, 110, 25, 7,  110, 20, 44,  1.0f,  Trait.None,                          None),
            // Swamp dwellers
            new("leech",      "giant leech",    2,  12,  5,  0,  7,   0, 2,    0.5f,  Trait.Slow | Trait.Regen,            S),
            new("lizardman",  "lizardman",      5,  30,  10, 3,  21,  4, 12,   0.85f, Trait.None,                          S),
            new("boglurker",  "bog lurker",     7,  52,  13, 3,  32,  2, 10,   0.95f, Trait.Slow | Trait.Regen,            S),
            new("swamphag",   "swamp hag",      9,  44,  15, 3,  48,  14, 32,  0.85f, Trait.Ranged,                        S),
            new("marshtroll", "marsh troll",    12, 90,  21, 5,  82,  14, 34,  1.0f,  Trait.Regen,                         S),
            // Desert dwellers
            new("scorpion",   "giant scorpion", 3,  18,  7,  3,  11,  0, 3,    0.6f,  Trait.None,                          D),
            new("sandviper",  "sand viper",     5,  22,  11, 1,  19,  0, 2,    0.5f,  Trait.Erratic,                       D),
            new("mummy",      "mummy",          8,  52,  15, 4,  38,  6, 20,   0.85f, Trait.Slow,                          D),
            new("dunedrake",  "dune drake",     11, 68,  19, 5,  66,  10, 28,  1.0f,  Trait.Flying,                        D),
            new("djinn",      "dust djinn",     13, 60,  17, 5,  84,  18, 40,  0.9f,  Trait.Flying | Trait.Ranged,         D),
            // Creatures of the volcano
            new("fireimp",    "fire imp",       4,  16,  8,  1,  13,  2, 8,    0.5f,  Trait.Flying | Trait.Erratic,        V),
            new("salamander", "salamander",     6,  30,  11, 3,  24,  0, 4,    0.6f,  Trait.Regen,                         V),
            new("hellhound",  "hellhound",      8,  40,  15, 3,  36,  0, 6,    0.7f,  Trait.None,                          V),
            new("magmagolem", "magma golem",    10, 80,  18, 8,  60,  6, 20,   1.0f,  Trait.Slow,                          V),
            new("firewyrm",   "fire wyrm",      14, 100, 24, 6,  110, 30, 60,  1.0f,  Trait.Flying | Trait.Ranged,         V),
            // Jungle dwellers
            new("wasp",       "giant wasp",     3,  12,  7,  0,  10,  0, 0,    0.45f, Trait.Flying | Trait.Erratic,        J),
            new("panther",    "black panther",  5,  28,  11, 2,  20,  0, 3,    0.65f, Trait.None,                          J),
            new("python",     "giant python",   7,  46,  13, 3,  32,  0, 6,    0.8f,  Trait.Slow | Trait.Regen,            J),
            new("ape",        "great ape",      9,  62,  17, 4,  50,  2, 10,   1.0f,  Trait.None,                          J),
            new("witchdoctor","witch doctor",   11, 50,  18, 4,  68,  20, 42,  0.85f, Trait.Ranged,                        J),
            // Creatures of the frozen north
            new("frostwolf",  "frost wolf",     4,  24,  8,  1,  15,  0, 3,    0.65f, Trait.None,                          Co),
            new("polarbear",  "white bear",     6,  44,  12, 3,  27,  0, 4,    0.95f, Trait.None,                          Co),
            new("yeti",       "yeti",           9,  64,  17, 4,  50,  6, 20,   1.0f,  Trait.Regen,                         Co),
            new("frostwraith","frost wraith",   12, 54,  19, 6,  76,  8, 26,   0.85f, Trait.Flying | Trait.Ranged,         Co),
            new("frostgiant", "frost giant",    14, 120, 24, 7,  112, 24, 50,  1.0f,  Trait.Ranged | Trait.Slow,           Co),
            // The Shattered Isles: Rimeholm (only found there, so no overworld habitat: see WorldGen.SpawnWild)
            new("icewolf",    "ice wolf",       15, 70,  22, 4,  105, 0, 6,    0.72f, Trait.Fast,                          None),
            new("frostwisp",  "frost wisp",     15, 46,  21, 3,  100, 5, 16,   0.55f, Trait.Flying | Trait.Ranged | Trait.Erratic, None),
            // The Shattered Isles: Cinderreach
            new("ashimp",     "ash imp",        16, 52,  23, 4,  110, 4, 14,   0.6f,  Trait.Flying | Trait.Ranged | Trait.Fast, None),
            new("lavahound",  "lava hound",     17, 88,  25, 6,  125, 0, 8,    0.8f,  Trait.Fast,                          None),
            // The Shattered Isles: the Ember Witch's raiders, on every island
            new("raider",     "Witch's raider", 16, 80,  23, 6,  115, 10, 30,  1.0f,  Trait.None,                          None),
            // The Shattered Isles: the Titan's Forge
            new("forgeguardian","forge guardian",24, 150, 31, 13, 170, 15, 40, 1.1f,  Trait.Slow,                          None),
            new("firecrystal","fire crystal",   25, 140, 0,  8,  60,  0, 0,    0.9f,  Trait.Still,                         None),
            // Bosses
            new("spiderqueen","Spider Queen",   5,  120, 12, 3,  120, 80, 110, 1.0f,  Trait.Boss | Trait.Ranged,           None),
            new("banditlord", "Bandit Lord",    7,  160, 15, 5,  160, 150, 200,1.0f,  Trait.Boss,                          None),
            new("wraithlord", "Wraith Lord",    11, 220, 20, 7,  260, 220, 300,1.0f,  Trait.Boss | Trait.Flying | Trait.Ranged, None),
            new("ogreking",   "Ogre King",      16, 340, 26, 9,  500, 0, 0,    1.0f,  Trait.Boss | Trait.Ranged | Trait.Regen, None),
            new("hrimfang",   "Frost Jarl",     20, 540, 33, 11, 900, 350, 500,1.15f, Trait.Boss | Trait.Ranged,           None),
            new("oldgnasher", "Old Gnasher",    23, 760, 36, 10, 1200,300, 450,1.6f,  Trait.Boss | Trait.Ranged,           None),
            new("morvanna",   "Ember Witch",    27, 950, 38, 12, 2000,800,1200,1.0f,  Trait.Boss | Trait.Ranged,           None),
            new("cinderqueen","Cinder Queen",   22, 640, 35, 12, 1100,400, 600,1.3f,  Trait.Boss | Trait.Ranged,           None),
        }.ToDictionary(d => d.Key);

        /// <summary>Underground creatures by location.</summary>
        static readonly Dictionary<string, string[]> Lairs = new()
        {
            ["westcave"] = new[] { "bat", "spider", "slime", "goblin", "rat" },
            ["keep"] = new[] { "skeleton", "bandit", "hobgoblin", "zombie", "spider" },
            ["eastcave"] = new[] { "bat", "wraith", "golem", "troll", "spider" },
            ["falls"] = new[] { "ogre", "ogre", "shaman", "brute", "troll" },
            ["icewell"] = new[] { "icewolf", "icewolf", "frostwisp", "frostwisp", "frostwraith", "yeti", "polarbear" },
            ["forge"] = new[] { "forgeguardian", "forgeguardian", "magmagolem", "lavahound", "ashimp", "raider", "firewyrm" },
            ["obsidian"] = new[] { "ashimp", "ashimp", "lavahound", "lavahound", "salamander", "magmagolem", "hellhound" },
        };

        public static string LairBoss(string region) => region switch
        {
            "westcave" => "spiderqueen",
            "keep" => "banditlord",
            "eastcave" => "wraithlord",
            "icewell" => "hrimfang",
            "obsidian" => "cinderqueen",
            "forge" => "morvanna",
            _ => "ogreking",
        };

        public static EnemyDef ForLair(string region, Random rng)
        {
            var pool = Lairs[region];
            return Defs[pool[rng.Next(pool.Length)]];
        }

        /// <summary>An overworld creature that fits the terrain and is close to the zone's danger level.</summary>
        public static EnemyDef ForWild(Habitat habitat, int danger, Random rng)
        {
            for (int spread = 1; spread <= 6; spread++)
            {
                var fits = Defs.Values.Where(d => (d.Habitat & habitat) != 0 && (d.Traits & Trait.Boss) == 0 &&
                    d.Level <= danger + 1 && d.Level >= danger - spread).ToList();
                if (fits.Count > 0) return fits[rng.Next(fits.Count)];
            }
            return Defs["wolf"];
        }

        /// <summary>bonus = extra levels (deeper dungeon floors).</summary>
        public static Enemy Make(EnemyDef d, int x, int z, int bonus)
        {
            bool boss = (d.Traits & Trait.Boss) != 0;
            if (boss) bonus = 0;
            int hp = (int)(d.Hp * (1f + 0.12f * bonus));
            return new Enemy
            {
                Def = d, Level = d.Level + bonus, X = x, Z = z, Hp = hp, MaxHp = hp,
                Atk = d.Atk + bonus, Armor = d.Def + bonus / 2,
                From = new Vector2(x, z), To = new Vector2(x, z),
            };
        }

        /// <summary><paramref name="tier"/>: on the Shattered Isles, every foe is grown to at least this level.</summary>
        public static void PopulateLair(GameMap m, Random rng, string region, int count, int bonus, Func<int, int, bool> ok, int tier = 0)
        {
            for (int i = 0; i < count; i++)
            {
                var (x, z) = m.RandomTile(rng, (x, z) => ok(x, z) && m.Walkable(x, z) && !m.Enemies.Any(e => e.X == x && e.Z == z));
                if (x < 0) continue;
                var d = ForLair(region, rng);
                m.Enemies.Add(Make(d, x, z, Math.Max(bonus, tier - d.Level)));
            }
        }

        /// <summary>XP is scaled by how the foe's level compares to yours; pushovers are worth little.</summary>
        public static int XpFor(Enemy e, int playerLevel) =>
            Math.Max(1, (int)(e.Def.Xp * Math.Clamp(1f + (e.Level - playerLevel) * 0.15f, 0.15f, 2f)));
    }
}
