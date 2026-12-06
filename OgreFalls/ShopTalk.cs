using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// Shopkeepers with a memory. Each shop remembers how often you've visited and how much you've spent there, and
/// knows what you've done out in the world. Regulars and heroes get a discount and a better price when they sell;
/// once a visit you may haggle. The keeper also looks you over: sends you to the temple when you're hurt, notices
/// an empty purse, and points out the best upgrade in the shop for you or one of your companions.
/// All of it is worked out by the game itself: no internet, nothing to pay for.
/// </summary>
partial class Game
{
    // Saved with the game (see SaveGame / LoadGame). Keyed by ShopKey.
    Dictionary<string, int> shopSpent = new(), shopVisits = new();
    // This trip into town only: shops you've haggled with, and the extra discount each one agreed to.
    readonly Dictionary<string, int> haggled = new();
    // What the keeper said when you walked in, kept while you browse so it doesn't change after every purchase.
    string shopTalkFor = "";
    List<string> shopTalk = new();

    static string ShopKey(Npc npc) => $"{npc.Town?.Key}:{npc.Shop}";

    /// <summary>0 = a stranger, 1 = a regular (spent 250+), 2 = a favourite customer (spent 800+).</summary>
    int Loyalty(Npc npc) => shopSpent.GetValueOrDefault(ShopKey(npc)) switch { >= 800 => 2, >= 250 => 1, _ => 0 };

    static readonly string[] BossOrder = { "spiderqueen", "banditlord", "wraithlord", "ogreking", "hrimfang", "cinderqueen", "oldgnasher", "morvanna" };

    /// <summary>How many of the great foes you've slain: every shopkeeper has heard.</summary>
    int Fame => BossOrder.Count(b => flags.Contains("slain:" + b));

    /// <summary>Percent off: 5 per loyalty step, 3 per boss slain, plus whatever haggling won. At most 25.</summary>
    int DiscountPct(Npc npc) =>
        Math.Min(25, Loyalty(npc) * 5 + Fame * 3 + haggled.GetValueOrDefault(ShopKey(npc)));

    int PriceFor(ShopItem item, Npc npc) => Math.Max(1, (int)MathF.Round(item.Price * (100 - DiscountPct(npc)) / 100f));

    /// <summary>Regulars get more when they sell: half the value, plus 5% of it per loyalty step.</summary>
    int SellPriceAt(int price, Npc npc) => (int)MathF.Round(price * (1f + Loyalty(npc) * 0.1f));

    void NoteSpent(Npc npc, int amount)
    {
        string key = ShopKey(npc);
        int before = Loyalty(npc);
        shopSpent[key] = shopSpent.GetValueOrDefault(key) + amount;
        int after = Loyalty(npc);
        if (after > before)
            Log(after == 1
                ? $"{npc.Name} smiles. \"You're becoming a regular! 5% off for you from now on.\""
                : $"{npc.Name} beams. \"My favourite customer! 10% off, always.\"", GoldC);
    }

    /// <summary>A new trip into town: every shop will listen to haggling again.</summary>
    void ForgetHaggling() { haggled.Clear(); shopTalkFor = ""; }

    // ------------------------------------------------------------------ what the keeper says

    /// <summary>The keeper's greeting and remarks when you walk in (two to four short lines).</summary>
    List<string> ShopChatter(Npc npc, IReadOnlyList<ShopItem> stock)
    {
        string key = ShopKey(npc);
        int visits = shopVisits.GetValueOrDefault(key);
        shopVisits[key] = visits + 1;
        int loyal = Loyalty(npc);
        string cls = playerClass.ToString().ToLower();
        var say = new List<string>();

        // Hello: a stranger hears the shop's usual welcome, a regular is remembered.
        say.Add(visits == 0 ? Greeting(npc.Shop) : loyal switch
        {
            2 => Pick("My favourite customer! Come in, come in.", "Ah, it's you! I set aside the good stock for you.",
                      "Back again! You keep this shop afloat, you know."),
            1 => Pick("A familiar face! Good to see you again.", "Welcome back, friend. What'll it be today?",
                      $"The {cls} returns! Have a look."),
            _ => Pick($"Back again? {Greeting(npc.Shop)}", "Oh, you again. Still browsing?", $"Welcome back, {cls}."),
        });

        // What they've heard about you: the latest great foe you've slain.
        string? deed = BossOrder.LastOrDefault(b => flags.Contains("slain:" + b)) switch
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
        if (deed != null) say.Add(deed);

        // How you look.
        bool shop = npc.Shop != BuildingKind.Temple;
        int cheapest = stock.Count > 0 ? stock.Min(s => PriceFor(s, npc)) : 0;
        if (shop && hp < maxHp * 0.35f)
            say.Add(Pick("You're bleeding on my floor! The temple will patch you up.", "You look half dead, friend. See the priest before you go anywhere."));
        else if (gold < cheapest)
            say.Add(Pick("Your purse looks a little light. Sell me something, perhaps?", "Just looking? Come back when you've found some gold."));

        // Advice: the thing in this shop that would help you most.
        if (AdviceFor(npc, stock) is { } tip) say.Add(tip);

        // Now and then, a word about the road ahead.
        if (say.Count < 4 && rng.NextDouble() < 0.4)
        {
            var town = npc.Town!;
            say.Add(town.Continent == 2
                ? Pick("Ice on Rimeholm, fire on Cinderreach, and the Witch's mountain in the middle. Strange islands, ours.",
                       "The Witch's raiders come ashore at night. If you see torches on the beach, run.",
                       "A Frost Scroll will hold a pack of wolves still long enough to run. Or to stab them, your choice.")
                : flags.Contains("slain:ogreking")
                ? $"A sea chart, you say? Captain Brannoc at {EastPort.Name} is the only one mad enough to sail it."
                : !flags.Contains("seal")
                ? "Word is the Bandit Lord holds the Old Keep, and the Captain's Seal with him."
                : town.Continent == 0
                    ? "With that seal, the ferry will take you east. Mind the ogres over there."
                    : "The Ogre King sits beneath the falls. Few who go in come back out.");
        }
        return say;
    }

