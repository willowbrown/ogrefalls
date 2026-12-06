using System;
using System.Collections.Generic;
using System.Linq;

namespace OgreFalls.World
{
    /// <summary>
    /// Shopkeepers with a memory (ShopTalk.cs). Each shop remembers how often you've visited and how much you've spent
    /// there (kept in the save, as before), and knows what you've done out in the world. Regulars and heroes get a
    /// discount and a better price when they sell; once a trip into town you may haggle. The keeper also looks you
    /// over: sends you to the temple when you're hurt, notices an empty purse, and points out the best upgrade in the
    /// shop for you or one of your companions. Inns sell food for the road (GameGoods.ProvisionsMenu).
    /// </summary>
    sealed partial class Trade
    {
        readonly Random rng = new Random();
        // This trip into town only: shops you've haggled with, and the extra discount each one agreed to.
        readonly Dictionary<string, int> haggled = new Dictionary<string, int>();
        // What the keeper said when you walked in, kept while you browse so it doesn't change after every purchase.
        string shopTalkFor = "";
        List<string> shopTalk = new List<string>();

        Dictionary<string, int> Spent => me.Data.ShopSpent ??= new Dictionary<string, int>();
        Dictionary<string, int> Visits => me.Data.ShopVisits ??= new Dictionary<string, int>();
        static int Get(Dictionary<string, int> d, string k) => d.TryGetValue(k, out int n) ? n : 0;

        static string ShopKey(Npc npc) => $"{npc.Town?.Key}:{npc.Shop}";

        /// <summary>0 = a stranger, 1 = a regular (spent 250+), 2 = a favourite customer (spent 800+).</summary>
        int Loyalty(Npc npc) => Get(Spent, ShopKey(npc)) switch { >= 800 => 2, >= 250 => 1, _ => 0 };

        static readonly string[] BossOrder = { "spiderqueen", "banditlord", "wraithlord", "ogreking", "hrimfang", "cinderqueen", "oldgnasher", "morvanna" };

        /// <summary>How many of the great foes you've slain: every shopkeeper has heard.</summary>
        int Fame => BossOrder.Count(b => me.Flags.Contains("slain:" + b));

        /// <summary>Percent off: 5 per loyalty step, 3 per boss slain, plus whatever haggling won. At most 25.</summary>
        int DiscountPct(Npc npc) => Math.Min(25, Loyalty(npc) * 5 + Fame * 3 + Get(haggled, ShopKey(npc)));

        int PriceFor(ShopItem item, Npc npc) => Math.Max(1, (int)Math.Round(item.Price * (100 - DiscountPct(npc)) / 100f));

        /// <summary>Regulars get more when they sell: half the value, plus 5% of it per loyalty step.</summary>
        int SellPriceAt(int price, Npc npc) => (int)Math.Round(price * (1f + Loyalty(npc) * 0.1f));

        void NoteSpent(Npc npc, int amount)
        {
            string key = ShopKey(npc);
            int before = Loyalty(npc);
            Spent[key] = Get(Spent, key) + amount;
            int after = Loyalty(npc);
            if (after > before)
                say(after == 1
                    ? $"{npc.Name} smiles. \"You're becoming a regular! 5% off for you from now on.\""
                    : $"{npc.Name} beams. \"My favourite customer! 10% off, always.\"");
        }

        /// <summary>A new trip into town: every shop will listen to haggling again.</summary>
        public void ForgetHaggling() { haggled.Clear(); shopTalkFor = ""; }

        string Pick(params string[] lines) => lines[rng.Next(lines.Length)];

        List<Companion> Mates => me.Data.Party ?? new List<Companion>();

