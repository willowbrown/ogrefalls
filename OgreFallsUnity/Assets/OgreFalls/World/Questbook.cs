using System;
using System.Collections.Generic;
using System.Linq;

namespace OgreFalls.World
{
    /// <summary>
    /// Side quests (Quests.cs) and the townsfolk's guide to the way ahead (Guide.cs, GameIsles.IslesGoal): who offers
    /// a task, counting the kills, carrying letters, paying you, Ogre Falls sealed until every task in the old lands is
    /// done, and what everyone says about your next step. Progress lives in your flags, as in the raylib game:
    /// "quest:ID" taken, "qby:ID=name" who asked, "qk:ID=N" creatures slain, "questdone:ID" paid, "told:placeN" marked.
    /// </summary>
    sealed class Questbook
    {
        readonly Fighter me;
        readonly GameMap world;
        readonly Func<GameMap> here;
        readonly Action<string> say;
        readonly Action<Dialog> show;
        readonly Random rng = new Random();

        public Questbook(Fighter me, GameMap world, Func<GameMap> here, Action<string> say, Action<Dialog> show)
        {
            this.me = me; this.world = world; this.here = here; this.say = say; this.show = show;
        }

        HashSet<string> Flags => me.Flags;
        GameMap Map => here();
        static IEnumerable<SideQuest> All => SideQuests.All;

        // ------------------------------------------------------------------ state

        bool Taken(SideQuest q) => Flags.Contains("quest:" + q.Id);
        public bool Paid(SideQuest q) => Flags.Contains("questdone:" + q.Id);
        /// <summary>Tasks in the old lands still undone (the Isles' tasks don't count towards the Ogre King).</summary>
        public int TasksLeft => All.Count(q => q.Continent < 2 && !Paid(q));
        static int OldLandTasks => All.Count(q => q.Continent < 2);
        public bool AllTasksDone => TasksLeft == 0;

        const int ForgeTasks = 6;
        int IsleTasksDone => All.Count(q => q.Continent == 2 && Paid(q));
        int EmberKeys => new[] { "emberkey:ice", "emberkey:fire", "emberkey:sea" }.Count(Flags.Contains);
        bool ForgeOpen => EmberKeys == 3 && IsleTasksDone >= ForgeTasks;

        int Count(SideQuest q)
        {
            string prefix = $"qk:{q.Id}=";
            foreach (var f in Flags)
                if (f.StartsWith(prefix) && int.TryParse(f.Substring(prefix.Length), out int n)) return n;
            return 0;
        }

        void SetCount(SideQuest q, int n)
        {
            Flags.RemoveWhere(f => f.StartsWith($"qk:{q.Id}="));
            Flags.Add($"qk:{q.Id}={n}");
        }

        /// <summary>Done and waiting for its reward.</summary>
        bool Ready(SideQuest q) => Taken(q) && !Paid(q) && q.Goal switch
        {
            QuestGoal.Boss => Flags.Contains("slain:" + q.Boss),
            QuestGoal.Letter => false,   // the innkeeper pays as soon as you hand it over
            _ => Count(q) >= q.Need,
        };

        Place PlaceOf(SideQuest q) => q.At != null ? world.Places.First(p => p.Name == q.At)
            : q.Boss == "oldgnasher" ? GnasherReach
            : q.Goal switch
            {
                QuestGoal.Cave => world.Places.First(p => p.Continent == q.Continent && p.Kind == PlaceKind.Cave),
                QuestGoal.Dungeon => world.Places.First(p => p.Continent == q.Continent && p.Kind == PlaceKind.Dungeon),
                QuestGoal.Boss => world.Places.First(p => p.Continent == q.Continent && p.Kind == PlaceKind.Cave),
                QuestGoal.Letter => world.Places.First(p => p.Continent == q.Continent && p.IsPort),
                _ => TownOf(q),
            };

        Place TownOf(SideQuest q) => q.Town != null ? world.Places.First(p => p.Name == q.Town)
            : world.Places.First(p => p.Continent == q.Continent && p.Kind == PlaceKind.Town && p.IsPort == q.AtPort);

