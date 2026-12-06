using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// Townsfolk point the way. Whoever you talk to knows your next step on the road to the Ogre King
/// (the Old Keep for the Captain's Seal, then the ferry at the port, then every side quest in both lands, and only
/// then Ogre Falls), tells you which way it lies from their town and how far, and marks it on your map (M),
/// where it blinks until you get there.
/// </summary>
partial class Game
{
    /// <summary>
    /// Your next step: where to go and why, and whether it's the ferry. Null once the Ogre King is slain.
    /// After the seal, every side quest in both lands comes before the Ogre King (Quests.cs).
    /// </summary>
    (Place Where, string Why, bool Ferry)? NextGoal(int continent)
    {
        if (flags.Contains("slain:ogreking")) return IslesGoal(continent);   // on to the Shattered Isles (GameIsles.cs)
        if (!flags.Contains("seal"))
        {
            var keep = world.Places.First(p => p.Continent == 0 && p.Kind == PlaceKind.Dungeon);
            return (keep, $"No ship will sail east to the Ogre King without the Captain's Seal, and the Bandit Lord stole it. He hides in {keep.Name}.", false);
        }
        var port = world.Places.First(p => p.Continent == continent && p.IsPort);
        if (!AllTasksDone)
        {
            string left = TasksLeft == 1 ? "One task is" : $"{TasksLeft} tasks are";
            string intro = $"Nobody knows where the Ogre King hides. They say whoever helps every town in both lands will learn the way. {left} still undone.";
            // A task on this continent first: someone to talk to, or the place where an unfinished one sends you.
            var open = SideQuests.Where(q => q.Continent == continent && !QuestPaid(q)).ToList();
            var talk = open.FirstOrDefault(q => !QuestTaken(q) || QuestReady(q));
            if (talk != null)
                return (QuestTown(talk), QuestReady(talk)
                    ? $"{intro} {QuestGiver(talk)} in {QuestTown(talk).Name} is waiting to pay you."
                    : $"{intro} Someone in {QuestTown(talk).Name} needs your help: look for the gold ! over their head.", false);
            if (open.FirstOrDefault() is { } work)
                return (QuestPlace(work), $"{intro} Your task, {work.Title}: {QuestProgress(work)}", false);
            return continent == 0
                ? (port, $"{intro} The folk of the east need help too. Show the Captain's Seal to the ferryman at {port.Name} and he'll carry you across.", true)
                : (port, $"{intro} The rest are back in the west. The ferryman at {port.Name} will carry you across.", true);
        }
        if (continent == 0)
            return (port, $"You've helped every town, and now you know where the Ogre King hides! Show the Captain's Seal to the ferryman at {port.Name} and he'll carry you east, to the land of the ogres.", true);
        var falls = world.Places.First(p => p.IsFinal);
        return (falls, $"The Ogre King waits in the caverns beneath {falls.Name}.", false);
    }

    /// <summary>What a townsperson tells you about the way ahead, and the place gets marked on your map.</summary>
    string GuideLine(Npc npc)
    {
        var town = npc.Town;
        if (town == null) return "Good day.";
        if (NextGoal(town.Continent) is not var (goal, why, ferry))
            return flags.Contains("slain:morvanna")
                ? Pick("You beat the Ember Witch! The Isles are free, and the titan sleeps on.", "They're singing about you in every inn from here to the Isles!")
                : Pick("You slew the Ogre King! We can sleep at night again.", "The Ogre King is dead! Drinks are on the house wherever you go.");

        bool told = flags.Add("told:" + goal.Key);
        if (told) Log($"{goal.Name} is marked on your map. Press M to see it.", GoldC);

        if (goal == town)   // you're already there: the ferry, or someone in this very town
            return ferry ? $"{why} The docks are just outside the town gate." : why;

        string way = $"{FirstUpper(goal.Name)} {(goal.Name.EndsWith("s") ? "lie" : "lies")} {Compass(goal.X - town.X, goal.Z - town.Z)} of {town.Name}, {HowFar(goal, town)}.";
        // Roads run from each continent's main town to its port, its cave and its dungeon.
        var hub = world.Places.First(p => p.Continent == town.Continent && p.Kind == PlaceKind.Town && !p.IsPort);
        string road = town == hub || goal == hub
            ? "Follow the road out of town."
            : $"The road runs by way of {hub.Name}, then {Compass(goal.X - hub.X, goal.Z - hub.Z)} from there."
              + (Far(town, goal) < Far(town, hub) ? " It's quicker straight across country, if the rivers let you through." : "");
        if (goal.Continent != town.Continent) road = "";
        else if (goal == GnasherReach)   // not a place with a road: a stretch of shore (GameGnasher.cs)
            road = goal.Island == town.Island ? "Head down to the shore." : $"Take a boat from the jetty on {WorldGen.IsleName(town.Island)}, then head along the coast.";
        else if (town.Continent == 2)   // the Shattered Isles: a road on each island, boats between them
            road = goal.Island == town.Island ? "Follow the road out of town." : $"Take a boat from the jetty on {WorldGen.IsleName(town.Island)}.";
        return $"{why} {way} {road} I'll mark it on your map.".Replace("  ", " ").TrimEnd();
    }

