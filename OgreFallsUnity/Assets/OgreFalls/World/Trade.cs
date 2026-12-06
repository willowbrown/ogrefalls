using System;
using System.Collections.Generic;
using System.Linq;

namespace OgreFalls.World
{
    /// <summary>
    /// The inn, the shops and the bag, ported from GamePlay.cs (InnDialog, Rest, ShopDialog, BuyGear, EquipMenu,
    /// SellMenu, Buy) and GameBag.cs (InventoryMenu, as a list rather than a grid of icons). Prices are the shops'
    /// list prices: haggling, loyal-customer discounts and the keepers' chatter (ShopTalk.cs) aren't ported yet.
    /// </summary>
    sealed class Trade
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
                Options = { ($"Rest the night ({price} gold)", () => Rest(price)), ("Leave", null) },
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

        /// <summary>What a shop sells here. The Blessing of Valor isn't offered: blessings aren't ported yet.</summary>
        public static List<ShopItem> Stock(Npc npc) => Shops.Stock(npc.Shop, npc.Town).Where(s => s.Ware != Ware.Blessing).ToList();

        public void Shop(Npc npc)
        {
            var d = new Dialog { Title = $"{map().Name}  -  {Shops.Title(npc.Shop)}" };
            d.Lines.Add($"{npc.Name}: \"{Greeting(npc.Shop)}\"");
            d.Lines.Add($"You have {me.Gold} gold.   Bag: {me.BagUsed}/{me.BagSize}");
            foreach (var item in Stock(npc))
            {
                var it = item;
                d.Options.Add(($"{it.Name}  -  {it.Price}g   {it.Desc}{it.ForWhom}", () =>
                {
                    if (it.Ware is Ware.Weapon or Ware.Armor or Ware.Shield) BuyGear(it, npc);
                    else { Buy(it); Shop(npc); }
                }));
            }
            if (npc.Shop != BuildingKind.Temple) d.Options.Add(("Sell to the merchant", () => SellMenu(npc, 0)));
            d.Options.Add(("Leave", null));
            show(d);
        }

        /// <summary>Bought gear goes into the bag; then you may put it on straight away.</summary>
        public void BuyGear(ShopItem s, Npc shop)
        {
            if (me.Gold < s.Price) { say($"You can't afford the {s.Name}."); Shop(shop); return; }
            if (me.BagFree <= 0) { say($"Your bag is full ({me.BagSize} slots). Sell or drop something, or buy a bigger bag at a general store."); Shop(shop); return; }
            me.Gold -= s.Price;
            Sounds.Play(Snd.Coin);
            var item = GearItem.From(s);
            me.Bag.Add(item);
            say($"You buy the {item.Name}. It's in your bag.");
            EquipMenu(item, () => Shop(shop), "Keep it in the bag");
        }

        void EquipMenu(GearItem item, Action back, string backLabel = "Back", Action drop = null)
        {
            var d = new Dialog { Title = item.Name, Lines = { $"{item.Label}.   A merchant would pay {item.SellPrice} gold for it." } };
            if (item.UsableBy(me.Class))
                d.Options.Add(($"Equip it (now: {me.MyGear.Get(item.Slot)?.Short ?? "nothing"})", () => { Equip(item); back(); }));
            else d.Lines.Add($"A {me.Class.ToString().ToLowerInvariant()} can't use this. You could sell it to a merchant.");
            if (drop != null) d.Options.Add(("Drop it", drop));
            d.Options.Add((backLabel, back));
            show(d);
        }