        /// <summary>The quest this townsperson gives, if any: the first villager in the street gets a town's first task, and so on.</summary>
        SideQuest QuestOf(Npc n)
        {
            if (n.Role != NpcRole.Villager || n.Town == null || Map.Key != n.Town.Key) return null;
            int index = 0;
            foreach (var v in Map.Npcs)
            {
                if (v.Role != NpcRole.Villager) continue;
                if (v == n) break;
                index++;
            }
            return All.Where(q => TownOf(q) == n.Town).ElementAtOrDefault(index);
        }

        internal SideQuest QuestFor(Npc n) => QuestOf(n);

        /// <summary>What to show over someone's head: '!' for a task to offer, '?' for a reward to collect, or nothing.</summary>
        public char Mark(Npc n)
        {
            if (!(QuestOf(n) is SideQuest q) || Paid(q)) return ' ';
            if (Ready(q)) return '?';
            return Taken(q) ? ' ' : '!';
        }

        string Text(SideQuest q, string text)
        {
            var place = PlaceOf(q);
            var town = TownOf(q);
            string way = place == town ? "close by" : $"{Compass(place.X - town.X, place.Z - town.Z)} of here, {HowFar(place, town)}";
            return text.Replace("{place}", place.Name).Replace("{way}", way);
        }

        string Giver(SideQuest q)
        {
            string prefix = $"qby:{q.Id}=";
            var f = Flags.FirstOrDefault(s => s.StartsWith(prefix));
            return f != null ? f.Substring(prefix.Length) : "the one who asked";
        }

        string Progress(SideQuest q)
        {
            if (Ready(q)) return $"done! Return to {Giver(q)} in {TownOf(q).Name} for your reward.";
            string Kinds() => q.Species == null ? "creatures" : Listing(q.Species.Select(s => Plural(Bestiary.Defs[s].Name)));
            return q.Goal switch
            {
                QuestGoal.Boss when q.Boss == "oldgnasher" => $"slay Old Gnasher, in the sea off {PlaceOf(q).Name} on {WorldGen.IsleName(WorldGen.Saltspray)}.",
                QuestGoal.Boss => $"slay the {Bestiary.Defs[q.Boss].Name} in {PlaceOf(q).Name}.",
                QuestGoal.Letter => $"take {Giver(q)}'s {q.Parcel} to the innkeeper at {PlaceOf(q).Name}.",
                QuestGoal.Wilds => $"slay {Kinds()} in the wilds ({Count(q)}/{q.Need}).",
                _ => $"slay {Kinds()} in {PlaceOf(q).Name} ({Count(q)}/{q.Need}).",
            };
        }

        static string Plural(string name) => name.EndsWith("wolf") ? name.Substring(0, name.Length - 1) + "ves" : name + "s";

        static string Listing(IEnumerable<string> items)
        {
            var l = items.ToList();
            return l.Count <= 1 ? string.Concat(l) : string.Join(", ", l.Take(l.Count - 1)) + " and " + l[l.Count - 1];
        }

        // ------------------------------------------------------------------ talking

        /// <summary>A quest giver: offers the task, reminds you of it, or pays you. False if they have no task for you.</summary>
        public bool Talk(Npc npc)
        {
            if (!(QuestOf(npc) is SideQuest q) || Paid(q)) return false;
            var d = new Dialog { Title = $"{npc.Name}: {q.Title}" };
            void News() => show(new Dialog { Title = npc.Name, Lines = { $"\"{VillagerLine(npc)}\"" }, Options = { ("Goodbye", null) } });
            if (!Taken(q))
            {
                d.Lines.Add($"\"{Text(q, q.Pitch)}\"");
                d.Lines.Add(q.Goal == QuestGoal.Letter
                    ? $"Reward: {q.Gold} gold and {q.Xp} experience, paid on delivery."
                    : $"Reward: {q.Gold} gold and {q.Xp} experience.");
                d.Options.Add(("I'll do it", () => Take(q, npc)));
                d.Options.Add(("Not now", null));
                d.Options.Add(("Any news?", News));
            }
            else if (Ready(q))
            {
                d.Lines.Add($"\"{q.Thanks}\"");
                d.Lines.Add($"You receive {q.Gold} gold and {q.Xp} experience.");
                d.Options.Add(("Thank you", null));
                string level = Pay(q);
                if (level != null) d.Lines.Add(level);
                if (KingReveal() is string news) d.Lines.Add(news);
            }
            else
            {
                d.Lines.Add(q.Goal == QuestGoal.Letter
                    ? $"\"Have you taken my {q.Parcel} to {PlaceOf(q).Name} yet? The innkeeper there is waiting for it.\""
                    : "\"How goes it? I'm counting on you.\"");
                d.Lines.Add($"Your task: {Progress(q)}");
                d.Options.Add(("I'm on it", null));
                d.Options.Add(("Any news?", News));
            }
            show(d);
            return true;
        }