    /// <summary>The next step in a few words, for the character sheet.</summary>
    string QuestLine()
    {
        int continent = HereContinent();
        return NextGoal(continent) switch
        {
            null => flags.Contains("slain:morvanna") ? "Quest complete: the Ember Witch is defeated, and the Shattered Isles are free!" : "Quest complete: the Ogre King is slain!",
            _ when flags.Contains("slain:ogreking") && continent == 2 => !flags.Contains("slain:hrimfang")
                ? "Quest: take an Ember Key from Jarl Hrimfang, deep in the Icewell Caverns on Rimeholm."
                : !flags.Contains("slain:cinderqueen")
                ? "Quest: take the second Ember Key from the Cinder Queen, in the Obsidian Halls on Cinderreach."
                : !flags.Contains("slain:oldgnasher")
                ? "Quest: take the third Ember Key from Old Gnasher, the sea serpent off the shore of Saltspray."
                : !ForgeOpen
                ? $"Quest: you hold all 3 Ember Keys. Help the towns of the Isles ({IsleTasksDone} of {ForgeTasks} tasks done) and the Titan's Forge will open."
                : "Quest: defeat Morvanna, the Ember Witch, in the Titan's Forge on Mount Kharun.",
            var (g, _, _) when flags.Contains("slain:ogreking") => flags.Contains("isles")
                ? $"Quest: Captain Brannoc at {EastPort.Name} sails back to the Shattered Isles, where the Ember Witch waits."
                : $"Quest: the Ogre King is slain! Show your sea chart to Captain Brannoc at the docks of {EastPort.Name}.",
            var (g, _, _) when !flags.Contains("seal") => $"Quest: recover the Captain's Seal from the Bandit Lord in {g.Name}. Townsfolk can tell you the way.",
            _ when !AllTasksDone => $"Quest: help every town in both lands to learn where the Ogre King hides ({OldLandTasks - TasksLeft} of {OldLandTasks} tasks done).",
            (var g, _, true) => $"Quest: you carry the Captain's Seal. Take the ferry east from {g.Name}.",
            var (g, _, _) => $"Quest: slay the Ogre King beneath {g.Name}.",
        };
    }

    /// <summary>The goal townsfolk have told you about, if any: blinks on the map.</summary>
    Place? MarkedGoal()
    {
        int continent = HereContinent();
        return NextGoal(continent) is var (g, _, _) && flags.Contains("told:" + g.Key) ? g : null;
    }

    static string Compass(int dx, int dz)
    {
        // Map north is up (smaller z).
        double ang = Math.Atan2(dx, -dz) * 180 / Math.PI;
        string[] names = { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" };
        return names[((int)Math.Round(ang / 45) + 8) % 8];
    }

    static double Far(Place a, Place b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

    static string HowFar(Place a, Place b)
    {
        double d = Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
        return d < 14 ? "not far at all" : d < 28 ? "a fair walk away" : "a long road away";
    }

    static string FirstUpper(string s) => s.Length > 0 ? char.ToUpper(s[0]) + s[1..] : s;

    /// <summary>A townsperson's next remark: the way ahead first, then their own gossip, then the way again.</summary>
    string VillagerLine(Npc n)
    {
        int i = n.LineIndex++ % (n.Lines.Length + 1);
        return i == 0 ? GuideLine(n) : n.Lines[i - 1];
    }

    /// <summary>Testing aid (--talktest): prints what townsfolk in each town say about the way ahead, at each stage of the quest.</summary>
    void StartTalkTest()
    {
        echoLog = true;
        StartNewGame(PartyClass.Warrior, 11);
        dialog = null;
        void Stage(string title)
        {
            Console.WriteLine($"=== {title}");
            foreach (var p in world.Places.Where(p => p.Kind == PlaceKind.Town))
            {
                var v = GetMap(p.Key).Npcs.First(n => n.Role == NpcRole.Villager);
                v.LineIndex = 0;
                Console.WriteLine($"  {p.Name} ({v.Name}): {VillagerLine(v)}");
            }
            Console.WriteLine($"  Sheet: {QuestLine()}");
        }
        foreach (var p in world.Places) Console.WriteLine($"place {p.Name} {p.Kind} c{p.Continent} at {p.X},{p.Z}{(p.IsPort ? " port" : "")}{(p.IsHome ? " home" : "")}");
        Stage("Start");
        flags.Add("seal"); Stage("Has the seal");
        flags.Add("slain:ogreking"); Stage("Ogre King slain");
        Environment.Exit(0);
    }
}
