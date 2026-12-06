using System;
using System.Collections.Generic;
using System.Linq;

namespace OgreFalls.World
{
    /// <summary>
    /// You: health, attack, defence, level, what you wear and what you carry, with the rules of GamePlay.cs (Damage,
    /// GainXp, DrinkPotion) and Game.cs (the starting kit of each class, the bag's size, SaveGame). Made from your save,
    /// or a new one; the save's other parts (companions, food, quests, shop memories) are kept as they were and
    /// written back unchanged.
    /// </summary>
    sealed partial class Fighter
    {
        public PartyClass Class;
        public int Hp, MaxHp, BaseAtk, BaseDef, Level, Xp, XpNext, Gold, Kills;
        public int Potions, Arrows, FireScrolls, ThunderScrolls, FrostScrolls, Elixirs, WardBonus;
        public bool HasBow, HasLantern, HasRecall;
        public Gear MyGear = new Gear();
        public List<GearItem> Bag = new List<GearItem>();
        public List<int> ExtraBags = new List<int>();
        /// <summary>The save this came from (or a fresh one): what isn't ported yet passes through it untouched.</summary>
        public SaveData Data;
        public bool Dead => Hp <= 0;

        public int Attack => BaseAtk + MyGear.WeaponBonus + (BlessTurns > 0 ? BlessBonus : 0);
        public int Defense => BaseDef + MyGear.ArmorBonus + MyGear.ShieldBonus + WardBonus;
        public HashSet<string> Flags => flags ??= new HashSet<string>(Data.Flags);
        HashSet<string> flags;

        // The bag (Game.cs): 32 slots and up to four bags strapped on; one slot per piece of gear, per stack of 20.
        public const int BaseBagSlots = 32, MaxExtraBags = 4, StackSize = 20, QuiverSize = 1000;
        public static int Stacks(int n) => (n + StackSize - 1) / StackSize;
        public int BagSize => BaseBagSlots + ExtraBags.Sum();
        int GoodsSlots => Data.Goods == null ? 0 : Data.Goods.Values.Sum(n => Stacks(Math.Max(0, n)));
        public int BagUsed => Bag.Count + (HasRecall ? 1 : 0) + Stacks(Potions) + Stacks(Elixirs) + Stacks(FireScrolls)
                              + Stacks(ThunderScrolls) + Stacks(FrostScrolls) + GoodsSlots;
        public int BagFree => BagSize - BagUsed;
        public bool Fits(int have, int add = 1) => Stacks(have + add) - Stacks(have) <= BagFree;

        public static Fighter New(PartyClass cls, int seed)
        {
            var f = new Fighter
            {
                Class = cls, Hp = 40, MaxHp = 40, BaseAtk = 4, BaseDef = 0, Level = 1, XpNext = 14, Gold = 100, Potions = 2,
                HasRecall = true, Data = new SaveData { Seed = seed, PlayerClass = cls },
            };
            f.Data.Goods = new Dictionary<string, int> { ["Bread"] = 3 };   // a little bread for the road
            f.MyGear.Armor = GearItem.Basic("Tattered Tunic", Ware.Armor, 0);
            switch (cls)
            {
                case PartyClass.Warrior:
                    f.Hp = f.MaxHp = 52; f.BaseDef = 1;
                    f.MyGear.Weapon = GearItem.Basic("Old Sword", Ware.Weapon, 2, PartyClass.Warrior);
                    break;
                case PartyClass.Archer:
                    f.HasBow = true; f.Arrows = 20;
                    f.MyGear.Weapon = GearItem.Basic("Hunting Knife", Ware.Weapon, 0);
                    break;
                case PartyClass.Cleric:
                    f.Hp = f.MaxHp = 38; f.BaseDef = 1;
                    f.MyGear.Armor = GearItem.Basic("Sturdy Robes", Ware.Armor, 1, PartyClass.Cleric, PartyClass.Mage);
                    f.MyGear.Weapon = GearItem.Basic("Cudgel", Ware.Weapon, 0);
                    break;
                case PartyClass.Mage:
                    f.Hp = f.MaxHp = 30; f.BaseAtk = 3; f.FireScrolls = 1;
                    f.MyGear.Weapon = GearItem.Basic("Walking Stick", Ware.Weapon, 0);
                    break;
            }
            return f;
        }