        void Take(SideQuest q, Npc npc)
        {
            Flags.Add("quest:" + q.Id);
            Flags.Add($"qby:{q.Id}={npc.Name}");
            Flags.Add("told:" + PlaceOf(q).Key);
            string told = q.Goal == QuestGoal.Letter ? $"New task: {q.Title}. You carry {npc.Name}'s {q.Parcel}." : $"New task: {q.Title}. Press I to see your tasks.";
            if (q.Goal == QuestGoal.Boss && Ready(q)) told += $" You've already slain the {Bestiary.Defs[q.Boss].Name}! Tell {npc.Name}.";
            say(told);
        }

        /// <summary>The reward: gold and experience. Returns the level-up news, if any.</summary>
        string Pay(SideQuest q)
        {
            Flags.Add("questdone:" + q.Id);
            Flags.RemoveWhere(f => f.StartsWith($"qk:{q.Id}="));
            me.Gold += q.Gold;
            string level = me.GainXp(q.Xp);
            say($"Task complete: {q.Title}. +{q.Gold} gold, +{q.Xp} xp." + (level != null ? " " + level : ""));
            return level;
        }

        /// <summary>An innkeeper at a port takes the letter you carry and pays you. True if a letter was delivered (its box is showing).</summary>
        public bool DeliverLetter(Action then)
        {
            var town = Map.Place;
            if (town == null) return false;
            var q = All.FirstOrDefault(s => s.Goal == QuestGoal.Letter && PlaceOf(s) == town && Taken(s) && !Paid(s));
            if (q == null) return false;
            string from = Giver(q);
            string level = Pay(q);
            var d = new Dialog { Title = q.Title };
            d.Lines.Add($"You hand the innkeeper the {q.Parcel} from {from}.");
            d.Lines.Add(q.Thanks != "" ? $"Innkeeper: \"{q.Thanks}\""
                : q.Continent == 0 ? "Innkeeper: \"Word from my old friend at last! Here, for your trouble.\""
                : "Innkeeper: \"Ogres massing... I'll see the harbour hears of it tonight. You've done us a real service.\"");
            d.Lines.Add($"You receive {q.Gold} gold and {q.Xp} experience.");
            if (level != null) d.Lines.Add(level);
            if (KingReveal() is string news) d.Lines.Add(news);
            d.Options.Add(("Continue", then));
            show(d);
            return true;
        }

        /// <summary>Right after the last old-land task is paid for: where the Ogre King hides. Null otherwise.</summary>
        string KingReveal()
        {
            if (!AllTasksDone || Flags.Contains("slain:ogreking")) return null;
            var falls = world.Places.First(p => p.IsFinal);
            if (!Flags.Add("told:" + falls.Key)) return null;   // already told
            return $"\"You've helped every town in both lands, so you should hear this: the Ogre King hides in the caverns beneath {falls.Name}. The great stones that sealed them have been rolled away. Go, and end him.\"";
        }

        /// <summary>Ogre Falls, before every old-land task is done (and the Ogre King still lives): sealed. True if so (its box is showing).</summary>
        public bool FallsSealed(Place p)
        {
            if (!p.IsFinal || AllTasksDone || Flags.Contains("slain:ogreking")) return false;
            show(new Dialog
            {
                Title = p.Name,
                Lines =
                {
                    "Great stones seal the way into the caverns. You can hear the ogres moving somewhere far below.",
                    $"Only those who have helped every town in both lands will be shown the way in. {(TasksLeft == 1 ? "One task is" : $"{TasksLeft} tasks are")} still undone: look for the gold ! over a townsperson's head.",
                },
                Options = { ("Leave", null) },
            });
            return true;
        }

