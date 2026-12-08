using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Color32 = UnityEngine.Color32;

namespace OgreFalls.World
{
    /// <summary>
    /// The inn, the shops and the bag, ported from GamePlay.cs (InnDialog, Rest, ShopDialog, BuyGear, EquipMenu,
    /// SellMenu, Buy) and GameBag.cs (InventoryMenu). The keepers' memory, chatter and haggling are in TradeTalk.cs.
    /// </summary>
    sealed partial class Trade
    {
        readonly Fighter me;
        readonly Func<GameMap> map;
        readonly Action<string> say;
        readonly Action<Dialog> show;
        readonly Func<bool> save;
        /// <summary>Set by the player: innkeepers at ports take the letters you carry.</summary>
        public Questbook Quests;

        /// <param name="save">Writes your save where you stand; false if the file couldn't be written.</param>
        public Trade(Fighter me, Func<GameMap> map, Action<string> say, Action<Dialog> show, Func<bool> save)
        {
            this.me = me; this.map = map; this.say = say; this.show = show; this.save = save;
        }

        /// <summary>Talking to someone: innkeepers and shopkeepers do business, everyone else just talks. True if handled.</summary>
        public bool Talk(Npc npc)
        {
            switch (npc.Role)
            {
                case NpcRole.Innkeeper: Inn(npc); return true;
                case NpcRole.Recruit when npc.Hire != null: Recruit(npc); return true;
                case NpcRole.Shopkeeper or NpcRole.Priest when npc.Town != null: Shop(npc); return true;
                default: return false;
            }
        }

        // ------------------------------------------------------------------ hiring and your party (GamePlay.RecruitDialog, Hire, PartyMenu)

        /// <summary>Set by the player: a hired recruit leaves the street.</summary>
        public Action<Npc> Hired;

        List<Companion> Party => me.Data.Party ??= new List<Companion>();

        static string Pitch(PartyClass c) => c switch
        {
            PartyClass.Warrior => "Need a shield wall? I'll stand between you and whatever comes.",
            PartyClass.Archer => "I can put an arrow in a goblin's eye at forty paces.",
            PartyClass.Cleric => "The gods mend what monsters break. Take me with you.",
            _ => "Fire answers when I call. For the right price, it answers for you.",
        };

        void Recruit(Npc npc)
        {
            var c = npc.Hire;
            show(new Dialog
            {
                Title = npc.Name,
                Lines =
                {
                    $"\"{Pitch(c.Class)}\"",
                    $"{c.Role}  Health {c.MaxHp}, attack {c.Atk}, defense {c.Def}. Grows with you.",
                    $"Your party: {Party.Count}/{OgreFalls.Party.MaxSize}.   You have {me.Gold} gold.",
                },
                Options = { ($"Hire {c.Name} ({npc.HirePrice} gold)", () => Hire(npc)), ("Not now", null) },
            });
        }

        public void Hire(Npc npc)
        {
            if (Party.Count >= OgreFalls.Party.MaxSize) { say("Your party is full. Press P to manage it."); return; }
            if (me.Gold < npc.HirePrice) { say($"You can't afford to hire {npc.Hire.Name}."); return; }
            me.Gold -= npc.HirePrice;
            Sounds.Play(Snd.Coin);
            var c = npc.Hire;
            for (int i = 1; i < me.Level; i++) OgreFalls.Party.LevelUp(c);
            c.Hp = c.MaxHp;
            c.X = npc.X; c.Z = npc.Z;
            c.From = c.To = new System.Numerics.Vector2(c.X, c.Z);
            Party.Add(c);
            me.Flags.Add("hired:" + npc.Name);
            map().Npcs.Remove(npc);
            Hired?.Invoke(npc);
            say($"{c.Title} joins your party!");
        }

        /// <summary>P: who travels with you, and sending them away.</summary>
        public void PartyMenu()
        {
            var d = new Dialog { Title = $"Your party ({Party.Count}/{OgreFalls.Party.MaxSize})" };
            if (Party.Count == 0) d.Lines.Add("You travel alone. Adventurers wait for hire in the inns.");
            foreach (var c in Party)
            {
                d.Lines.Add($"{c.Title}:  health {c.Hp}/{c.MaxHp}   attack {c.Attack}   defense {c.Defense}");
                d.Lines.Add($"      {c.Kit.Describe()}");
            }
            foreach (var c in Party.Where(c => !c.Remote).ToList()) { var who = c; d.Options.Add(($"Dismiss {who.Name}", () => Dismiss(who))); }
            d.Options.Add(("Close", null));
            show(d);
        }

