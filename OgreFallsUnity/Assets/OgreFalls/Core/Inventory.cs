// Ported from the raylib version (OgreFalls/Inventory.cs). Pure game logic: no engine code.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OgreFalls
{
    /// <summary>A weapon, armor or shield. Lives in the bag or in someone's equipment slot.</summary>
    class GearItem
    {
        public string Name = "";
        public Ware Slot;
        public int Power, Value;
        public PartyClass[] Classes = Array.Empty<PartyClass>();

        public bool UsableBy(PartyClass c) => Classes.Length == 0 || Classes.Contains(c);
        public string ForWhom => Classes.Length == 0 ? "" : $" ({string.Join(", ", Classes)})";
        public string Stat => Slot == Ware.Weapon ? "attack" : "defense";
        public string Short => $"{Name} +{Power}";
        public string Label => $"{Name}  +{Power} {Stat}{ForWhom}";
        public int SellPrice => Math.Max(1, Value / 2);

        public static GearItem From(ShopItem s) => new() { Name = s.Name, Slot = s.Ware, Power = s.Power, Value = s.Price, Classes = s.Classes };
        public static GearItem Basic(string name, Ware slot, int power, params PartyClass[] classes) =>
            new() { Name = name, Slot = slot, Power = power, Value = 10 + power * 30, Classes = classes };
    }

    /// <summary>What one person is wearing.</summary>
    class Gear
    {
        public GearItem? Weapon, Armor, Shield;

        public int WeaponBonus => Weapon?.Power ?? 0;
        public int ArmorBonus => Armor?.Power ?? 0;
        public int ShieldBonus => Shield?.Power ?? 0;

        public GearItem? Get(Ware slot) => slot switch { Ware.Weapon => Weapon, Ware.Armor => Armor, _ => Shield };

        /// <summary>Puts the item in its slot and returns whatever was there before.</summary>
        public GearItem? Set(Ware slot, GearItem? item)
        {
            var old = Get(slot);
            switch (slot)
            {
                case Ware.Weapon: Weapon = item; break;
                case Ware.Armor: Armor = item; break;
                default: Shield = item; break;
            }
            return old;
        }

        public static string SlotName(Ware slot) => slot switch { Ware.Weapon => "weapon", Ware.Armor => "armor", _ => "shield" };

        public string Describe() =>
            $"{Weapon?.Short ?? "bare hands"}, {Armor?.Short ?? "no armor"}, {Shield?.Short ?? "no shield"}";
    }
}