        /// <summary>A creature died: it counts for every task it fits (GamePlay.QuestKill).</summary>
        public void Killed(Enemy e)
        {
            var map = Map;
            foreach (var q in All)
            {
                if (!Taken(q) || Paid(q)) continue;
                if (q.Goal == QuestGoal.Boss)
                {
                    if (e.Def.Key == q.Boss) say($"Task done: {q.Title}. Return to {Giver(q)} in {TownOf(q).Name}.");
                    continue;
                }
                if (q.Goal == QuestGoal.Letter || Count(q) >= q.Need || e.Has(Trait.Boss)) continue;
                bool fits = q.Goal == QuestGoal.Wilds
                    ? map.Key == "world" && WorldGen.ContinentOf(e.X) == q.Continent
                    : map.Place == PlaceOf(q);
                if (!fits || (q.Species != null && !q.Species.Contains(e.Def.Key))) continue;
                int n = Count(q) + 1;
                SetCount(q, n);
                if (n >= q.Need) say((q.Found != null ? q.Found + " " : "") + $"Task done: {q.Title}. Return to {Giver(q)} in {TownOf(q).Name}.");
                else say($"{q.Title}: {n}/{q.Need}");
            }
        }

        /// <summary>The I key: your next step and every task you've taken (the raylib character sheet's quest lines).</summary>
        public Dialog Sheet()
        {
            var d = new Dialog { Title = "Your tasks" };
            d.Lines.Add(QuestLine());
            foreach (var q in All.Where(q => Taken(q) && !Paid(q))) d.Lines.Add($"Task, {q.Title}: {Progress(q)}");
            if (d.Lines.Count == 1) d.Lines.Add("No tasks taken. Look for the gold ! over a townsperson's head.");
            d.Options.Add(("Close", null));
            return d;
        }

        // ------------------------------------------------------------------ the guide (Guide.cs)

        int HereContinent()
        {
            var m = Map;
            return m.Key == "world" ? ContinentAtYou() : m.Place?.Continent ?? ContinentAtYou();
        }

        /// <summary>Set by the player: your square's x on the world map, for which land you're in.</summary>
        public Func<int> YouX = () => 0;
        int ContinentAtYou() => WorldGen.ContinentOf(YouX());

        Place IslesPort => world.Places.First(p => p.Continent == 2 && p.IsPort);
        Place EastPort => world.Places.First(p => p.Continent == 1 && p.IsPort);

        /// <summary>Your next step: where, why, and whether it's the ferry. Null once the story is done.</summary>
        (Place Where, string Why, bool Ferry)? NextGoal(int continent)
        {
            if (Flags.Contains("slain:ogreking")) return IslesGoal(continent);
            if (!Flags.Contains("seal"))
            {
                var keep = world.Places.First(p => p.Continent == 0 && p.Kind == PlaceKind.Dungeon);
                return (keep, $"No ship will sail east to the Ogre King without the Captain's Seal, and the Bandit Lord stole it. He hides in {keep.Name}.", false);
            }
            var port = world.Places.First(p => p.Continent == continent && p.IsPort);
            if (!AllTasksDone)
            {
                string left = TasksLeft == 1 ? "One task is" : $"{TasksLeft} tasks are";
                string intro = $"Nobody knows where the Ogre King hides. They say whoever helps every town in both lands will learn the way. {left} still undone.";
                var open = All.Where(q => q.Continent == continent && !Paid(q)).ToList();
                var talk = open.FirstOrDefault(q => !Taken(q) || Ready(q));
                if (talk != null)
                    return (TownOf(talk), Ready(talk)
                        ? $"{intro} {Giver(talk)} in {TownOf(talk).Name} is waiting to pay you."
                        : $"{intro} Someone in {TownOf(talk).Name} needs your help: look for the gold ! over their head.", false);
                if (open.FirstOrDefault() is SideQuest work)
                    return (PlaceOf(work), $"{intro} Your task, {work.Title}: {Progress(work)}", false);
                return continent == 0
                    ? (port, $"{intro} The folk of the east need help too. Show the Captain's Seal to the ferryman at {port.Name} and he'll carry you across.", true)
                    : (port, $"{intro} The rest are back in the west. The ferryman at {port.Name} will carry you across.", true);
            }
            if (continent == 0)
                return (port, $"You've helped every town, and now you know where the Ogre King hides! Show the Captain's Seal to the ferryman at {port.Name} and he'll carry you east, to the land of the ogres.", true);
            var falls = world.Places.First(p => p.IsFinal);
            return (falls, $"The Ogre King waits in the caverns beneath {falls.Name}.", false);
        }

