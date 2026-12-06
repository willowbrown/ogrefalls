using System;
using System.Collections.Generic;
using System.Linq;

namespace OgreFalls.World
{
    /// <summary>
    /// Food and gems (GameGoods.cs), and the temple's Blessing of Valor. Food is bought at inns and found in chests;
    /// eating (H) heals you and your companions a little each second for <see cref="MealSecs"/>. Gems are found in
    /// chests and on fallen foes, the rarer ones deeper in, and merchants pay their full worth. Both stack 20 to a bag
    /// slot, and are kept in the save by name (as the raylib game does), so saves carry over either way.
    /// </summary>
    sealed partial class Fighter
    {
        public static readonly string[] Foods = { "Apple", "Bread", "RoastMeat" };
        public static readonly string[] Gems = { "Amethyst", "Ruby", "Sapphire", "Emerald", "Diamond" };
        public const int MealSecs = 10;
        public static bool IsFood(string g) => Array.IndexOf(Foods, g) >= 0;

        /// <summary>Health still to come from what you've eaten, and over how many seconds. Not saved.</summary>
        public int MealLeft, MealSecsLeft;
        /// <summary>The temple's blessing: extra attack for this many seconds. Not saved, as in the raylib game.</summary>
        public int BlessTurns, BlessBonus;

        Dictionary<string, int> Goods => Data.Goods ??= new Dictionary<string, int>();
        public int Count(string g) => Goods.TryGetValue(g, out int n) ? n : 0;

        public static string GoodName(string g) => g == "RoastMeat" ? "Roast meat" : g;

        public static string GoodPlural(string g, int n) => n == 1
            ? g switch
            {
                "Bread" => "a loaf of bread", "RoastMeat" => "a cut of roast meat",
                "Apple" or "Amethyst" or "Emerald" => "an " + GoodName(g).ToLowerInvariant(),
                _ => "a " + GoodName(g).ToLowerInvariant(),
            }
            : $"{n} {g switch { "RoastMeat" => "cuts of roast meat", "Bread" => "loaves of bread", _ => GoodName(g).ToLowerInvariant() + "s" }}";

        /// <summary>What a gem fetches from any merchant, or what food costs at an inn.</summary>
        public static int GoodValue(string g) => g switch
        {
            "Apple" => 4, "Bread" => 10, "RoastMeat" => 25,
            "Amethyst" => 40, "Ruby" => 110, "Sapphire" => 160, "Emerald" => 230, _ => 400,
        };

        /// <summary>The health a meal gives over MealSecs, growing with your level.</summary>
        public int MealHeal(string g) => g switch { "Apple" => 10 + Level, "Bread" => 20 + Level * 2, _ => 35 + Level * 3 };

        /// <summary>Adds what fits in the bag; returns how many went in.</summary>
        public int Gain(string g, int n = 1)
        {
            int took = 0;
            while (took < n && Fits(Count(g))) { Goods[g] = Count(g) + 1; took++; }
            return took;
        }

        public void LoseGood(string g, int n)
        {
            int left = Math.Max(0, Count(g) - n);
            if (left == 0) Goods.Remove(g); else Goods[g] = left;
        }

        /// <summary>Text for a list of finds: the good, or that the bag had no room.</summary>
        public string FindGood(string g, int n = 1)
        {
            int took = Gain(g, n);
            return took == n ? GoodPlural(g, n)
                : took > 0 ? $"{GoodPlural(g, took)} (your bag is full, so you leave the rest)"
                : $"{GoodPlural(g, n)}, but your bag is full so you leave {(n == 1 ? "it" : "them")}";
        }

        /// <summary>A gem fit for how deep you are: amethysts near home, diamonds in the far east.</summary>
        public static string RandomGem(int tier, Random rng)
        {
            int top = Math.Max(1, Math.Min(tier, Gems.Length));
            int pick = rng.Next(top);
            if (rng.NextDouble() < 0.5) pick = Math.Min(pick, rng.Next(top));   // the rarer ones turn up less often
            return Gems[pick];
        }

        public static string RandomFood(Random rng) => rng.NextDouble() switch { < 0.5 => "Apple", < 0.85 => "Bread", _ => "RoastMeat" };

        /// <summary>H: eats the smallest food that makes up what you're missing, or the biggest you have.</summary>
        public string Eat(List<Companion> party)
        {
            var have = Foods.Where(f => Count(f) > 0).ToList();
            if (have.Count == 0) return "You have no food. Innkeepers sell it, and chests sometimes hold some. (H)";
            int missing = MaxHp - Hp;
            if (missing <= 0 && (party == null || party.All(c => c.Hp >= c.MaxHp))) return "You're not hungry. Food heals you over time when you're hurt.";
            var pick = have.FirstOrDefault(f => MealHeal(f) >= missing) ?? have[have.Count - 1];
            return Eat(pick, party);
        }

        public string Eat(string f, List<Companion> party)
        {
            if (Count(f) <= 0) return null;
            LoseGood(f, 1);
            MealLeft += MealHeal(f);
            MealSecsLeft = MealSecs;
            Sounds.Play(Snd.Pickup);
            return $"You eat {GoodPlural(f, 1)}{(party != null && party.Count > 0 ? " and share it round" : "")}. You'll heal over the next {MealSecs} seconds.";
        }

        /// <summary>Once a second: a share of the meal's healing for you and every companion, and the blessing wears down.
        /// Returns how much you healed, and a message if the blessing faded.</summary>
        public (int healed, string note) Tick(List<Companion> party)
        {
            string note = null;
            if (BlessTurns > 0 && --BlessTurns == 0) note = "Your blessing of valor fades.";
            if (MealSecsLeft <= 0 || Dead) return (0, note);
            int share = (MealLeft + MealSecsLeft - 1) / MealSecsLeft;
            MealLeft -= share;
            MealSecsLeft--;
            int heal = Math.Min(MaxHp - Hp, share);
            if (heal > 0) Hp += heal;
            if (party != null) foreach (var c in party) if (c.Hp > 0) c.Hp = Math.Min(c.MaxHp, c.Hp + share);
            if (MealSecsLeft == 0) MealLeft = 0;
            return (Math.Max(0, heal), note);
        }
    }
}