    string Pick(params string[] lines) => lines[rng.Next(lines.Length)];

    /// <summary>The keeper's suggestion: an upgrade from this shop, or the supply you're short of.</summary>
    string? AdviceFor(Npc npc, IReadOnlyList<ShopItem> stock)
    {
        switch (npc.Shop)
        {
            case BuildingKind.Weapons or BuildingKind.Armor or BuildingKind.Magic:
            {
                // You first, then each companion: the strongest upgrade you can afford, or else the next one to save for.
                var people = new List<(string Who, PartyClass Class, Gear Kit)> { ("you", playerClass, myGear) };
                people.AddRange(party.Where(c => !c.Remote).Select(c => (c.Name, c.Class, c.Kit)));
                foreach (var (who, cls, kit) in people)
                {
                    // Something better is already in the bag: no need to buy anything.
                    var spare = bag.Where(g => g.UsableBy(cls) && g.Power > (kit.Get(g.Slot)?.Power ?? 0)).OrderByDescending(g => g.Power).FirstOrDefault();
                    if (spare != null)
                        return who == "you"
                            ? $"Why carry that {spare.Name} in your bag? Put it on! (B, then pick it.)"
                            : $"That {spare.Name} in your bag would do {who} more good than sitting there. (B to equip.)";
                    var better = stock.Where(s => s.Ware is Ware.Weapon or Ware.Armor or Ware.Shield && s.UsableBy(cls)
                                                  && s.Power > (kit.Get(s.Ware)?.Power ?? 0)).ToList();
                    if (better.Count == 0) continue;
                    var buy = better.Where(s => PriceFor(s, npc) <= gold).OrderByDescending(s => s.Power).FirstOrDefault();
                    string cl = cls.ToString().ToLower();
                    if (buy != null)
                        return who == "you"
                            ? $"The {buy.Name} would suit a {cl} like you: {buy.Desc}, {PriceFor(buy, npc)} gold."
                            : $"Your {cl}, {who}, could use the {buy.Name} ({buy.Desc}, {PriceFor(buy, npc)} gold).";
                    var save = better.OrderBy(s => s.Price).First();
                    string now = kit.Get(save.Ware)?.Name is { } old ? $"that {old}" : "what you've got";
                    if (who == "you") return $"Save up for the {save.Name} ({PriceFor(save, npc)} gold). It's a real step up from {now}.";
                }
                if (npc.Shop == BuildingKind.Magic && !flags.Contains("vigor") && stock.Any(s => s.Ware == Ware.VigorRing))
                    return $"Your gear's in good shape. A Ring of Vigor would keep you on your feet longer, though.";
                return npc.Shop == BuildingKind.Magic ? null : "Your gear's as good as anything I've got. Take care of it.";
            }
            case BuildingKind.General:
                if (potions < 2) return "Low on potions? I wouldn't set foot in a cave without a few.";
                if (hasBow && arrows < 10) return "Your quiver's nearly empty. Arrows are cheap; dying isn't.";
                if (!hasLantern) return "Heading underground? A lantern lets you see what's coming.";
                if (!hasBow) return "A hunting bow lets you hit things before they reach you.";
                return null;
            case BuildingKind.Temple:
                bool friendsHurt = party.Any(c => c.Hp < c.MaxHp * 0.7f);
                if (hp < maxHp * 0.7f) return "You're wounded, child. A healing prayer will mend you and all your companions.";
                if (friendsHurt) return "Your companions carry wounds. Let the temple mend them.";
                return blessTurns > 0 ? null : "A blessing of valor before a hard fight has saved many a life.";
        }
        return null;
    }

    // ------------------------------------------------------------------ haggling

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
        Sfx.Play(won ? Snd.Coin : Snd.Bump, 0.7f);
        Log(won ? $"{npc.Name} agrees to 8% off this visit." : $"{npc.Name} won't budge on price.", won ? GoldC : Gray);
        ShopDialog(npc);
    }
}
