using System.Numerics;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// Co-op: the guest talks to townsfolk and shops for themselves. The guest asks ("talk" to a person, "buy" one
/// of their wares); the host checks they're standing close enough and can afford it, spends the party's shared
/// gold, and puts gear straight onto the guest's character. Whatever they wore before goes into the party bag
/// (or is sold on the spot if the bag is full). The guest can buy gear for their own class, healing potions
/// for the party pack, and the temple's healing prayer.
/// </summary>
partial class Game
{
    // ================================================================== host side

    /// <summary>The person the guest means, if they really are standing next to them.</summary>
    Npc? GuestNpc(Companion g, int index, string name)
    {
        if (index < 0 || index >= map.Npcs.Count) return null;
        var n = map.Npcs[index];
        if (n.Name != name || Vector2.Distance(new Vector2(n.X, n.Z), g.To) > 2.4f) return null;
        return n;
    }

    /// <summary>What a shop will sell the guest: gear their class can use, potions, and the temple's healing.</summary>
    static IEnumerable<(int index, ShopItem item)> GuestWares(Npc shop, PartyClass cls) =>
        Shops.Stock(shop.Shop, shop.Town!)
            .Select((item, i) => (i, item))
            .Where(t => t.item.Ware switch
            {
                Ware.Weapon or Ware.Armor or Ware.Shield => t.item.UsableBy(cls),
                Ware.Potion or Ware.Healing => true,
                _ => false,
            });

    void GuestTalk(Companion g, int index, string name)
    {
        var n = GuestNpc(g, index, name);
        if (n == null) return;
        switch (n.Role)
        {
            case NpcRole.Shopkeeper or NpcRole.Priest when n.Town != null:
                SendShop(g, index, n, "");
                break;
            case NpcRole.Innkeeper:
                TellGuest($"{n.Name}: \"Your leader keeps the purse. Ask them about a room.\"");
                break;
            case NpcRole.Recruit or NpcRole.Ferryman or NpcRole.Captain or NpcRole.Boatman:
                TellGuest($"{n.Name} would rather speak with the party's leader.");
                break;
            default:
                if (QuestWaiting(n)) { TellGuest($"{n.Name} has a task for your party. Your leader should talk to them."); break; }
                string line = VillagerLine(n);
                TellGuest($"{n.Name}: \"{line}\"");
                break;
        }
    }

    void SendShop(Companion g, int index, Npc n, string note)
    {
        var shop = new NetShop
        {
            Npc = index, Title = Shops.Title(n.Shop), Greeting = $"{n.Name}: \"{Greeting(n.Shop)}\"" + (DiscountPct(n) > 0 ? $"  (Party price: {DiscountPct(n)}% off.)" : ""), Gold = gold, Note = note,
        };
        foreach (var (i, item) in GuestWares(n, g.Class))
        {
            string now = item.Ware is Ware.Weapon or Ware.Armor or Ware.Shield
                ? $"   (now: {g.Kit.Get(item.Ware)?.Short ?? "nothing"})"
                : item.Ware == Ware.Potion ? $"   (party has {potions})" : "";
            shop.Items.Add(new NetWare { Index = i, Name = item.Name, Price = PriceFor(item, n), Desc = item.Desc, Now = now });
        }
        link?.Send(new NetMsg { T = "shop", Shop = shop });
    }