        /// <summary>The keeper's greeting and remarks when you walk in (two to four short lines).</summary>
        List<string> ShopChatter(Npc npc, IReadOnlyList<ShopItem> stock)
        {
            string key = ShopKey(npc);
            int visits = Get(Visits, key);
            Visits[key] = visits + 1;
            int loyal = Loyalty(npc);
            string cls = me.Class.ToString().ToLowerInvariant();
            var flags = me.Flags;
            var lines = new List<string>();

            lines.Add(visits == 0 ? Greeting(npc.Shop) : loyal switch
            {
                2 => Pick("My favourite customer! Come in, come in.", "Ah, it's you! I set aside the good stock for you.",
                          "Back again! You keep this shop afloat, you know."),
                1 => Pick("A familiar face! Good to see you again.", "Welcome back, friend. What'll it be today?",
                          $"The {cls} returns! Have a look."),
                _ => Pick($"Back again? {Greeting(npc.Shop)}", "Oh, you again. Still browsing?", $"Welcome back, {cls}."),
            });

            string deed = BossOrder.LastOrDefault(b => flags.Contains("slain:" + b)) switch
            {
                "spiderqueen" => "Heard you squashed the Spider Queen. Good riddance to her!",
                "banditlord" => "You're the one who took down the Bandit Lord! The roads are safer thanks to you.",
                "wraithlord" => "They say you sent the Wraith Lord back to his grave. I don't charge heroes full price.",
                "ogreking" => "The Ogre King, slain! Your name will be sung in every tavern.",
                "hrimfang" => "Jarl Hrimfang, dead in his own caverns! Rimeholm will sleep warm tonight.",
                "cinderqueen" => "The Cinder Queen, put out like a candle! The miners are already going back to the Obsidian Halls.",
                "morvanna" => "The Ember Witch, beaten! Free drinks, free bread, free anything. Well, almost anything.",
                "oldgnasher" => "Old Gnasher, dead! The fishing boats are out on the water again, first time in years.",
                _ => null,
            };
            if (deed != null) lines.Add(deed);

            bool shop = npc.Shop != BuildingKind.Temple;
            int cheapest = stock.Count > 0 ? stock.Min(s => PriceFor(s, npc)) : 0;
            if (shop && me.Hp < me.MaxHp * 0.35f)
                lines.Add(Pick("You're bleeding on my floor! The temple will patch you up.", "You look half dead, friend. See the priest before you go anywhere."));
            else if (me.Gold < cheapest)
                lines.Add(Pick("Your purse looks a little light. Sell me something, perhaps?", "Just looking? Come back when you've found some gold."));

            if (AdviceFor(npc, stock) is string tip) lines.Add(tip);

            if (lines.Count < 4 && rng.NextDouble() < 0.4 && npc.Town != null)
            {
                lines.Add(npc.Town.Continent == 2
                    ? Pick("Ice on Rimeholm, fire on Cinderreach, and the Witch's mountain in the middle. Strange islands, ours.",
                           "The Witch's raiders come ashore at night. If you see torches on the beach, run.",
                           "A Frost Scroll will hold a pack of wolves still long enough to run. Or to stab them, your choice.")
                    : flags.Contains("slain:ogreking")
                    ? $"A sea chart, you say? Captain Brannoc at {Quests?.EastPortName ?? "the eastern port"} is the only one mad enough to sail it."
                    : !flags.Contains("seal")
                    ? "Word is the Bandit Lord holds the Old Keep, and the Captain's Seal with him."
                    : npc.Town.Continent == 0
                        ? "With that seal, the ferry will take you east. Mind the ogres over there."
                        : "The Ogre King sits beneath the falls. Few who go in come back out.");
            }
            return lines;
        }