        /// <summary>Moves gear from the bag to your slot; what you wore before goes into the bag.</summary>
        public void Equip(GearItem item)
        {
            if (!item.UsableBy(me.Class)) return;
            me.Bag.Remove(item);
            var old = me.MyGear.Set(item.Slot, item);
            if (old != null) me.Bag.Add(old);
            string stat = item.Slot == Ware.Weapon ? $"attack {me.Attack}" : $"defense {me.Defense}";
            say($"You equip the {item.Name} ({stat}).{(old != null ? $" The {old.Name} goes in the bag." : "")}");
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
                default: refuse = "That isn't for sale in the Unity version yet."; break;
            }
            if (refuse != null) { say(refuse); return false; }
            me.Gold -= item.Price;
            Sounds.Play(Snd.Coin);
            say(item.Ware switch
            {
                Ware.Healing => "The priest's prayer washes over your party. You are fully healed.",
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
                Lines = { $"{npc.Name}: \"I'll take anything off your hands, for half what it's worth.\"", $"You have {me.Gold} gold." },
            };
            if (goods.Count == 0) d.Lines.Add("You have nothing to sell. Gear you wear must be taken off first (B, then Take off gear).");
            foreach (var (label, price, take) in goods.Skip(page * per).Take(per))
                d.Options.Add(($"{label}  -  {price}g", () =>
                {
                    take();
                    me.Gold += price;
                    Sounds.Play(Snd.Coin);
                    say($"Sold for {price} gold.");
                    SellMenu(npc, page);
                }));
            if (page + 1 < pages) d.Options.Add(("Next page", () => SellMenu(npc, page + 1)));
            if (page > 0) d.Options.Add(("Previous page", () => SellMenu(npc, page - 1)));
            d.Options.Add(("Back to buying", () => Shop(npc)));
            show(d);
        }

        // ------------------------------------------------------------------ the bag (B)

        static string BagName(int slots) => slots switch { >= 32 => "Merchant's Trunk", >= 16 => "Bottomless Sack", >= 12 => "Large Satchel", _ => "Traveler's Pack" };

        public void Bag(int page = 0)
        {
            const int per = 6;
            int pages = Math.Max(1, (me.Bag.Count + per - 1) / per);
            page = Math.Max(0, Math.Min(page, pages - 1));
            var d = new Dialog { Title = $"Bag  ({me.BagUsed}/{me.BagSize} slots)" };
            d.Lines.Add($"You wear: {me.MyGear.Describe()}.   Attack {me.Attack}, defense {me.Defense}.");
            var supplies = new List<string>();
            if (me.Potions > 0) supplies.Add($"{me.Potions} healing potion{(me.Potions == 1 ? "" : "s")} (F)");
            if (me.Elixirs > 0) supplies.Add($"{me.Elixirs} elixir{(me.Elixirs == 1 ? "" : "s")}");
            if (me.FireScrolls > 0) supplies.Add($"{me.FireScrolls} fire scroll{(me.FireScrolls == 1 ? "" : "s")}");
            if (me.ThunderScrolls > 0) supplies.Add($"{me.ThunderScrolls} thunder scroll{(me.ThunderScrolls == 1 ? "" : "s")}");
            if (me.FrostScrolls > 0) supplies.Add($"{me.FrostScrolls} frost scroll{(me.FrostScrolls == 1 ? "" : "s")}");
            if (me.HasRecall) supplies.Add("the Scroll of Return");
            if (me.Data.Goods != null) foreach (var (name, n) in me.Data.Goods) if (n > 0) supplies.Add($"{n} {System.Text.RegularExpressions.Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ").ToLowerInvariant()}");
            d.Lines.Add(supplies.Count > 0 ? "Supplies: " + string.Join(", ", supplies) + "." : "No supplies.");
            d.Lines.Add($"Gold {me.Gold}.   Quiver: {me.Arrows} arrows{(me.HasBow ? ", and a bow" : "")}.   Bags: backpack ({Fighter.BaseBagSlots})"
                        + string.Concat(me.ExtraBags.Select(b => $" + {BagName(b)} ({b})")) + ".");
            if (me.Bag.Count == 0) d.Lines.Add("No spare gear in the bag.");
            foreach (var item in me.Bag.Skip(page * per).Take(per))
            {
                var it = item;
                var now = me.MyGear.Get(it.Slot);
                bool better = it.UsableBy(me.Class) && it.Power > (now?.Power ?? 0);
                d.Options.Add(($"{it.Label}{(better ? "   - better than yours!" : "")}", () =>
                    EquipMenu(it, () => Bag(page), "Back", () => { me.Bag.Remove(it); say($"You leave the {it.Name} behind."); Bag(page); })));
            }
            if (page + 1 < pages) d.Options.Add(("Next page", () => Bag(page + 1)));
            if (page > 0) d.Options.Add(("Previous page", () => Bag(page - 1)));
            if (me.Elixirs > 0 && me.Hp < me.MaxHp) d.Options.Add(("Drink an elixir", () => { say(me.DrinkElixir()); Bag(page); }));
            d.Options.Add(("Take off gear", TakeOff));
            d.Options.Add(("Close", null));
            show(d);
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