    void GuestBuy(Companion g, int index, string name, int itemIndex)
    {
        var n = GuestNpc(g, index, name);
        if (n == null || n.Town == null || n.Role is not (NpcRole.Shopkeeper or NpcRole.Priest)) return;
        var ware = GuestWares(n, g.Class).Where(t => t.index == itemIndex).Select(t => t.item).FirstOrDefault();
        if (ware == null) return;
        int price = PriceFor(ware, n);
        if (gold < price) { SendShop(g, index, n, $"The party can't afford the {ware.Name} ({price} gold)."); return; }

        string note;
        switch (ware.Ware)
        {
            case Ware.Weapon or Ware.Armor or Ware.Shield:
                gold -= price;
                NoteSpent(n, price);
                var item = GearItem.From(ware);
                var old = g.Kit.Set(item.Slot, item);
                string stat = item.Slot == Ware.Weapon ? $"attack {g.Attack}" : $"defense {g.Defense}";
                note = $"You buy the {item.Name} and put it on ({stat}).";
                if (old != null)
                {
                    if (BagFree > 0) { bag.Add(old); note += $" Your old {old.Name} goes in the party bag."; }
                    else { gold += old.SellPrice; note += $" The bag is full, so the merchant takes your old {old.Name} for {old.SellPrice} gold."; }
                }
                Log($"{g.Name} buys the {item.Name} ({stat}).", GoldC);
                Sfx.Play(Snd.Coin);
                break;
            case Ware.Potion:
                if (!Fits(potions, ware.Power)) { SendShop(g, index, n, "The party's bag is full. The leader needs to make room."); return; }
                gold -= price;
                NoteSpent(n, price);
                potions += ware.Power;
                note = $"You buy a {ware.Name} for the party's pack. (F to drink)";
                Log($"{g.Name} buys a {ware.Name} for the party.", GoldC);
                Sfx.Play(Snd.Coin);
                break;
            case Ware.Healing:
                if (hp == maxHp && party.All(c => c.Hp == c.MaxHp)) { SendShop(g, index, n, "Everyone in the party is already in good health."); return; }
                gold -= price;
                NoteSpent(n, price);
                hp = maxHp;
                foreach (var c in party) c.Hp = c.MaxHp;
                note = "The priest's prayer washes over the party. Everyone is fully healed.";
                Log($"{g.Name} pays for a healing prayer. The whole party is healed.", Green);
                Sfx.Play(Snd.Secret);
                break;
            default:
                return;
        }
        SendShop(g, index, n, note);
    }

    // ================================================================== guest side

    /// <summary>The townsperson nearest to you, within a couple of steps, and their place in the map's list.</summary>
    (Npc npc, int index)? NearestNpc(float reach)
    {
        (Npc, int)? best = null;
        float bestD = reach;
        for (int i = 0; i < map.Npcs.Count; i++)
        {
            var n = map.Npcs[i];
            float d = Vector2.Distance(Vector2.Lerp(n.From, n.To, Ease(npcAnim)), Me);
            if (d < bestD) { bestD = d; best = (n, i); }
        }
        return best;
    }

    void GuestTalkTo(Npc npc)
    {
        int index = map.Npcs.IndexOf(npc);
        if (index < 0) return;
        guestTalkNpc = npc;   // so their answer is spoken in their voice (GameVoice.cs)
        GuestSend(new NetCmd { Kind = "talk", Npc = index, Name = npc.Name });
    }

    /// <summary>The host opened (or refreshed) a shop for us: show it, and send what we pick.</summary>
    void ShowGuestShop(NetShop s)
    {
        if (s.Npc < 0 || s.Npc >= map.Npcs.Count) return;
        string name = map.Npcs[s.Npc].Name;
        if (talkingTo != map.Npcs[s.Npc] || dialog == null) StartTalk(map.Npcs[s.Npc]);
        var d = new Dialog { Title = s.Title, Lines = { s.Greeting, $"The party has {s.Gold} gold. What you buy is yours to wear." } };
        if (s.Note != "") d.Lines.Add(s.Note);
        if (s.Items.Count == 0) d.Lines.Add("Nothing here suits you. Your leader may find something for the party.");
        foreach (var w in s.Items)
        {
            var ware = w;
            d.Options.Add(($"{ware.Name}  -  {ware.Price}g   {ware.Desc}{ware.Now}",
                () => GuestSend(new NetCmd { Kind = "buy", Npc = s.Npc, Name = name, Item = ware.Index })));
        }
        d.Options.Add(("Leave", null));
        dialog = d;
    }

    /// <summary>Rebuilds someone's gear from a snapshot (the guest only needs names and bonuses).</summary>
    static Gear GearFrom(NetMate m)
    {
        GearItem? Item(int i, Ware slot) =>
            m.GearNames is { Length: 3 } && !string.IsNullOrEmpty(m.GearNames[i]) ? GearItem.Basic(m.GearNames[i], slot, m.GearPower[i]) : null;
        return new Gear { Weapon = Item(0, Ware.Weapon), Armor = Item(1, Ware.Armor), Shield = Item(2, Ware.Shield) };
    }

    static void PackGear(Companion c, NetMate m)
    {
        var slots = new[] { c.Kit.Weapon, c.Kit.Armor, c.Kit.Shield };
        for (int i = 0; i < 3; i++) { m.GearNames[i] = slots[i]?.Name ?? ""; m.GearPower[i] = slots[i]?.Power ?? 0; }
    }
}
