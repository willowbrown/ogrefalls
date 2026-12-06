// Ported from the raylib version (OgreFalls/Party.cs). Pure game logic: no engine code.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace OgreFalls
{
    public enum PartyClass { Warrior, Archer, Cleric, Mage }

    /// <summary>A hired adventurer who follows the player and fights alongside them.</summary>
    class Companion
    {
        public string Name = "";
        public PartyClass Class;
        public int Hp, MaxHp, Atk, Def;   // base stats; gear adds to these

        /// <summary>What they're wearing. Equip and swap it from the bag (B).</summary>
        public Gear Kit = new();

        // Older saves stored companion gear as plain names and bonuses; converted into Kit on load.
        public string WeaponName = "", ArmorName = "", ShieldName = "";
        public int WeaponBonus, ArmorBonus, ShieldBonus;

        public int Attack => Atk + Kit.WeaponBonus;
        public int Defense => Def + Kit.ArmorBonus + Kit.ShieldBonus;

        public void MigrateLegacyGear()
        {
            if (WeaponBonus > 0 && Kit.Weapon == null) Kit.Weapon = GearItem.Basic(WeaponName, Ware.Weapon, WeaponBonus);
            if (ArmorBonus > 0 && Kit.Armor == null) Kit.Armor = GearItem.Basic(ArmorName, Ware.Armor, ArmorBonus);
            if (ShieldBonus > 0 && Kit.Shield == null) Kit.Shield = GearItem.Basic(ShieldName, Ware.Shield, ShieldBonus);
            WeaponName = ArmorName = ShieldName = "";
            WeaponBonus = ArmorBonus = ShieldBonus = 0;
        }

        // Runtime only
        public int X, Z, Cooldown;
        /// <summary>Co-op: this party member is a friend playing on another computer (never saved).</summary>
        public bool Remote;
        // Real time: seconds until they can strike or shoot again; co-op position/facing from the network.
        public float ActCd;
        /// <summary>When they last struck or shot (game time), so their 3D model plays its attack.</summary>
        [Newtonsoft.Json.JsonIgnore] public float AttackAt = -10f;
        public Vector2 NetGoal;
        public float NetYaw;
        [Newtonsoft.Json.JsonIgnore] public float BoltReadyAt = -10f;   // a co-op friend's next Firebolt (game time)
        [Newtonsoft.Json.JsonIgnore] public int NetJumps;
        [Newtonsoft.Json.JsonIgnore] public float NetJumpAt = -10f;
        public Vector2 From, To;
        public float Hurt;

        public string Sprite => Class switch
        {
            PartyClass.Warrior => "warrior",
            PartyClass.Archer => "archer",
            PartyClass.Cleric => "cleric",
            _ => "mage",
        };

        public string Title => $"{Name} the {Class}";

        public string Role => Class switch
        {
            PartyClass.Warrior => "A sturdy front-line fighter.",
            PartyClass.Archer => "Shoots foes up to 6 paces away.",
            PartyClass.Cleric => "Heals whoever in the party is hurt worst.",
            _ => "Hurls fire bolts that ignore armor.",
        };
    }

    static class Party
    {
        public const int MaxSize = 4;

        static readonly string[] Names =
        {
            "Brom", "Sela", "Tavin", "Mira", "Orrin", "Kaye", "Dunstan", "Ysolde", "Garrick", "Wren",
            "Halvar", "Isa", "Rook", "Elowen", "Thane", "Nessa",
        };

        /// <summary>Base stats; the eastern continent's adventurers are veterans.</summary>
        public static Companion Make(PartyClass c, string name, bool veteran)
        {
            var (hp, atk, def) = c switch
            {
                PartyClass.Warrior => (44, 7, 3),
                PartyClass.Archer => (30, 6, 1),
                PartyClass.Cleric => (32, 4, 2),
                _ => (24, 5, 0),
            };
            if (veteran) { hp = hp * 2; atk = atk * 2; def += 2; }
            return new Companion { Name = name, Class = c, Hp = hp, MaxHp = hp, Atk = atk, Def = def };
        }

        public static int Price(PartyClass c, Place town)
        {
            int basePrice = c switch { PartyClass.Warrior => 80, PartyClass.Archer => 90, PartyClass.Cleric => 120, _ => 150 };
            float region = town.Continent switch { 0 => 1f, 1 => 2.6f, _ => 5f };
            return (int)MathF.Round(basePrice * region * (town.IsPort ? 1.1f : 1f) / 5f) * 5;
        }

        /// <summary>The Shattered Isles' adventurers: hardened islanders, each town with its own two (their full names).</summary>
        static readonly Dictionary<string, (PartyClass, string)[]> Islanders = new()
        {
            ["Gullhaven"] = new[] { (PartyClass.Warrior, "Kira Stormblade"), (PartyClass.Cleric, "Old Fenwick") },
            ["Frostmere"] = new[] { (PartyClass.Archer, "Sigrun Frostbow"), (PartyClass.Warrior, "Bjorn Icefist") },
            ["Emberwatch"] = new[] { (PartyClass.Mage, "Ashara Flamecaller"), (PartyClass.Cleric, "Brother Cole") },
        };

        /// <summary>An islander: half again as tough as an eastern veteran.</summary>
        static Companion Islander(PartyClass c, string name)
        {
            var who = Make(c, name, veteran: true);
            who.MaxHp = who.Hp = who.MaxHp * 3 / 2;
            who.Atk = who.Atk * 3 / 2;
            who.Def += 2;
            return who;
        }

        /// <summary>Two adventurers looking for work in each inn; which ones depends on the town.</summary>
        public static List<(Companion who, int price)> RecruitsFor(Place town)
        {
            if (town.Continent == 2 && Islanders.TryGetValue(town.Name, out var isl))
                return isl.Select(i => (Islander(i.Item1, i.Item2), Price(i.Item1, town))).ToList();
            var rng = new Random(Hashing.Fnv("recruits:" + town.Name));
            var classes = ((PartyClass[])Enum.GetValues(typeof(PartyClass))).OrderBy(_ => rng.Next()).Take(2);
            var result = new List<(Companion, int)>();
            foreach (var c in classes)
            {
                string name = Names[rng.Next(Names.Length)];
                result.Add((Make(c, name, town.Continent >= 1), Price(c, town)));
            }
            return result;
        }

        public static void LevelUp(Companion c)
        {
            int hp = c.Class switch { PartyClass.Warrior => 7, PartyClass.Mage => 3, _ => 5 };
            c.MaxHp += hp;
            c.Hp = Math.Min(c.MaxHp, c.Hp + hp + 4);
            c.Atk += 1;
            if (c.Class == PartyClass.Warrior) c.Def += 1;
        }
    }
}