        void Dismiss(Companion c)
        {
            show(new Dialog
            {
                Title = "Dismiss",
                Lines = { $"Send {c.Title} away? They will not return." },
                Options =
                {
                    ($"Yes, farewell {c.Name}", () =>
                    {
                        Party.Remove(c);
                        int returned = 0;
                        foreach (var slot in new[] { Ware.Weapon, Ware.Armor, Ware.Shield })
                        {
                            var it = c.Kit.Get(slot);
                            if (it == null || me.BagFree <= 0) continue;
                            c.Kit.Set(slot, null);
                            me.Bag.Add(it);
                            returned++;
                        }
                        say($"{c.Title} leaves your party{(returned > 0 ? " and hands back their gear" : "")}.");
                    }),
                    ("No, keep them", PartyMenu),
                },
            });
        }

        // ------------------------------------------------------------------ the inn

        Place Town(Npc npc) => npc.Town ?? map().Place;

        public int RoomPrice(Npc npc)
        {
            var town = Town(npc);
            int continent = town?.Continent ?? 0, party = me.Data.Party?.Count ?? 0;
            return (continent == 0 ? 10 : 30) + party * (continent == 0 ? 5 : 12);
        }

        void Inn(Npc npc)
        {
            if (Quests != null && Quests.DeliverLetter(() => Inn(npc))) return;
            int price = RoomPrice(npc);
            show(new Dialog
            {
                Title = map().Name,
                Lines =
                {
                    $"{npc.Name}: \"A warm bed and a hot meal, friend. Rest here and your deeds will be remembered.\"",
                    "Resting restores you and your companions and saves your progress.",
                    me.HasRecall ? "Your Scroll of Return will bring you back here." : "The innkeeper will also hand you a Scroll of Return, bound to this inn.",
                    $"You have {me.Gold} gold.",
                },
                Options = { ($"Rest the night ({price} gold)", () => Rest(price)), ("Buy food for the road", () => Provisions(npc)), ("Leave", null) },
            });
        }

        /// <summary>A night at the inn: full health, the Scroll of Return bound here, and the game saved.</summary>
        public void Rest(int price)
        {
            if (me.Gold < price) { say("You can't afford a room."); return; }
            me.Gold -= price;
            Sounds.Play(Snd.LevelUp, 0.8f, 0f);
            me.Hp = me.MaxHp;
            foreach (var c in me.Data.Party ?? new List<Companion>()) c.Hp = c.MaxHp;
            var m = map();
            me.Data.RecallKey = m.Key; me.Data.RecallX = m.StartX; me.Data.RecallZ = m.StartZ;
            string note = "";
            if (!me.HasRecall)
            {
                if (me.BagFree > 0) { me.HasRecall = true; note = " The innkeeper hands you a Scroll of Return."; }
                else note = " The innkeeper has a Scroll of Return for you, but your bag is full.";
            }
            say(save() ? "You sleep soundly and wake refreshed. Progress saved." + note : "You sleep soundly, but the save file could not be written!");
        }

        // ------------------------------------------------------------------ shops

        static string Greeting(BuildingKind k) => k switch
        {
            BuildingKind.Weapons => "Steel for every hand. Have a look.",
            BuildingKind.Armor => "Nothing stops a claw like good plate.",
            BuildingKind.Magic => "Scrolls, trinkets and wonders. Mind the bookshelves.",
            BuildingKind.General => "Potions, arrows, supplies. Everything a traveller needs.",
            BuildingKind.Temple => "Peace be with you, traveller. How may the temple help?",
            _ => "Welcome.",
        };

        /// <summary>What a shop sells here.</summary>
        public static List<ShopItem> Stock(Npc npc) => Shops.Stock(npc.Shop, npc.Town).ToList();

