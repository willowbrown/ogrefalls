using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// The bag window (B): the whole bag as a grid. One slot per piece of gear, one per stack of up to 20 potions,
/// elixirs or scrolls, one for the Scroll of Return, and every slot still free shown empty.
/// Click a slot to use, equip or drop what's in it.
/// </summary>
partial class Game
{
    enum Supply { Potion, Elixir, FireScroll, ThunderScroll, FrostScroll }

    int Have(Supply s) => s switch { Supply.Potion => potions, Supply.Elixir => elixirs, Supply.FireScroll => fireScrolls, Supply.FrostScroll => frostScrolls, _ => thunderScrolls };

    void Lose(Supply s, int n)
    {
        switch (s)
        {
            case Supply.Potion: potions = Math.Max(0, potions - n); break;
            case Supply.Elixir: elixirs = Math.Max(0, elixirs - n); break;
            case Supply.FireScroll: fireScrolls = Math.Max(0, fireScrolls - n); break;
            case Supply.FrostScroll: frostScrolls = Math.Max(0, frostScrolls - n); break;
            default: thunderScrolls = Math.Max(0, thunderScrolls - n); break;
        }
    }

    static readonly Color HealRed = C(220, 30, 50), ElixirGold = C(250, 190, 40), FireOrange = C(250, 110, 20),
        ThunderBlue = C(80, 160, 255), ReturnPurple = C(170, 90, 255);

    static (string Name, string Info, Texture2D Icon, string Use) SupplyLook(Supply s) => s switch
    {
        Supply.Potion => ("Healing potion", "Restores some health. (F)", PotionIcon(HealRed), "Drink one"),
        Supply.Elixir => ("Elixir", "Restores all health. (G)", PotionIcon(ElixirGold), "Drink one"),
        Supply.FireScroll => ("Fire scroll", "A fireball down the corridor ahead. (X)", ScrollIcon(FireOrange), "Read one"),
        Supply.FrostScroll => ("Frost scroll", "Freezes every foe in sight for a few seconds. (Q)", ScrollIcon(C(170, 225, 255)), "Read one"),
        _ => ("Thunder scroll", "Lightning strikes every foe in sight. (C)", ScrollIcon(ThunderBlue), "Read one"),
    };

    void InventoryMenu()
    {
        var d = new Dialog { Title = $"Bag  ({BagUsed}/{BagSize} slots)", GridCols = BagSize > 96 ? 24 : 16 };   // a huge bag gets smaller slots
        d.Lines.Add($"You: {myGear.Describe()}");
        foreach (var c in party) d.Lines.Add($"{c.Name}: {c.Kit.Describe()}");
        d.Lines.Add($"Quiver: {arrows}/{QuiverSize} arrows.    Bags: backpack ({BaseBagSlots})"
                    + string.Concat(extraBags.Select(b => $" + {BagName(b)} ({b})"))
                    + (extraBags.Count < MaxExtraBags ? $".  Room for {MaxExtraBags - extraBags.Count} more." : "."));

        if (hasRecall)
        {
            string when = recallCooldown > 0 ? $"Ready in {RecallWait}." : "Ready.";
            d.Grid.Add(new GridCell("Scroll of Return", $"Back to your inn. {when} (R)", ScrollIcon(ReturnPurple), 1, () => RecallMenu(0),
                recallCooldown > 0 ? null : ReturnPurple, recallCooldown / (float)RecallCooldownSecs));
        }
        foreach (var s in Enum.GetValues<Supply>())
        {
            var (name, info, icon, _) = SupplyLook(s);
            for (int left = Have(s); left > 0; left -= StackSize)
            {
                int n = Math.Min(StackSize, left);
                d.Grid.Add(new GridCell(name, info, icon, n, () => SupplyMenu(s, n)));
            }
        }
        foreach (var g in Foods.Concat(Gems))   // food, then gems (GameGoods.cs)
            for (int left = Count(g); left > 0; left -= StackSize)
            {
                int n = Math.Min(StackSize, left);
                d.Grid.Add(new GridCell(GoodName(g), GoodInfo(g), GoodIcon(g), n, () => GoodMenu(g, n)));
            }
        foreach (var item in bag)
        {
            var now = myGear.Get(item.Slot);
            bool better = item.UsableBy(playerClass) && item.Power > (now?.Power ?? 0);
            d.Grid.Add(new GridCell(item.Name, $"+{item.Power} {item.Stat}{item.ForWhom}{(better ? "   Better than yours!" : "")}   Sells for {item.SellPrice}g.",
                GearIcon(item), 1, () => ItemMenu(item, 0), better ? Green : null));
        }
        // The rest of the bag, empty, so you can see how much room is left.
        while (d.Grid.Count < BagSize) d.Grid.Add(new GridCell("Empty slot", "", null));

        d.Options.Add(("Take off gear", TakeOffMenu));
        d.Options.Add(("Close", null));
        dialog = d;
    }