        /// <summary>You as your save left you (Game.LoadGame).</summary>
        public static Fighter From(SaveData s)
        {
            var f = new Fighter
            {
                Data = s, Class = s.PlayerClass, Hp = Math.Max(1, s.Hp), MaxHp = Math.Max(1, s.MaxHp), BaseAtk = s.BaseAtk,
                BaseDef = s.BaseDef, Level = Math.Max(1, s.Level), Xp = s.Xp, XpNext = Math.Max(1, s.XpNext), Gold = s.Gold,
                Kills = s.Kills, Potions = s.Potions, Arrows = s.Arrows, FireScrolls = s.FireScrolls,
                ThunderScrolls = s.ThunderScrolls, FrostScrolls = s.FrostScrolls, Elixirs = s.Elixirs, WardBonus = s.WardBonus,
                HasBow = s.HasBow, HasLantern = s.HasLantern, HasRecall = s.HasRecall || s.RecallScrolls > 0,
                Bag = s.Bag != null ? s.Bag.ToList() : new List<GearItem>(),
                ExtraBags = (s.ExtraBags ?? new List<int>()).Take(MaxExtraBags).ToList(),
            };
            f.MyGear = s.MyGear ?? new Gear
            {
                // Saves from before the inventory stored gear as plain names and bonuses.
                Weapon = s.WeaponName is "" ? null : GearItem.Basic(s.WeaponName, Ware.Weapon, s.WeaponBonus),
                Armor = s.ArmorName is "" ? null : GearItem.Basic(s.ArmorName, Ware.Armor, s.ArmorBonus),
                Shield = s.ShieldName is "" or "none" ? null : GearItem.Basic(s.ShieldName, Ware.Shield, s.ShieldBonus),
            };
            return f;
        }

        /// <summary>
        /// Everything to write (Game.SaveGame): where you are, what you are and carry, and what changed on the maps.
        /// Fills in the save this came from, so the parts not ported yet are written back as they were.
        /// </summary>
        public SaveData ToSave(int seed, string mapKey, int x, int z, int dir, Dictionary<string, MapDelta> deltas)
        {
            var s = Data;
            s.Version = Math.Max(1, s.Version);
            s.Seed = seed;
            s.Hp = Hp; s.MaxHp = MaxHp; s.BaseAtk = BaseAtk; s.BaseDef = BaseDef; s.Level = Level; s.Xp = Xp; s.XpNext = XpNext;
            s.Gold = Gold; s.Kills = Kills; s.Potions = Potions; s.Arrows = Arrows; s.FireScrolls = FireScrolls;
            s.ThunderScrolls = ThunderScrolls; s.FrostScrolls = FrostScrolls; s.Elixirs = Elixirs; s.WardBonus = WardBonus;
            s.HasBow = HasBow; s.HasLantern = HasLantern; s.HasRecall = HasRecall; s.RecallScrolls = 0;
            s.MyGear = MyGear; s.Bag = Bag.ToList(); s.ExtraBags = ExtraBags.ToList();
            s.WeaponName = s.ArmorName = s.ShieldName = ""; s.WeaponBonus = s.ArmorBonus = s.ShieldBonus = 0;
            s.MapKey = mapKey; s.X = x; s.Z = z; s.Dir = dir;
            s.PlayerClass = Class;
            s.Flags = Flags.ToList();
            s.Deltas = deltas;
            return s;
        }

        public static int Damage(int atk, int def, Random rng) => Math.Max(1, atk - def + rng.Next(-1, 3));

        /// <summary>Adds experience; returns what to tell you if you went up a level (or null).</summary>
        public string GainXp(int n)
        {
            Xp += n;
            string told = null;
            while (Xp >= XpNext)
            {
                Xp -= XpNext;
                XpNext = (int)(XpNext * 1.45f) + 5;
                Level++;
                int hpGain = Class switch { PartyClass.Warrior => 11, PartyClass.Mage => 6, _ => 8 };
                MaxHp += hpGain;
                Hp = Math.Min(MaxHp, Hp + hpGain + 4);
                BaseAtk += Level % 3 == 0 ? 2 : 1;
                if (Level % 2 == 0 || (Class == PartyClass.Warrior && Level % 3 == 0)) BaseDef += 1;
                foreach (var c in Data.Party ?? new List<Companion>()) OgreFalls.Party.LevelUp(c);   // your companions grow with you
                told = $"You reach level {Level}!";
            }
            return told;
        }

        /// <summary>Drinks a healing potion; returns what happened.</summary>
        public string DrinkPotion(out int healed)
        {
            healed = 0;
            if (Dead) return null;
            if (Potions == 0) return "You have no healing potions.";
            if (Hp == MaxHp) return "You are already at full health.";
            Potions--;
            healed = Math.Min(MaxHp - Hp, 20 + Level * 3);
            Hp += healed;
            return $"You drink the potion and recover {healed} health.";
        }

        /// <summary>Drinks an elixir: all your health back.</summary>
        public string DrinkElixir()
        {
            if (Dead) return null;
            if (Elixirs == 0) return "You have no elixirs.";
            if (Hp == MaxHp) return "You are already at full health.";
            Elixirs--;
            int healed = MaxHp - Hp;
            Hp = MaxHp;
            return $"You drink the elixir and recover {healed} health.";
        }
    }
}