        public void Shop(Npc npc)
        {
            var stock = Stock(npc);
            if (shopTalkFor != ShopKey(npc))
            {
                shopTalkFor = ShopKey(npc);
                var said = ShopChatter(npc, stock);
                shopTalk = new List<string> { $"{npc.Name}: \"{said[0]}\"" };
                shopTalk.AddRange(said.Skip(1).Select(l => $"\"{l}\""));
            }
            var d = new Dialog { Title = $"{map().Name}  -  {Shops.Title(npc.Shop)}" };
            d.Lines.AddRange(shopTalk.Skip(Math.Max(0, shopTalk.Count - 5)));
            int off = DiscountPct(npc);
            string money = $"You have {me.Gold} gold.   Bag: {me.BagUsed}/{me.BagSize}";
            if (off > 0) money += $"   Your price: {off}% off";
            d.Lines.Add(money);
            foreach (var item in stock)
            {
                var it = item;
                int price = PriceFor(it, npc);
                d.Options.Add(($"{it.Name}  -  {price}g   {it.Desc}{it.ForWhom}", () =>
                {
                    if (it.Ware is Ware.Weapon or Ware.Armor or Ware.Shield) BuyGear(it, npc, price);
                    else { if (Buy(it with { Price = price })) NoteSpent(npc, price); Shop(npc); }
                }));
            }
            if (npc.Shop != BuildingKind.Temple && !haggled.ContainsKey(ShopKey(npc))) d.Options.Add(("Haggle for a better price", () => Haggle(npc)));
            if (npc.Shop != BuildingKind.Temple) d.Options.Add(("Sell to the merchant", () => SellMenu(npc, 0)));
            if (d.Options.Count < 10) d.Options.Add(("Leave", null));   // ten fit; Esc always closes
            show(d);
        }

        /// <summary>Bought gear goes into the bag; then you may put it on straight away.</summary>
        public void BuyGear(ShopItem s, Npc shop, int price)
        {
            if (me.Gold < price) { say($"You can't afford the {s.Name}."); Shop(shop); return; }
            if (me.BagFree <= 0) { say($"Your bag is full ({me.BagSize} slots). Sell or drop something, or buy a bigger bag at a general store."); Shop(shop); return; }
            me.Gold -= price;
            NoteSpent(shop, price);
            Sounds.Play(Snd.Coin);
            var item = GearItem.From(s);
            me.Bag.Add(item);
            say($"You buy the {item.Name}. It's in your bag.");
            EquipMenu(item, () => Shop(shop), "Keep it in the bag");
        }

        void EquipMenu(GearItem item, Action back, string backLabel = "Back", Action drop = null)
        {
            var d = new Dialog { Title = item.Name, Lines = { $"{item.Label}.   A merchant would pay {item.SellPrice} gold for it." } };
            // Everyone in your party whose class can use it, you first, with what they wear now (a friend in co-op keeps their own gear).
            bool any = false;
            if (item.UsableBy(me.Class))
            {
                any = true;
                d.Options.Add(($"Equip on you (now: {me.MyGear.Get(item.Slot)?.Short ?? "nothing"})", () => { Equip(item); back(); }));
            }
            foreach (var c in Mates.Where(c => !c.Remote && item.UsableBy(c.Class)))
            {
                any = true;
                var who = c;
                d.Options.Add(($"Equip on {who.Name} the {who.Class} (now: {who.Kit.Get(item.Slot)?.Short ?? "nothing"})", () => { Equip(item, who); back(); }));
            }
            if (!any) d.Lines.Add("No one in your party can use this. You could sell it to a merchant.");
            if (drop != null) d.Options.Add(("Drop it", drop));
            d.Options.Add((backLabel, back));
            show(d);
        }

        /// <summary>Moves gear from the bag to your slot; what you wore before goes into the bag.</summary>
        public void Equip(GearItem item, Companion who = null)
        {
            if (!item.UsableBy(who?.Class ?? me.Class)) return;
            me.Bag.Remove(item);
            var old = (who?.Kit ?? me.MyGear).Set(item.Slot, item);
            if (old != null) me.Bag.Add(old);
            string stat = item.Slot == Ware.Weapon ? $"attack {(who?.Attack ?? me.Attack)}" : $"defense {(who?.Defense ?? me.Defense)}";
            say($"{(who == null ? "You equip" : $"{who.Name} equips")} the {item.Name} ({stat}).{(old != null ? $" The {old.Name} goes in the bag." : "")}");
        }

