// Ported from the raylib version (OgreFalls/Shops.cs). Pure game logic: no engine code.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OgreFalls
{
    public enum Ware
    {
        Weapon, Armor, Shield,
        Potion, Arrows, Bow, Lantern,
        FireScroll, ThunderScroll, RecallScroll, Elixir, VigorRing, WardAmulet,
        Healing, Blessing,
        Bag,
        FrostScroll, FireCloak, IslesRing,   // the Shattered Isles (added at the end so older numbers don't shift)
    }

    /// <summary>
    /// Power: attack/defense bonus for gear, or quantity for consumables.
    /// Classes: who may use a weapon, armor or shield (none listed = anyone).
    /// </summary>
    record ShopItem(string Name, Ware Ware, int Power, int Price, string Desc, params PartyClass[] Classes)
    {
        public bool UsableBy(PartyClass c) => Classes.Length == 0 || Classes.Contains(c);
        public string ForWhom => Classes.Length == 0 ? "" : $" ({string.Join(", ", Classes)})";
    }

    /// <summary>What each kind of shop sells in each town, and at what price.</summary>
    static class Shops
    {
        public static string Title(BuildingKind k) => k switch
        {
            BuildingKind.Weapons => "Weaponsmith",
            BuildingKind.Armor => "Armorer",
            BuildingKind.Magic => "Magic Shop",
            BuildingKind.General => "General Store",
            BuildingKind.Temple => "Temple",
            BuildingKind.Inn => "Inn",
            _ => "House",
        };

        public static string Sign(BuildingKind k) => k switch
        {
            BuildingKind.Weapons => "ARMS",
            BuildingKind.Armor => "ARMOR",
            BuildingKind.Magic => "MAGIC",
            BuildingKind.General => "STORE",
            BuildingKind.Temple => "TEMPLE",
            BuildingKind.Inn => "INN",
            _ => "",
        };

        public static string Keeper(BuildingKind k) => k switch
        {
            BuildingKind.Weapons => "smith",
            BuildingKind.Armor => "smith",
            BuildingKind.Magic => "wizard",
            BuildingKind.Temple => "priest",
            _ => "shopkeeper",
        };

        /// <summary>Remote ports and the dangerous east charge more.</summary>
        public static float PriceFactor(Place town) => 1f + 0.3f * town.Continent + (town.IsPort ? 0.12f : 0f);

        const PartyClass Warrior = PartyClass.Warrior, Archer = PartyClass.Archer, Cleric = PartyClass.Cleric, Mage = PartyClass.Mage;

        static int P(int basePrice, Place t) => (int)MathF.Round(basePrice * PriceFactor(t) / 5f) * 5;

        public static List<ShopItem> Stock(BuildingKind kind, Place t)
        {
            bool east = t.Continent >= 1, port = t.IsPort;
            bool isles = t.Continent == 2;   // the Shattered Isles: the east's best, and better still (and less of the lesser stuff)
            var s = new List<ShopItem>();
            switch (kind)
            {
                case BuildingKind.Weapons:
                    // Swords and axes for warriors
                    if (!east) s.Add(new("Short Sword", Ware.Weapon, 3, P(90, t), "+3 attack", Warrior));
                    if (!isles) s.Add(new("Broadsword", Ware.Weapon, 6, P(260, t), "+6 attack", Warrior));
                    if ((port || east) && !isles) s.Add(new("War Axe", Ware.Weapon, 8, P(430, t), "+8 attack", Warrior));
                    if (east) s.Add(new("Ogrebane", Ware.Weapon, 12, P(820, t), "+12 attack. Forged to fell giants.", Warrior));
                    if (isles) s.Add(new("Titanforged Blade", Ware.Weapon, 16, P(1400, t), "+16 attack. Hammered in the shadow of Mount Kharun.", Warrior));
                    // Maces for clerics: also strengthen healing
                    if (!east) s.Add(new("Iron Mace", Ware.Weapon, 3, P(100, t), "+3 attack, stronger heals", Cleric));
                    if (!isles) s.Add(new("Holy Mace", Ware.Weapon, 6, P(280, t), "+6 attack, stronger heals", Cleric));
                    if (east) s.Add(new("Sunhammer", Ware.Weapon, 10, P(720, t), "+10 attack, much stronger heals", Cleric));
                    if (isles) s.Add(new("Dawnbringer", Ware.Weapon, 14, P(1300, t), "+14 attack, the strongest heals", Cleric));
                    // Bows for archers: power their arrows
                    if (!east) s.Add(new("Longbow", Ware.Weapon, 4, P(140, t), "+4 attack, stronger arrows", Archer));
                    if ((port || east) && !isles) s.Add(new("Elven Bow", Ware.Weapon, 7, P(380, t), "+7 attack, stronger arrows", Archer));
                    if (east) s.Add(new("Dragonbone Bow", Ware.Weapon, 11, P(800, t), "+11 attack, deadly arrows", Archer));
                    if (isles) s.Add(new("Stormstring Bow", Ware.Weapon, 15, P(1350, t), "+15 attack, arrows like lightning", Archer));
                    break;
                case BuildingKind.Armor:
                    if (!east) s.Add(new("Leather Armor", Ware.Armor, 2, P(80, t), "+2 defense", Warrior, Archer, Cleric));
                    if (!east) s.Add(new("Studded Leather", Ware.Armor, 3, P(160, t), "+3 defense", Warrior, Archer, Cleric));
                    if (!east) s.Add(new("Chain Mail", Ware.Armor, 4, P(240, t), "+4 defense", Warrior, Cleric));
                    if ((port || east) && !isles) s.Add(new("Scale Mail", Ware.Armor, 6, P(420, t), "+6 defense", Warrior));
                    if (east) s.Add(new("Plate Armor", Ware.Armor, 8, P(760, t), "+8 defense", Warrior));
                    if (isles) s.Add(new("Dragonscale Plate", Ware.Armor, 11, P(1300, t), "+11 defense", Warrior));
                    if (east) s.Add(new("Shadow Leathers", Ware.Armor, 6, P(600, t), "+6 defense", Archer));
                    if (isles) s.Add(new("Wolfpelt Leathers", Ware.Armor, 8, P(1000, t), "+8 defense", Archer));
                    if (east) s.Add(new("Blessed Hauberk", Ware.Armor, 6, P(620, t), "+6 defense", Cleric));
                    if (isles) s.Add(new("Sunward Mail", Ware.Armor, 8, P(1050, t), "+8 defense", Cleric));
                    if (!east) s.Add(new("Silk Robe", Ware.Armor, 2, P(90, t), "+2 defense", Mage));
                    if (!isles) s.Add(new("Enchanted Robe", Ware.Armor, 4, P(320, t), "+4 defense", Mage));
                    if (east) s.Add(new("Archmage Robes", Ware.Armor, 6, P(700, t), "+6 defense", Mage));
                    if (isles) s.Add(new("Frostweave Robes", Ware.Armor, 8, P(1050, t), "+8 defense", Mage));
                    if (!east) s.Add(new("Wooden Shield", Ware.Shield, 1, P(40, t), "+1 defense", Warrior, Cleric));
                    if (!isles) s.Add(new("Iron Shield", Ware.Shield, 2, P(150, t), "+2 defense", Warrior, Cleric));
                    if (east) s.Add(new("Tower Shield", Ware.Shield, 4, P(400, t), "+4 defense", Warrior));
                    break;
                case BuildingKind.Magic:
                    s.Add(new("Fire Scroll", Ware.FireScroll, 1, P(70, t), "A fireball down the corridor ahead."));
                    s.Add(new("Thunder Scroll", Ware.ThunderScroll, 1, P(120, t), "Lightning strikes every foe in sight."));
                    s.Add(new("Elixir", Ware.Elixir, 1, P(110, t), "Restores all health."));
                    if (!east) s.Add(new("Ring of Vigor", Ware.VigorRing, 12, P(380, t), "+12 max health, permanently."));
                    if (east || port) s.Add(new("Amulet of Warding", Ware.WardAmulet, 2, P(520, t), "+2 defense, permanently."));
                    if (isles) s.Add(new("Frost Scroll", Ware.FrostScroll, 1, P(150, t), "Freezes every foe in sight for a few seconds. (Q)"));
                    if (isles) s.Add(new("Fireproof Cloak", Ware.FireCloak, 1, P(700, t), "Lava and burning ground can't hurt you."));
                    if (isles) s.Add(new("Ring of the Isles", Ware.IslesRing, 20, P(650, t), "+20 max health, permanently."));
                    // Staves for mages: power their fire spells
                    if (!east) s.Add(new("Oak Staff", Ware.Weapon, 2, P(80, t), "+2 attack, stronger fire", Mage));
                    if (!isles) s.Add(new("Crystal Staff", Ware.Weapon, 5, P(300, t), "+5 attack, stronger fire", Mage));
                    if (east) s.Add(new("Archmage's Staff", Ware.Weapon, 9, P(760, t), "+9 attack, searing fire", Mage));
                    if (isles) s.Add(new("Emberheart Staff", Ware.Weapon, 13, P(1250, t), "+13 attack, the hottest fire", Mage));
                    break;
                case BuildingKind.General:
                    s.Add(new("Healing Potion", Ware.Potion, 1, P(20, t), "Restores some health. (F)"));
                    s.Add(new("Bundle of Arrows", Ware.Arrows, 10, P(25, t), "Ten arrows for your bow."));
                    s.Add(new("Hunting Bow", Ware.Bow, 1, P(70, t), "Shoot foes from afar. (Z)"));
                    s.Add(new("Lantern", Ware.Lantern, 1, P(90, t), "See further in caves and dungeons."));
                    // Bags strap onto your pack and add slots to it (Buy in GamePlay.cs). Only ten lines fit in a shop,
                    // so the east, which has the bigger bags, leaves out the little pack.
                    if (!east) s.Add(new("Traveler's Pack", Ware.Bag, 8, P(120, t), "+8 bag slots."));
                    if (port || east) s.Add(new("Large Satchel", Ware.Bag, 12, P(300, t), "+12 bag slots."));
                    if (east) s.Add(new("Bottomless Sack", Ware.Bag, 16, P(650, t), "+16 bag slots."));
                    s.Add(new("Merchant's Trunk", Ware.Bag, 32, P(1500, t), "+32 bag slots. The finest money can buy."));
                    break;
                case BuildingKind.Temple:
                    s.Add(new("Healing Prayer", Ware.Healing, 1, P(east ? 40 : 15, t), "Restores all health."));
                    s.Add(new("Blessing of Valor", Ware.Blessing, 3, P(east ? 90 : 60, t), "+3 attack for your next 150 steps."));
                    break;
            }
            return s;
        }
    }
}
