using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>Food you eat to heal slowly, and gems you sell for gold. Both stack 20 to a bag slot.</summary>
enum Good { Apple, Bread, RoastMeat, Amethyst, Ruby, Sapphire, Emerald, Diamond }

/// <summary>
/// Food and gems (GameGoods.cs). Food: bought at inns, found in chests; eating one (H) heals you and your
/// companions a little each second for MealSecs. Gems: found in chests and on fallen foes, the rarer ones
/// deeper in; merchants pay their full worth.
/// </summary>
partial class Game
{
    readonly Dictionary<Good, int> goods = new();
    const int MealSecs = 10;
    int mealLeft, mealSecs;   // health still to come from what you've eaten, and over how many seconds

    static readonly Good[] Foods = { Good.Apple, Good.Bread, Good.RoastMeat };
    static readonly Good[] Gems = { Good.Amethyst, Good.Ruby, Good.Sapphire, Good.Emerald, Good.Diamond };
    static bool IsFood(Good g) => g <= Good.RoastMeat;

    int Count(Good g) => goods.GetValueOrDefault(g);
    int GoodsSlots => goods.Values.Sum(Stacks);

    static string GoodName(Good g) => g switch { Good.RoastMeat => "Roast meat", _ => g.ToString() };
    static string GoodPlural(Good g, int n) => n == 1
        ? g switch
        {
            Good.Bread => "a loaf of bread", Good.RoastMeat => "a cut of roast meat",
            Good.Apple or Good.Amethyst or Good.Emerald => "an " + GoodName(g).ToLower(),
            _ => "a " + GoodName(g).ToLower(),
        }
        : $"{n} {g switch { Good.RoastMeat => "cuts of roast meat", Good.Bread => "loaves of bread", _ => GoodName(g).ToLower() + "s" }}";

    /// <summary>What a gem fetches from any merchant, or what food costs at an inn.</summary>
    static int GoodValue(Good g) => g switch
    {
        Good.Apple => 4, Good.Bread => 10, Good.RoastMeat => 25,
        Good.Amethyst => 40, Good.Ruby => 110, Good.Sapphire => 160, Good.Emerald => 230, _ => 400,
    };

    /// <summary>The health a meal gives over MealSecs, growing with your level.</summary>
    int MealHeal(Good g) => g switch { Good.Apple => 10 + level, Good.Bread => 20 + level * 2, _ => 35 + level * 3 };

    static Color GoodColor(Good g) => g switch
    {
        Good.Amethyst => C(170, 90, 230), Good.Ruby => C(225, 30, 55), Good.Sapphire => C(40, 90, 235),
        Good.Emerald => C(30, 190, 90), Good.Diamond => C(215, 240, 255), _ => White,
    };

    static Texture2D GoodIcon(Good g) => g switch
    {
        Good.Apple => AppleIcon(), Good.Bread => BreadIcon(), Good.RoastMeat => MeatIcon(),
        _ => GemIcon(GoodColor(g)),
    };

    string GoodInfo(Good g) => IsFood(g)
        ? $"Eat it (H) to heal you and your companions {MealHeal(g)} over {MealSecs} seconds."
        : $"A merchant will pay up to {GoodValue(g)} gold for it.";

    /// <summary>Adds what fits in the bag; returns how many went in.</summary>
    int Gain(Good g, int n = 1)
    {
        int took = 0;
        while (took < n && Fits(Count(g))) { goods[g] = Count(g) + 1; took++; }
        return took;
    }

    void LoseGood(Good g, int n)
    {
        int left = Math.Max(0, Count(g) - n);
        if (left == 0) goods.Remove(g); else goods[g] = left;
    }

    // ------------------------------------------------------------------ eating

    /// <summary>H: eats the smallest food that makes up what you're missing, or the biggest you have.</summary>
    void Eat()
    {
        var have = Foods.Where(f => Count(f) > 0).ToList();
        if (have.Count == 0) { Log("You have no food. Innkeepers sell it, and chests sometimes hold some. (H)", Gray); return; }
        int missing = maxHp - hp;
        if (missing <= 0 && party.All(c => c.Hp >= c.MaxHp)) { Log("You're not hungry. Food heals you over time when you're hurt.", Gray); return; }
        var pick = have.FirstOrDefault(f => MealHeal(f) >= missing, have[^1]);
        Eat(pick);
    }

    void Eat(Good f)
    {
        if (Count(f) <= 0) return;
        LoseGood(f, 1);
        mealLeft += MealHeal(f);
        mealSecs = MealSecs;
        Sfx.Play(Snd.Pickup);
        Log($"You eat {GoodPlural(f, 1)}{(party.Count > 0 ? " and share it round" : "")}. You'll heal over the next {MealSecs} seconds.", Green);
    }