        /// <summary>True if it was bought (the money changed hands).</summary>
        public bool Buy(ShopItem item)
        {
            if (me.Gold < item.Price) { say($"You can't afford the {item.Name}."); return false; }
            const string full = "Your bag is full and that stack can't grow (20 per slot). Sell or drop something, or buy a bigger bag.";
            string refuse = null;
            var flags = me.Flags;
            switch (item.Ware)
            {
                case Ware.Potion: if (!me.Fits(me.Potions, item.Power)) refuse = full; else me.Potions += item.Power; break;
                case Ware.Arrows:
                    if (me.Arrows + item.Power > Fighter.QuiverSize) refuse = $"Your quiver can't take {item.Power} more.";
                    else me.Arrows += item.Power;
                    break;
                case Ware.Bow: if (me.HasBow) refuse = "You already have a bow."; else { me.HasBow = true; me.Arrows += 5; } break;
                case Ware.Lantern: if (me.HasLantern) refuse = "You already have a lantern."; else me.HasLantern = true; break;
                case Ware.FireScroll: if (!me.Fits(me.FireScrolls)) refuse = full; else me.FireScrolls++; break;
                case Ware.ThunderScroll: if (!me.Fits(me.ThunderScrolls)) refuse = full; else me.ThunderScrolls++; break;
                case Ware.FrostScroll: if (!me.Fits(me.FrostScrolls)) refuse = full; else me.FrostScrolls++; break;
                case Ware.Elixir: if (!me.Fits(me.Elixirs)) refuse = full; else me.Elixirs++; break;
                case Ware.Bag:
                    if (me.ExtraBags.Count < Fighter.MaxExtraBags) me.ExtraBags.Add(item.Power);
                    else if (me.ExtraBags.Min() < item.Power)
                    {
                        int small = me.ExtraBags.Min();
                        if (me.BagFree + item.Power - small < 0) { refuse = "Your gear wouldn't fit. Make room first."; break; }
                        me.ExtraBags.Remove(small);
                        me.ExtraBags.Add(item.Power);
                    }
                    else refuse = $"Your pack already carries {Fighter.MaxExtraBags} bags, none smaller than this one.";
                    break;
                case Ware.VigorRing: if (!flags.Add("vigor")) refuse = "You already wear a Ring of Vigor."; else { me.MaxHp += item.Power; me.Hp += item.Power; } break;
                case Ware.WardAmulet: if (!flags.Add("ward")) refuse = "You already wear an Amulet of Warding."; else me.WardBonus += item.Power; break;
                case Ware.FireCloak: if (!flags.Add("cloak")) refuse = "You already wear a Fireproof Cloak."; break;
                case Ware.IslesRing: if (!flags.Add("islesring")) refuse = "You already wear a Ring of the Isles."; else { me.MaxHp += item.Power; me.Hp += item.Power; } break;
                case Ware.Healing:
                    if (me.Hp == me.MaxHp && (me.Data.Party ?? new List<Companion>()).All(c => c.Hp == c.MaxHp)) refuse = "You and your companions are already in good health.";
                    else { me.Hp = me.MaxHp; foreach (var c in me.Data.Party ?? new List<Companion>()) c.Hp = c.MaxHp; }
                    break;
                case Ware.Blessing: me.BlessTurns = 150; me.BlessBonus = item.Power; break;
                default: refuse = "That isn't for sale in the Unity version yet."; break;
            }
            if (refuse != null) { say(refuse); return false; }
            me.Gold -= item.Price;
            Sounds.Play(item.Ware is Ware.Healing or Ware.Blessing ? Snd.Secret : Snd.Coin);
            say(item.Ware switch
            {
                Ware.Healing => "The priest's prayer washes over your party. You are fully healed.",
                Ware.Blessing => $"You feel the blessing of valor. (+{item.Power} attack for 150 seconds)",
                Ware.Bag => $"You buy the {item.Name} and strap it to your pack. Your bag now holds {me.BagSize}.",
                _ => $"You buy the {item.Name}.",
            });
            return true;
        }

