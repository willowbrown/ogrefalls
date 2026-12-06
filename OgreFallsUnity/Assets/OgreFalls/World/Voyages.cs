using System;
using System.Linq;

namespace OgreFalls.World
{
    /// <summary>
    /// Getting about by sea (GamePlay.FerryDialog and Sail, GameIsles.CaptainDialog, BoatDialog and RowTo): the ferry
    /// between the two old lands (east only with the Captain's Seal), Captain Brannoc's Gull to the Shattered Isles
    /// (only with the Ogre King's sea chart), and the boatmen rowing between the islands. Also the Titan's Forge gates
    /// (GameForge.ForgeSealedLines), which stay shut until you hold the three Ember Keys and the Isles trust you.
    /// </summary>
    sealed class Voyages
    {
        readonly Fighter me;
        readonly GameMap world;
        readonly Action<string> say;
        readonly Action<Dialog> show;
        readonly Action<int, int, int, string> land;

        /// <param name="land">Puts you ashore on the world map at a square, facing a way (0 north .. 3 west), and says what happened.</param>
        public Voyages(Fighter me, GameMap world, Action<string> say, Action<Dialog> show, Action<int, int, int, string> land)
        {
            this.me = me; this.world = world; this.say = say; this.show = show; this.land = land;
        }

        int Party => me.Data.Party?.Count ?? 0;
        int ShipFare => 80 + Party * 20;
        int BoatFare => 15 + Party * 5;
        Place IslesPort => world.Places.First(p => p.Continent == 2 && p.IsPort);
        Place EastPort => world.Places.First(p => p.Continent == 1 && p.IsPort);

        /// <summary>The ferryman, the captain or a boatman: their offer opens. False for anyone else.</summary>
        public bool Talk(Npc npc)
        {
            switch (npc.Role)
            {
                case NpcRole.Ferryman when npc.Port != null: Ferry(npc); return true;
                case NpcRole.Captain when npc.Port != null: Captain(npc); return true;
                case NpcRole.Boatman when npc.Landing != null: Boat(npc); return true;
                default: return false;
            }
        }

        void Ferry(Npc npc)
        {
            var port = npc.Port;
            var dest = world.Places.First(p => p.IsPort && p.Continent == (port.Continent == 0 ? 1 : 0));
            int price = 40 + Party * 15;
            var d = new Dialog { Title = "Ferryman" };
            if (port.Continent == 0 && !me.Flags.Contains("seal"))
            {
                d.Lines.Add("\"East? Not without the Captain's Seal, friend. No captain sails without it.\"");
                d.Lines.Add("\"The Bandit Lord of the Old Keep stole it. Get it back and I'll take you across.\"");
                d.Options.Add(("Leave", null));
                show(d);
                return;
            }
            d.Lines.Add($"\"Bound for {dest.Name}? It's a rough crossing, but she's a good ship.\"");
            d.Lines.Add($"You have {me.Gold} gold.");
            d.Options.Add(($"Sail to {dest.Name} ({price} gold)", () => Sail(dest, price)));
            d.Options.Add(("Leave", null));
            // No room for Captain Brannoc beside this dock (a few worlds): the ferryman books you on his ship instead.
            if (port.Continent == 1 && me.Flags.Contains("chart") && !world.Npcs.Any(n => n.Role == NpcRole.Captain && n.Port == port))
            {
                d.Lines.Insert(1, "\"Got a chart for the Isles, have you? Captain Brannoc's Gull is moored right behind me. I'll row you out to her.\"");
                d.Options.Insert(1, ($"Sail to the Shattered Isles ({ShipFare} gold)", () => Sail(IslesPort, ShipFare)));
            }
            show(d);
        }

        void Captain(Npc npc)
        {
            var d = new Dialog { Title = npc.Name };
            if (npc.Port.Continent == 2)
            {
                d.Lines.Add($"\"Homesick already? The Gull sails back to {EastPort.Name} whenever you like.\"");
                d.Lines.Add($"You have {me.Gold} gold.");
                d.Options.Add(($"Sail to {EastPort.Name} ({ShipFare} gold)", () => Sail(EastPort, ShipFare)));
                d.Options.Add(("Stay", null));
            }
            else if (!me.Flags.Contains("chart"))
            {
                d.Lines.Add("\"Brannoc's the name, and the Gull's my ship. Fastest keel on this coast.\"");
                d.Lines.Add("\"East of here? Nothing but reefs and fog. Every captain who tried it fed the fish. Bring me a proper chart and I'll think about it.\"");
                d.Options.Add(("Goodbye", null));
            }
            else
            {
                d.Lines.Add("\"Let me see that chart... By the deep! A safe passage through the eastern reefs, and islands beyond. The Shattered Isles, it says.\"");
                d.Lines.Add("\"Folk say there's fire and ice out there, and people too. I'll take you, if your purse can stand it.\"");
                d.Lines.Add($"You have {me.Gold} gold.");
                d.Options.Add(($"Sail to the Shattered Isles ({ShipFare} gold)", () => Sail(IslesPort, ShipFare)));
                d.Options.Add(("Not yet", null));
            }
            show(d);
        }

