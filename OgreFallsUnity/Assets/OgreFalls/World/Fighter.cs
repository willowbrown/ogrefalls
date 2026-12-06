using System;

namespace OgreFalls.World
{
    /// <summary>
    /// You in a fight: health, attack, defence, level and what you carry that a fight uses, with the rules of
    /// GamePlay.cs (Damage, GainXp, DrinkPotion) and the starting kit of each class (Game.NewGame). Read from your save
    /// if there is one; nothing is written back yet.
    /// </summary>
    sealed class Fighter
    {
        public PartyClass Class;
        public int Hp, MaxHp, BaseAtk, BaseDef, Level, Xp, XpNext, Gold, Kills;
        public int Potions, Arrows, FireScrolls;
        public int WeaponBonus, ArmorBonus;
        public bool Dead => Hp <= 0;

        public int Attack => BaseAtk + WeaponBonus;
        public int Defense => BaseDef + ArmorBonus;

        public static Fighter New(PartyClass cls)
        {
            var f = new Fighter { Class = cls, Hp = 40, MaxHp = 40, BaseAtk = 4, BaseDef = 0, Level = 1, XpNext = 14, Gold = 100, Potions = 2 };
            switch (cls)
            {
                case PartyClass.Warrior: f.Hp = f.MaxHp = 52; f.BaseDef = 1; f.WeaponBonus = 2; break;   // Old Sword
                case PartyClass.Archer: f.Arrows = 20; break;
                case PartyClass.Cleric: f.Hp = f.MaxHp = 38; f.BaseDef = 1; f.ArmorBonus = 1; break;   // Sturdy Robes
                case PartyClass.Mage: f.Hp = f.MaxHp = 30; f.BaseAtk = 3; f.FireScrolls = 1; break;
            }
            return f;
        }

        public static Fighter From(SaveData s)
        {
            if (s == null || s.MaxHp <= 0) return New(s?.PlayerClass ?? PartyClass.Warrior);
            return new Fighter
            {
                Class = s.PlayerClass, Hp = Math.Max(1, s.Hp), MaxHp = s.MaxHp, BaseAtk = s.BaseAtk, BaseDef = s.BaseDef,
                Level = Math.Max(1, s.Level), Xp = s.Xp, XpNext = Math.Max(1, s.XpNext), Gold = s.Gold, Kills = s.Kills,
                Potions = s.Potions, Arrows = s.Arrows, FireScrolls = s.FireScrolls,
                WeaponBonus = s.MyGear != null ? s.MyGear.WeaponBonus : s.WeaponBonus,
                ArmorBonus = (s.MyGear != null ? s.MyGear.ArmorBonus + s.MyGear.ShieldBonus : s.ArmorBonus + s.ShieldBonus) + s.WardBonus,
            };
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
    }
}