        /// <summary>Every merchant buys anything you carry, for half its value (GamePlay.Sellables; food and gems aren't ported yet).</summary>
        List<(string Label, int Price, Action Take)> Sellables()
        {
            var list = new List<(string, int, Action)>();
            foreach (var g in me.Bag.ToList()) list.Add((g.Label, g.SellPrice, () => me.Bag.Remove(g)));
            if (me.Potions > 0) list.Add(($"Healing potion  (you have {me.Potions})", 10, () => me.Potions--));
            if (me.Arrows >= 10) list.Add(($"10 arrows  (you have {me.Arrows})", 12, () => me.Arrows -= 10));
            if (me.FireScrolls > 0) list.Add(($"Fire scroll  (you have {me.FireScrolls})", 35, () => me.FireScrolls--));
            if (me.ThunderScrolls > 0) list.Add(($"Thunder scroll  (you have {me.ThunderScrolls})", 60, () => me.ThunderScrolls--));
            if (me.FrostScrolls > 0) list.Add(($"Frost scroll  (you have {me.FrostScrolls})", 75, () => me.FrostScrolls--));
            if (me.Elixirs > 0) list.Add(($"Elixir  (you have {me.Elixirs})", 55, () => me.Elixirs--));
            // Gems fetch their full worth; food half what the inn charges.
            foreach (var g in Fighter.Gems.Concat(Fighter.Foods).Where(g => me.Count(g) > 0).ToList())
                list.Add(($"{Fighter.GoodName(g)}  (you have {me.Count(g)})", Fighter.IsFood(g) ? Math.Max(1, Fighter.GoodValue(g) / 2) : Fighter.GoodValue(g), () => me.LoseGood(g, 1)));
            return list;
        }

        public void SellMenu(Npc npc, int page)
        {
            const int per = 7;
            var goods = Sellables();
            int pages = Math.Max(1, (goods.Count + per - 1) / per);
            page = Math.Max(0, Math.Min(page, pages - 1));
            var d = new Dialog
            {
                Title = $"Sell to the {Shops.Title(npc.Shop)}",
                Lines =
                {
                    Loyalty(npc) > 0
                        ? $"{npc.Name}: \"For a good customer like you, I'll pay a little over the usual.\""
                        : $"{npc.Name}: \"I'll take anything off your hands, for half what it's worth.\"",
                    $"You have {me.Gold} gold.",
                },
            };
            if (goods.Count == 0) d.Lines.Add("You have nothing to sell. Gear you wear must be taken off first (B, then Take off gear).");
            foreach (var (label, basePrice, take) in goods.Skip(page * per).Take(per))
            {
                int price = SellPriceAt(basePrice, npc);
                d.Options.Add(($"{label}  -  {price}g", () =>
                {
                    take();
                    me.Gold += price;
                    Sounds.Play(Snd.Coin);
                    say($"Sold for {price} gold.");
                    SellMenu(npc, page);
                }));
            }
            if (page + 1 < pages) d.Options.Add(("Next page", () => SellMenu(npc, page + 1)));
            if (page > 0) d.Options.Add(("Previous page", () => SellMenu(npc, page - 1)));
            d.Options.Add(("Back to buying", () => Shop(npc)));
            show(d);
        }

        // ------------------------------------------------------------------ the bag (B)

        static string BagName(int slots) => slots switch { >= 32 => "Merchant's Trunk", >= 16 => "Bottomless Sack", >= 12 => "Large Satchel", _ => "Traveler's Pack" };

        /// <summary>Set by the player: drink, read or eat something from the bag ("potion", "elixir", "fire",
        /// "thunder", "frost", "recall").</summary>
        public Action<string> Use;

        public const int RecallCooldownSecs = 10 * 60;
        string RecallWait => $"{me.Data.RecallCooldown / 60}:{me.Data.RecallCooldown % 60:00}";

        static readonly Color32 HealRed = BagIcons.C(220, 30, 50), ElixirGold = BagIcons.C(250, 190, 40), FireOrange = BagIcons.C(250, 110, 20),
            ThunderBlue = BagIcons.C(80, 160, 255), FrostBlue = BagIcons.C(170, 225, 255), ReturnPurple = BagIcons.C(170, 90, 255);