    /// <summary>What to do with a stack of potions, elixirs or scrolls.</summary>
    void SupplyMenu(Supply s, int stack)
    {
        var (name, info, _, use) = SupplyLook(s);
        var d = new Dialog
        {
            Title = name,
            Lines = { info, $"You carry {Have(s)}, {StackSize} to a bag slot." },
        };
        d.Options.Add((use, () =>
        {
            switch (s)
            {
                case Supply.Potion: DrinkPotion(); break;
                case Supply.Elixir: DrinkElixir(); break;
                case Supply.FireScroll: CastFire(); break;
                case Supply.FrostScroll: CastFrost(); break;
                default: CastThunder(); break;
            }
        }));
        d.Options.Add(("Drop one", () => { Lose(s, 1); Log($"You leave a {name.ToLower()} behind.", Gray); InventoryMenu(); }));
        if (stack > 1)
            d.Options.Add(($"Drop this stack ({stack})", () => { Lose(s, stack); Log($"You leave {stack} of them behind.", Gray); InventoryMenu(); }));
        d.Options.Add(("Back", InventoryMenu));
        dialog = d;
    }

    /// <summary>The picture for a piece of gear: its kind from its name, its colour from what it's made of.</summary>
    static Texture2D GearIcon(GearItem g)
    {
        string n = g.Name.ToLowerInvariant();
        bool Has(string s) => n.Contains(s);
        switch (g.Slot)
        {
            case Ware.Weapon:
                if (Has("bow"))
                    return BowIcon(Has("storm") ? C(140, 180, 255) : Has("dragonbone") ? C(225, 215, 190) : Has("elven") ? C(150, 190, 100) : Has("long") ? C(150, 100, 50) : C(135, 90, 50));
                if (Has("staff") || Has("stick"))
                    return StaffIcon(Has("emberheart") ? C(255, 140, 40) : Has("archmage") ? C(255, 90, 60) : Has("crystal") ? C(120, 220, 255) : Has("oak") ? C(110, 200, 90) : C(170, 140, 100));
                if (Has("mace") || Has("hammer") || Has("cudgel") || Has("dawnbringer"))
                    return MaceIcon(Has("dawn") ? C(255, 235, 150) : Has("sun") ? C(250, 200, 70) : Has("holy") ? C(235, 235, 205) : Has("cudgel") ? C(140, 95, 55) : C(165, 165, 175));
                if (Has("axe")) return AxeIcon(C(185, 185, 195));
                return SwordIcon(Has("titanforged") ? C(255, 150, 70) : Has("ogrebane") ? C(150, 230, 140) : Has("knife") || Has("old") ? C(160, 160, 165) : C(205, 210, 222));
            case Ware.Armor:
                if (Has("robe") || Has("tunic"))
                    return RobeIcon(Has("frostweave") ? C(170, 215, 250) : Has("silk") ? C(140, 190, 235) : Has("enchanted") ? C(150, 90, 210) : Has("archmage") ? C(55, 65, 170)
                        : Has("sturdy") ? C(150, 110, 70) : C(165, 150, 115));
                return ArmorIcon(Has("dragonscale") ? C(170, 60, 45) : Has("wolfpelt") ? C(200, 200, 205) : Has("sunward") ? C(240, 210, 120) : Has("shadow") ? C(70, 65, 85) : Has("studded") ? C(120, 80, 45) : Has("leather") ? C(155, 105, 60)
                    : Has("chain") ? C(170, 175, 185) : Has("scale") ? C(110, 160, 145) : Has("plate") ? C(210, 215, 225)
                    : Has("hauberk") ? C(225, 210, 160) : C(160, 160, 165));
            default:
                return ShieldIcon(Has("wood") ? C(150, 105, 60) : Has("tower") ? C(205, 210, 220) : C(160, 165, 175));
        }
    }
}