        void Boat(Npc npc)
        {
            var here = npc.Landing;
            var d = new Dialog { Title = $"Boatman of {here.Name}" };
            d.Lines.Add("\"Need rowing somewhere? The sea's calm enough between the islands, mostly.\"");
            d.Lines.Add($"You have {me.Gold} gold.");
            foreach (var l in world.Landings.Where(l => l != here))
            {
                var to = l;
                d.Options.Add(($"Row to {to.Name} ({BoatFare} gold)", () => RowTo(to, BoatFare)));
            }
            d.Options.Add(("Leave", null));
            show(d);
        }

        /// <summary>Which way to face on landing: toward the dock you came in by.</summary>
        static int Facing(int dockX, int dockZ, int landX, int landZ) =>
            dockX > landX ? 1 : dockX < landX ? 3 : dockZ > landZ ? 2 : 0;

        void Sail(Place dest, int price)
        {
            if (me.Gold < price) { say("You can't afford the passage."); return; }
            me.Gold -= price;
            string told = dest.Continent == 2 && me.Flags.Add("isles")
                ? $"After a week at sea, threading the reefs by the chart, the Gull drops anchor at {dest.Name}, on the island of {WorldGen.IsleName(WorldGen.Saltspray)}. Welcome to the Shattered Isles."
                : $"After days at sea, you step ashore near {dest.Name}.";
            land(dest.LandX, dest.LandZ, Facing(dest.DockX, dest.DockZ, dest.LandX, dest.LandZ), told);
        }

        void RowTo(Landing to, int price)
        {
            if (me.Gold < price) { say("You can't afford the boat."); return; }
            me.Gold -= price;
            land(to.LandX, to.LandZ, Facing(to.DockX, to.DockZ, to.LandX, to.LandZ), $"The boatman rows you across to {to.Name}.");
        }

        // ------------------------------------------------------------------ the Titan's Forge

        /// <summary>Tasks of the Isles (Quests.cs) that must be done before the Forge opens: 6 of these 8.</summary>
        static readonly string[] IsleTasks = { "i_raiders", "i_supplies", "i_gnasher", "i_wolves", "i_expedition", "i_yeti", "i_dig", "i_queen" };
        const int ForgeTasks = 6;

        int EmberKeys => new[] { "emberkey:ice", "emberkey:fire", "emberkey:sea" }.Count(me.Flags.Contains);
        int IsleTasksDone => IsleTasks.Count(q => me.Flags.Contains("questdone:" + q));

        /// <summary>
        /// Mount Kharun's caves and the Forge stay shut until you hold the three keys and have done six of the Isles'
        /// tasks (GameIsles.IsleSealed). True if it's shut: its box is showing.
        /// </summary>
        public bool Sealed(Place p)
        {
            if (p.Continent != 2 || p.Kind == PlaceKind.Town || p.Island != WorldGen.Kharun) return false;
            var d = new Dialog { Title = char.ToUpper(p.Name[0]) + p.Name.Substring(1) };
            if (EmberKeys < 3)
            {
                d.Lines.Add("Black iron gates bar the way into the mountain, covered in glowing runes. Three keyholes, each shaped like a flame, are set into them.");
                d.Lines.Add($"You hold {EmberKeys} of the 3 Ember Keys. The townsfolk of the Isles know where the others are.");
            }
            else if (IsleTasksDone < ForgeTasks)
            {
                int left = ForgeTasks - IsleTasksDone;
                d.Lines.Add("The three Ember Keys turn with a grinding of old iron... and the gates hold fast. Below the keyholes, runes flare: the Forge opens only for one the Isles have come to trust.");
                d.Lines.Add($"Help the towns of the Isles: {left} more {(left == 1 ? "task" : "tasks")} to go. Look for the gold ! over a townsperson's head in Gullhaven, Frostmere and Emberwatch.");
            }
            else return false;
            d.Options.Add(("Leave", null));
            show(d);
            return true;
        }
    }
}