        static (string Name, string Info, UnityEngine.Texture2D Icon, string Use, string Key) SupplyLook(string s) => s switch
        {
            "potion" => ("Healing potion", "Restores some health. (F)", BagIcons.PotionIcon(HealRed), "Drink one", "potion"),
            "elixir" => ("Elixir", "Restores all health. (G)", BagIcons.PotionIcon(ElixirGold), "Drink one", "elixir"),
            "fire" => ("Fire scroll", "A fireball where you aim. (X)", BagIcons.ScrollIcon(FireOrange), "Read one", "fire"),
            "frost" => ("Frost scroll", "Freezes every foe in sight for a few seconds. (Q)", BagIcons.ScrollIcon(FrostBlue), "Read one", "frost"),
            _ => ("Thunder scroll", "Lightning strikes every foe in sight. (C)", BagIcons.ScrollIcon(ThunderBlue), "Read one", "thunder"),
        };

        int Have(string s) => s switch { "potion" => me.Potions, "elixir" => me.Elixirs, "fire" => me.FireScrolls, "frost" => me.FrostScrolls, _ => me.ThunderScrolls };

        void Lose(string s, int n)
        {
            switch (s)
            {
                case "potion": me.Potions = Math.Max(0, me.Potions - n); break;
                case "elixir": me.Elixirs = Math.Max(0, me.Elixirs - n); break;
                case "fire": me.FireScrolls = Math.Max(0, me.FireScrolls - n); break;
                case "frost": me.FrostScrolls = Math.Max(0, me.FrostScrolls - n); break;
                default: me.ThunderScrolls = Math.Max(0, me.ThunderScrolls - n); break;
            }
        }

        static UnityEngine.Texture2D GoodIcon(string g) => g switch
        {
            "Apple" => BagIcons.AppleIcon(), "Bread" => BagIcons.BreadIcon(), "RoastMeat" => BagIcons.MeatIcon(),
            _ => BagIcons.GemIcon(GemColour(g)),
        };

        static Color32 GemColour(string g) => g switch
        {
            "Amethyst" => BagIcons.C(170, 90, 230), "Ruby" => BagIcons.C(225, 30, 55), "Sapphire" => BagIcons.C(40, 90, 235),
            "Emerald" => BagIcons.C(30, 190, 90), _ => BagIcons.C(215, 240, 255),
        };

        string GoodInfo(string g) => Fighter.IsFood(g)
            ? $"Eat it (H) to heal you and your companions {me.MealHeal(g)} over {Fighter.MealSecs} seconds."
            : $"A merchant will pay up to {Fighter.GoodValue(g)} gold for it.";