    /// <summary>Once a second (TickTurn): a share of the meal's healing, for you and every companion.</summary>
    void DigestTick()
    {
        if (mealSecs <= 0) return;
        int share = (mealLeft + mealSecs - 1) / mealSecs;
        mealLeft -= share;
        mealSecs--;
        if (state != GameState.Playing) return;
        int heal = Math.Min(maxHp - hp, share);
        if (heal > 0) { hp += heal; AddFloat(InFront, $"+{heal}", Green); }
        foreach (var c in party) if (c.Hp > 0) c.Hp = Math.Min(c.MaxHp, c.Hp + share);
        if (mealSecs == 0) mealLeft = 0;
    }

    // ------------------------------------------------------------------ finding them

    /// <summary>A gem fit for how deep you are: amethysts near home, diamonds in the far east.</summary>
    Good RandomGem(int tier)
    {
        int top = Math.Clamp(tier, 1, Gems.Length);
        int pick = rng.Next(top);
        if (rng.NextDouble() < 0.5) pick = Math.Min(pick, rng.Next(top));   // the rarer ones turn up less often
        return Gems[pick];
    }

    Good RandomFood() => rng.NextDouble() switch { < 0.5 => Good.Apple, < 0.85 => Good.Bread, _ => Good.RoastMeat };

    /// <summary>Text for a chest's list of finds: the good, or that the bag had no room.</summary>
    string FindGood(Good g, int n = 1)
    {
        int took = Gain(g, n);
        return took == n ? GoodPlural(g, n)
            : took > 0 ? $"{GoodPlural(g, took)} (your bag is full, so you leave the rest)"
            : $"{GoodPlural(g, n)}, but your bag is full so you leave {(n == 1 ? "it" : "them")}";
    }

    /// <summary>Now and then a fallen foe had a gem on it; a boss always does, and a good one.</summary>
    void FoeGem(Enemy e)
    {
        bool boss = e.Has(Trait.Boss);
        if (!boss && rng.NextDouble() >= 0.06) return;
        int tier = Math.Max(1, map.Tier) + (boss ? 2 : 0);
        var gem = RandomGem(tier);
        if (Gain(gem) > 0) { Log($"The {e.Name} was carrying {GoodPlural(gem, 1)}!", GoodColor(gem)); Sfx.Play(Snd.Treasure, 0.5f, 0f); }
        else Log($"The {e.Name} had {GoodPlural(gem, 1)}, but your bag is full.", Gray);
    }

    // ------------------------------------------------------------------ buying food at the inn

    void ProvisionsMenu()
    {
        var d = new Dialog
        {
            Title = $"{map.Name}  -  Provisions",
            Lines = { "Innkeeper: \"Fresh from the kitchen. Good for the road.\"", $"You have {gold} gold.   Bag: {BagUsed}/{BagSize}" },
        };
        foreach (var f in Foods)
        {
            int price = GoodValue(f) * (map.Place?.Continent >= 1 ? 2 : 1);
            d.Options.Add(($"{GoodName(f)}  -  {price}g   Heals {MealHeal(f)} over {MealSecs} s.  (you have {Count(f)})", () =>
            {
                if (gold < price) Log($"You can't afford the {GoodName(f).ToLower()}.", Red);
                else if (Gain(f) == 0) Log("Your bag is full.", Red);
                else { gold -= price; Sfx.Play(Snd.Coin); Log($"You buy {GoodPlural(f, 1)}.", GoldC); }
                ProvisionsMenu();
            }
            ));
        }
        d.Options.Add(("Back", InnDialog));
        dialog = d;
    }

    // ------------------------------------------------------------------ in the bag

    void GoodMenu(Good g, int stack)
    {
        var d = new Dialog { Title = GoodName(g), Lines = { GoodInfo(g), $"You carry {Count(g)}, {StackSize} to a bag slot." } };
        if (IsFood(g)) d.Options.Add(("Eat one", () => Eat(g)));
        d.Options.Add(("Drop one", () => { LoseGood(g, 1); Log($"You leave {GoodPlural(g, 1)} behind.", Gray); InventoryMenu(); }));
        if (stack > 1)
            d.Options.Add(($"Drop this stack ({stack})", () => { LoseGood(g, stack); Log($"You leave {GoodPlural(g, stack)} behind.", Gray); InventoryMenu(); }));
        d.Options.Add(("Back", InventoryMenu));
        dialog = d;
    }
}