        (Place Where, string Why, bool Ferry)? IslesGoal(int continent)
        {
            if (!Flags.Contains("chart") || Flags.Contains("slain:morvanna")) return null;
            bool been = Flags.Contains("isles");
            if (continent == 0)
                return (world.Places.First(p => p.Continent == 0 && p.IsPort),
                    $"You slew the Ogre King! And that sea chart... Captain Brannoc at {EastPort.Name} could read it. Take the ferry east first.", true);
            if (continent == 1)
                return (EastPort, been
                    ? $"Back from the Shattered Isles? Captain Brannoc at the docks of {EastPort.Name} sails there whenever you like."
                    : $"A chart of the eastern sea? Show it to Captain Brannoc at the docks of {EastPort.Name}. If anyone can sail past those reefs, he can.", true);
            var forge = world.Places.First(p => p.Continent == 2 && p.Island == WorldGen.Kharun);
            var icewell = world.Places.First(p => p.Continent == 2 && p.Kind == PlaceKind.Cave);
            var halls = world.Places.First(p => p.Continent == 2 && p.Kind == PlaceKind.Dungeon && p.Island == WorldGen.Cinderreach);
            bool ice = Flags.Contains("slain:hrimfang"), fire = Flags.Contains("slain:cinderqueen");
            if (!ice)
                return (icewell, fire
                    ? $"You have the Cinder Queen's key already! Another lies with Jarl Hrimfang, a frost giant who rules {icewell.Name} on {WorldGen.IsleName(WorldGen.Rimeholm)} with his wolves."
                    : $"So the Ogre King had a mistress! The Ember Witch, we call her. She hides in the Titan's Forge on {WorldGen.IsleName(WorldGen.Kharun)}, sealed shut by three Ember Keys, and she gave one to each of her lieutenants. The first is Jarl Hrimfang, a frost giant who rules {icewell.Name} on {WorldGen.IsleName(WorldGen.Rimeholm)} with his wolves.", false);
            if (!fire)
                return (halls, $"You took the first Ember Key from Jarl Hrimfang! The second lies with his sister, the Cinder Queen, a great fire salamander in {halls.Name} on {WorldGen.IsleName(WorldGen.Cinderreach)}. Mind the burning ground.", false);
            if (!Flags.Contains("slain:oldgnasher"))
                return (GnasherReach, $"Two Ember Keys, from the Jarl and the Cinder Queen! The third went into the sea: they say the Witch fed it to Old Gnasher, the great serpent that sinks our boats off the shore of {WorldGen.IsleName(WorldGen.Saltspray)}. Fight him from the beach, and stay back when he spits.", false);
            if (!ForgeOpen)
            {
                int left = ForgeTasks - IsleTasksDone;
                string intro = $"All three Ember Keys! But the old folk say the Forge's runes open only for one the Isles trust. Help our towns: {left} more {(left == 1 ? "task" : "tasks")} to go.";
                var open = All.Where(q => q.Continent == 2 && !Paid(q)).ToList();
                if (open.FirstOrDefault(q => !Taken(q) || Ready(q)) is SideQuest talk)
                    return (TownOf(talk), Ready(talk)
                        ? $"{intro} {Giver(talk)} in {TownOf(talk).Name} is waiting to pay you."
                        : $"{intro} Someone in {TownOf(talk).Name} needs your help: look for the gold ! over their head.", false);
                if (open.FirstOrDefault() is SideQuest work)
                    return (PlaceOf(work), $"{intro} Your task, {work.Title}: {Progress(work)}", false);
            }
            return (forge, $"The Isles trust you, and you hold all three Ember Keys: the Titan's Forge on {WorldGen.IsleName(WorldGen.Kharun)} will open for you. Morvanna, the Ember Witch, waits at the bottom, trying to wake the titan. Break her fire crystals, and watch the floor.", false);
        }