        /// <summary>The bag (B, GameBag.InventoryMenu): every slot as a grid, empty ones too. Click a slot to use it.</summary>
        public void Bag(int page = 0)
        {
            var d = new Dialog { Title = $"Bag  ({me.BagUsed}/{me.BagSize} slots)", GridCols = me.BagSize > 96 ? 24 : 16 };
            d.Lines.Add($"You: {me.MyGear.Describe()}.   Attack {me.Attack}{(me.BlessTurns > 0 ? $" (blessed, {me.BlessTurns} s)" : "")}, defense {me.Defense}.");
            foreach (var c in Mates) d.Lines.Add($"{c.Name}: {c.Kit.Describe()}");
            d.Lines.Add($"Gold {me.Gold}.   Quiver: {me.Arrows} arrows{(me.HasBow ? ", and a bow" : "")}.   Bags: backpack ({Fighter.BaseBagSlots})"
                        + string.Concat(me.ExtraBags.Select(b => $" + {BagName(b)} ({b})"))
                        + (me.ExtraBags.Count < Fighter.MaxExtraBags ? $".  Room for {Fighter.MaxExtraBags - me.ExtraBags.Count} more." : "."));
            if (me.HasRecall)
            {
                int cd = me.Data.RecallCooldown;
                d.Grid.Add(new GridCell("Scroll of Return", $"Back to your inn. {(cd > 0 ? $"Ready in {RecallWait}." : "Ready.")} (R)", BagIcons.ScrollIcon(ReturnPurple), 1,
                    RecallMenu, cd > 0 ? (UnityEngine.Color?)null : (Color)ReturnPurple, cd / (float)RecallCooldownSecs));
            }
            foreach (var s in new[] { "potion", "elixir", "fire", "thunder", "frost" })
            {
                var (name, info, icon, _, _) = SupplyLook(s);
                for (int left = Have(s); left > 0; left -= Fighter.StackSize)
                {
                    int n = Math.Min(Fighter.StackSize, left);
                    string key = s;
                    d.Grid.Add(new GridCell(name, info, icon, n, () => SupplyMenu(key, n)));
                }
            }
            foreach (var g in Fighter.Foods.Concat(Fighter.Gems))
                for (int left = me.Count(g); left > 0; left -= Fighter.StackSize)
                {
                    int n = Math.Min(Fighter.StackSize, left);
                    string key = g;
                    d.Grid.Add(new GridCell(Fighter.GoodName(g), GoodInfo(g), GoodIcon(g), n, () => GoodMenu(key, n)));
                }
            foreach (var item in me.Bag)
            {
                var it = item;
                var now = me.MyGear.Get(it.Slot);
                bool better = it.UsableBy(me.Class) && it.Power > (now?.Power ?? 0);
                d.Grid.Add(new GridCell(it.Name, $"+{it.Power} {it.Stat}{it.ForWhom}{(better ? "   Better than yours!" : "")}   Sells for {it.SellPrice}g.",
                    GearIcon(it), 1, () => EquipMenu(it, () => Bag(), "Back", () => { me.Bag.Remove(it); say($"You leave the {it.Name} behind."); Bag(); }),
                    better ? new Color(0.3f, 0.85f, 0.35f) : (Color?)null));
            }
            while (d.Grid.Count < me.BagSize) d.Grid.Add(new GridCell("Empty slot", "", null));
            d.Options.Add(("Take off gear", TakeOff));
            d.Options.Add(("Close", null));
            show(d);
        }

        void SupplyMenu(string s, int stack)
        {
            var (name, info, _, use, key) = SupplyLook(s);
            var d = new Dialog { Title = name, Lines = { info, $"You carry {Have(s)}, {Fighter.StackSize} to a bag slot." } };
            d.Options.Add((use, () => Use?.Invoke(key)));
            d.Options.Add(("Drop one", () => { Lose(s, 1); say($"You leave a {name.ToLowerInvariant()} behind."); Bag(); }));
            if (stack > 1) d.Options.Add(($"Drop this stack ({stack})", () => { Lose(s, stack); say($"You leave {stack} of them behind."); Bag(); }));
            d.Options.Add(("Back", () => Bag()));
            show(d);
        }

        void GoodMenu(string g, int stack)
        {
            var d = new Dialog { Title = Fighter.GoodName(g), Lines = { GoodInfo(g), $"You carry {me.Count(g)}, {Fighter.StackSize} to a bag slot." } };
            if (Fighter.IsFood(g)) d.Options.Add(("Eat one", () => say(me.Eat(g, me.Data.Party))));
            d.Options.Add(("Drop one", () => { me.LoseGood(g, 1); say($"You leave {Fighter.GoodPlural(g, 1)} behind."); Bag(); }));
            if (stack > 1) d.Options.Add(($"Drop this stack ({stack})", () => { me.LoseGood(g, stack); say($"You leave {Fighter.GoodPlural(g, stack)} behind."); Bag(); }));
            d.Options.Add(("Back", () => Bag()));
            show(d);
        }

        /// <summary>The Scroll of Return in the bag (GamePlay.RecallMenu).</summary>
        void RecallMenu()
        {
            int cd = me.Data.RecallCooldown;
            var d = new Dialog { Title = "Scroll of Return" };
            d.Lines.Add("Takes you and your party back to the inn where you last rested. (R)");
            d.Lines.Add(cd > 0 ? $"Its power returns in {RecallWait}." : "It is ready to read.");
            d.Lines.Add($"Once read, it needs {RecallCooldownSecs / 60} minutes to recover. It takes up one slot in your bag.");
            d.Lines.Add("If you drop it, any innkeeper will give you another when you rest.");
            if (cd == 0) d.Options.Add(("Read it", () => Use?.Invoke("recall")));
            d.Options.Add(("Drop it", () => { me.HasRecall = false; say("You leave the Scroll of Return behind."); Bag(); }));
            d.Options.Add(("Back", () => Bag()));
            show(d);
        }