        /// <summary>The keeper's suggestion: an upgrade from this shop, or the supply you're short of.</summary>
        string AdviceFor(Npc npc, IReadOnlyList<ShopItem> stock)
        {
            switch (npc.Shop)
            {
                case BuildingKind.Weapons or BuildingKind.Armor or BuildingKind.Magic:
                {
                    var people = new List<(string Who, PartyClass Class, Gear Kit)> { ("you", me.Class, me.MyGear) };
                    people.AddRange(Mates.Where(c => !c.Remote).Select(c => (c.Name, c.Class, c.Kit)));
                    foreach (var (who, cls, kit) in people)
                    {
                        var spare = me.Bag.Where(g => g.UsableBy(cls) && g.Power > (kit.Get(g.Slot)?.Power ?? 0)).OrderByDescending(g => g.Power).FirstOrDefault();
                        if (spare != null)
                            return who == "you"
                                ? $"Why carry that {spare.Name} in your bag? Put it on! (B, then pick it.)"
                                : $"That {spare.Name} in your bag would do {who} more good than sitting there.";
                        var better = stock.Where(s => s.Ware is Ware.Weapon or Ware.Armor or Ware.Shield && s.UsableBy(cls)
                                                      && s.Power > (kit.Get(s.Ware)?.Power ?? 0)).ToList();
                        if (better.Count == 0) continue;
                        var buy = better.Where(s => PriceFor(s, npc) <= me.Gold).OrderByDescending(s => s.Power).FirstOrDefault();
                        string cl = cls.ToString().ToLowerInvariant();
                        if (buy != null)
                            return who == "you"
                                ? $"The {buy.Name} would suit a {cl} like you: {buy.Desc}, {PriceFor(buy, npc)} gold."
                                : $"Your {cl}, {who}, could use the {buy.Name} ({buy.Desc}, {PriceFor(buy, npc)} gold).";
                        var save = better.OrderBy(s => s.Price).First();
                        string now = kit.Get(save.Ware)?.Name is string old ? $"that {old}" : "what you've got";
                        if (who == "you") return $"Save up for the {save.Name} ({PriceFor(save, npc)} gold). It's a real step up from {now}.";
                    }
                    if (npc.Shop == BuildingKind.Magic && !me.Flags.Contains("vigor") && stock.Any(s => s.Ware == Ware.VigorRing))
                        return "Your gear's in good shape. A Ring of Vigor would keep you on your feet longer, though.";
                    return npc.Shop == BuildingKind.Magic ? null : "Your gear's as good as anything I've got. Take care of it.";
                }
                case BuildingKind.General:
                    if (me.Potions < 2) return "Low on potions? I wouldn't set foot in a cave without a few.";
                    if (me.HasBow && me.Arrows < 10) return "Your quiver's nearly empty. Arrows are cheap; dying isn't.";
                    if (!me.HasLantern) return "Heading underground? A lantern lets you see what's coming.";
                    if (!me.HasBow) return "A hunting bow lets you hit things before they reach you.";
                    return null;
                case BuildingKind.Temple:
                    if (me.Hp < me.MaxHp * 0.7f) return "You're wounded, child. A healing prayer will mend you and all your companions.";
                    if (Mates.Any(c => c.Hp < c.MaxHp * 0.7f)) return "Your companions carry wounds. Let the temple mend them.";
                    return me.BlessTurns > 0 ? null : "A blessing of valor before a hard fight has saved many a life.";
            }
            return null;
        }

        /// <summary>Once per trip into town per shop. Friendly keepers and famous heroes are easier to talk down.</summary>
        void Haggle(Npc npc)
        {
            string key = ShopKey(npc);
            if (haggled.ContainsKey(key)) return;
            double chance = Math.Min(0.85, 0.3 + Loyalty(npc) * 0.15 + Fame * 0.08);
            bool won = rng.NextDouble() < chance;
            haggled[key] = won ? 8 : 0;
            string line = won
                ? Pick("Fine, fine! 8% off, but only because I like you.", "You drive a hard bargain. 8% off, today only.",
                       "Ha! All right, all right. 8% off for this visit.")
                : Pick("My prices are fair, friend. Take it or leave it.", "Haggle all you like. The price stays.",
                       "And feed my children on what, exactly? No.");
            shopTalk.Add($"{npc.Name}: \"{line}\"");
            Sounds.Play(won ? Snd.Coin : Snd.Bump, 0.7f);
            say(won ? $"{npc.Name} agrees to 8% off this visit." : $"{npc.Name} won't budge on price.");
            Shop(npc);
        }

        /// <summary>For tests: how a shop's prices stand for you, and a haggle.</summary>
        internal int Discount(Npc npc) => DiscountPct(npc);
        internal void HaggleNow(Npc npc) => Haggle(npc);
        internal bool Haggled(Npc npc) => haggled.ContainsKey(ShopKey(npc));

        // ------------------------------------------------------------------ food at the inn (GameGoods.ProvisionsMenu)

        void Provisions(Npc npc)
        {
            var d = new Dialog { Title = $"{map().Name}  -  Provisions" };
            d.Lines.Add($"{npc.Name}: \"Fresh from the kitchen. Good for the road.\"");
            d.Lines.Add($"You have {me.Gold} gold.   Bag: {me.BagUsed}/{me.BagSize}");
            foreach (var food in Fighter.Foods)
            {
                var f = food;
                int price = Fighter.GoodValue(f) * ((Town(npc)?.Continent ?? 0) >= 1 ? 2 : 1);
                d.Options.Add(($"{Fighter.GoodName(f)}  -  {price}g   Heals {me.MealHeal(f)} over {Fighter.MealSecs} s.  (you have {me.Count(f)})", () =>
                {
                    if (me.Gold < price) say($"You can't afford the {Fighter.GoodName(f).ToLowerInvariant()}.");
                    else if (me.Gain(f) == 0) say("Your bag is full.");
                    else { me.Gold -= price; Sounds.Play(Snd.Coin); say($"You buy {Fighter.GoodPlural(f, 1)}."); }
                    Provisions(npc);
                }));
            }
            d.Options.Add(("Back", () => Inn(npc)));
            show(d);
        }
    }
}