        /// <summary>What a townsperson tells you about the way ahead.</summary>
        string GuideLine(Npc npc)
        {
            var town = npc.Town;
            if (town == null) return "Good day.";
            if (!(NextGoal(town.Continent) is var (goal, why, ferry)))
                return Flags.Contains("slain:morvanna")
                    ? Pick("You beat the Ember Witch! The Isles are free, and the titan sleeps on.", "They're singing about you in every inn from here to the Isles!")
                    : Pick("You slew the Ogre King! We can sleep at night again.", "The Ogre King is dead! Drinks are on the house wherever you go.");
            Flags.Add("told:" + goal.Key);
            if (goal == town) return ferry ? $"{why} The docks are just outside the town gate." : why;

            string way = $"{FirstUpper(goal.Name)} {(goal.Name.EndsWith("s") ? "lie" : "lies")} {Compass(goal.X - town.X, goal.Z - town.Z)} of {town.Name}, {HowFar(goal, town)}.";
            var hub = world.Places.First(p => p.Continent == town.Continent && p.Kind == PlaceKind.Town && !p.IsPort);
            string road = town == hub || goal == hub
                ? "Follow the road out of town."
                : $"The road runs by way of {hub.Name}, then {Compass(goal.X - hub.X, goal.Z - hub.Z)} from there."
                  + (Far(town, goal) < Far(town, hub) ? " It's quicker straight across country, if the rivers let you through." : "");
            if (goal.Continent != town.Continent) road = "";
            else if (goal == GnasherReach)
                road = goal.Island == town.Island ? "Head down to the shore." : $"Take a boat from the jetty on {WorldGen.IsleName(town.Island)}, then head along the coast.";
            else if (town.Continent == 2)
                road = goal.Island == town.Island ? "Follow the road out of town." : $"Take a boat from the jetty on {WorldGen.IsleName(town.Island)}.";
            return $"{why} {way} {road}".Replace("  ", " ").TrimEnd();
        }

        /// <summary>A townsperson's next remark: the way ahead first, then their own gossip, then the way again.</summary>
        public string VillagerLine(Npc n)
        {
            var lines = n.Lines ?? Array.Empty<string>();
            int i = n.LineIndex++ % (lines.Length + 1);
            return i == 0 ? GuideLine(n) : lines[i - 1];
        }

        /// <summary>The place townsfolk sent you to, if they have: it blinks on the map.</summary>
        public Place MarkedGoal()
        {
            var g = NextGoal(HereContinent());
            return g != null && Flags.Contains("told:" + g.Value.Where.Key) ? g.Value.Where : null;
        }

        /// <summary>Your next step in a few words.</summary>
        public string QuestLine()
        {
            int continent = HereContinent();
            var next = NextGoal(continent);
            if (next == null)
                return Flags.Contains("slain:morvanna") ? "Quest complete: the Ember Witch is defeated, and the Shattered Isles are free!" : "Quest complete: the Ogre King is slain!";
            var (g, _, ferry) = next.Value;
            if (Flags.Contains("slain:ogreking") && continent == 2)
                return !Flags.Contains("slain:hrimfang") ? "Quest: take an Ember Key from Jarl Hrimfang, deep in the Icewell Caverns on Rimeholm."
                    : !Flags.Contains("slain:cinderqueen") ? "Quest: take the second Ember Key from the Cinder Queen, in the Obsidian Halls on Cinderreach."
                    : !Flags.Contains("slain:oldgnasher") ? "Quest: take the third Ember Key from Old Gnasher, the sea serpent off the shore of Saltspray."
                    : !ForgeOpen ? $"Quest: you hold all 3 Ember Keys. Help the towns of the Isles ({IsleTasksDone} of {ForgeTasks} tasks done) and the Titan's Forge will open."
                    : "Quest: defeat Morvanna, the Ember Witch, in the Titan's Forge on Mount Kharun.";
            if (Flags.Contains("slain:ogreking"))
                return Flags.Contains("isles")
                    ? $"Quest: Captain Brannoc at {EastPort.Name} sails back to the Shattered Isles, where the Ember Witch waits."
                    : $"Quest: the Ogre King is slain! Show your sea chart to Captain Brannoc at the docks of {EastPort.Name}.";
            if (!Flags.Contains("seal")) return $"Quest: recover the Captain's Seal from the Bandit Lord in {g.Name}. Townsfolk can tell you the way.";
            if (!AllTasksDone) return $"Quest: help every town in both lands to learn where the Ogre King hides ({OldLandTasks - TasksLeft} of {OldLandTasks} tasks done).";
            return ferry ? $"Quest: you carry the Captain's Seal. Take the ferry east from {g.Name}." : $"Quest: slay the Ogre King beneath {g.Name}.";
        }