        /// <summary>The picture for a piece of gear: its kind from its name, its colour from what it's made of (GameBag.GearIcon).</summary>
        static UnityEngine.Texture2D GearIcon(GearItem g)
        {
            string n = g.Name.ToLowerInvariant();
            bool Has(string s) => n.Contains(s);
            Color32 C(int r, int gr, int b) => BagIcons.C(r, gr, b);
            switch (g.Slot)
            {
                case Ware.Weapon:
                    if (Has("bow"))
                        return BagIcons.BowIcon(Has("storm") ? C(140, 180, 255) : Has("dragonbone") ? C(225, 215, 190) : Has("elven") ? C(150, 190, 100) : Has("long") ? C(150, 100, 50) : C(135, 90, 50));
                    if (Has("staff") || Has("stick"))
                        return BagIcons.StaffIcon(Has("emberheart") ? C(255, 140, 40) : Has("archmage") ? C(255, 90, 60) : Has("crystal") ? C(120, 220, 255) : Has("oak") ? C(110, 200, 90) : C(170, 140, 100));
                    if (Has("mace") || Has("hammer") || Has("cudgel") || Has("dawnbringer"))
                        return BagIcons.MaceIcon(Has("dawn") ? C(255, 235, 150) : Has("sun") ? C(250, 200, 70) : Has("holy") ? C(235, 235, 205) : Has("cudgel") ? C(140, 95, 55) : C(165, 165, 175));
                    if (Has("axe")) return BagIcons.AxeIcon(C(185, 185, 195));
                    return BagIcons.SwordIcon(Has("titanforged") ? C(255, 150, 70) : Has("ogrebane") ? C(150, 230, 140) : Has("knife") || Has("old") ? C(160, 160, 165) : C(205, 210, 222));
                case Ware.Armor:
                    if (Has("robe") || Has("tunic"))
                        return BagIcons.RobeIcon(Has("frostweave") ? C(170, 215, 250) : Has("silk") ? C(140, 190, 235) : Has("enchanted") ? C(150, 90, 210) : Has("archmage") ? C(55, 65, 170)
                            : Has("sturdy") ? C(150, 110, 70) : C(165, 150, 115));
                    return BagIcons.ArmorIcon(Has("dragonscale") ? C(170, 60, 45) : Has("wolfpelt") ? C(200, 200, 205) : Has("sunward") ? C(240, 210, 120) : Has("shadow") ? C(70, 65, 85) : Has("studded") ? C(120, 80, 45) : Has("leather") ? C(155, 105, 60)
                        : Has("chain") ? C(170, 175, 185) : Has("scale") ? C(110, 160, 145) : Has("plate") ? C(210, 215, 225)
                        : Has("hauberk") ? C(225, 210, 160) : C(160, 160, 165));
                default:
                    return BagIcons.ShieldIcon(Has("wood") ? C(150, 105, 60) : Has("tower") ? C(205, 210, 220) : C(160, 165, 175));
            }
        }

        void TakeOff()
        {
            var d = new Dialog { Title = "Take off gear", Lines = { "Gear you take off goes into your bag." } };
            foreach (var slot in new[] { Ware.Weapon, Ware.Armor, Ware.Shield })
            {
                var it = me.MyGear.Get(slot);
                if (it == null) continue;
                var s = slot;
                d.Options.Add(($"{it.Short} ({Gear.SlotName(s)})", () =>
                {
                    if (me.BagFree <= 0) { say("Your bag is full."); TakeOff(); return; }
                    me.MyGear.Set(s, null);
                    me.Bag.Add(it);
                    say($"The {it.Name} goes into your bag.");
                    TakeOff();
                }));
            }
            d.Options.Add(("Back", () => Bag()));
            show(d);
        }
    }
}