        string Pick(params string[] s) => s[rng.Next(s.Length)];

        static string Compass(int dx, int dz)
        {
            double ang = Math.Atan2(dx, -dz) * 180 / Math.PI;   // map north is up (smaller z)
            string[] names = { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" };
            return names[((int)Math.Round(ang / 45) + 8) % 8];
        }

        static double Far(Place a, Place b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
        static string HowFar(Place a, Place b) { double d = Far(a, b); return d < 14 ? "not far at all" : d < 28 ? "a fair walk away" : "a long road away"; }
        static string FirstUpper(string s) => s.Length > 0 ? char.ToUpper(s[0]) + s.Substring(1) : s;

        // ------------------------------------------------------------------ Gnasher's Reach (GameGnasher.cs)

        Place reach;

        /// <summary>
        /// The stretch of Saltspray's shore facing Mount Kharun where Old Gnasher swims: not one of the world's places,
        /// just a spot the guide and the quests can name. Worked out from the world the same way every time.
        /// </summary>
        Place GnasherReach
        {
            get
            {
                if (reach != null) return reach;
                var gull = IslesPort;
                var jetty = world.Landings[WorldGen.Saltspray];
                var kharun = world.Places.First(p => p.Continent == 2 && p.Island == WorldGen.Kharun);
                var land = new HashSet<(int, int)>();
                var todo = new Queue<(int x, int z)>();
                todo.Enqueue((gull.X, gull.Z)); land.Add((gull.X, gull.Z));
                while (todo.Count > 0)
                {
                    var (x, z) = todo.Dequeue();
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + Dirs.DX[k], nz = z + Dirs.DZ[k];
                        if (world.In(nx, nz) && world.Walkable(nx, nz) && world.Get(nx, nz) != Tile.Dock && land.Add((nx, nz))) todo.Enqueue((nx, nz));
                    }
                }
                bool Sea(int x, int z) => world.In(x, z) && (world.Get(x, z) == Tile.Ocean || world.Get(x, z) == Tile.Water);
                int OpenSea(int x, int z) { int n = 0; for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) if (Sea(x + dx, z + dz)) n++; return n; }
                int Dist(int x, int z, int ax, int az) => Math.Abs(x - ax) + Math.Abs(z - az);
                (int x, int z) best = (-1, -1);
                double bestScore = double.MaxValue;
                foreach (var (x, z) in land)
                {
                    bool coast = Enumerable.Range(0, 4).Any(k => Sea(x + Dirs.DX[k], z + Dirs.DZ[k]) && OpenSea(x + Dirs.DX[k], z + Dirs.DZ[k]) >= 6);
                    if (!coast || Dist(x, z, jetty.DockX, jetty.DockZ) < 9 || Dist(x, z, gull.X, gull.Z) < 8) continue;
                    if (gull.IsPort && Dist(x, z, gull.DockX, gull.DockZ) < 8) continue;
                    double score = Math.Sqrt((x - kharun.X) * (x - kharun.X) + (z - kharun.Z) * (z - kharun.Z));
                    if (score < bestScore) { bestScore = score; best = (x, z); }
                }
                if (best.x < 0) best = (jetty.LandX, jetty.LandZ);
                return reach = new Place
                {
                    Index = 900, Name = "Gnasher's Reach", Kind = PlaceKind.Cave, X = best.x, Z = best.z,
                    Continent = 2, Island = WorldGen.Saltspray, Tier = 23,
                };
            }
        }
    }
}
