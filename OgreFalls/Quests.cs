using System.Numerics;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>What a side quest asks of you.</summary>
enum QuestGoal
{
    Wilds,     // slay creatures out in the wilds of the quest's continent
    Cave,      // slay creatures in the continent's cave
    Dungeon,   // slay creatures in the continent's dungeon (the Old Keep, or the caverns beneath Ogre Falls)
    Boss,      // slay the boss named by Boss
    Letter,    // carry a letter to the innkeeper at the continent's port
}

/// <summary>
/// One side quest. Its giver is a townsperson in the continent's main town (AtPort false) or its port town (AtPort true):
/// the first quest of a town goes to the first villager there, the second to the second.
/// Need: how many creatures (Species limits which count; null = any). Pitch: what the giver says ({place} and {way} are filled in).
/// On the Shattered Isles, which have more than one town of each kind: Town names the giver's town, At the place the quest
/// sends you, Parcel what you carry (a letter, unless it says otherwise) and Found what you come across when it's done.
/// </summary>
record SideQuest(string Id, int Continent, bool AtPort, string Title, QuestGoal Goal, int Need, string[]? Species, string? Boss,
    int Gold, int Xp, string Pitch, string Thanks, string? Town = null, string? At = null, string Parcel = "letter", string? Found = null);

/// <summary>
/// Side quests: townsfolk on both continents ask for help, and pay in gold and experience. A gold "!" floats over anyone
/// with a task for you, and a "?" once it's done and they're waiting to pay you. Progress lives in the flags
/// (saved with your game and shared with a co-op friend): "quest:ID" taken, "qk:ID=N" creatures slain, "questdone:ID" paid.
/// </summary>
partial class Game
{
    static readonly SideQuest[] SideQuests =
    {
        // ---------------------------------------------------------------- the west: the main town
        new("w_wilds", 0, false, "Trouble on the Roads", QuestGoal.Wilds, 10, null, null, 60, 50,
            "Beasts have been at the carts again. Wolves, rats, goblins, I can't tell one from another in the dark. Slay ten creatures out in the wilds and the road will be safe for a while.",
            "The carters are singing your name! Here's what we gathered for you."),
        new("w_cave", 0, false, "Into the Dark", QuestGoal.Cave, 12, null, null, 90, 80,
            "Things crawl out of {place} at night and carry off our hens. Go in and slay twelve of them. It lies {way}.",
            "Not a hen missing all week! Take this, you've earned it."),
        new("w_letter", 0, false, "A Letter for the Port", QuestGoal.Letter, 0, null, null, 40, 30,
            "Would you carry a letter to the innkeeper at {place}, {way}? We're old friends, and they'll pay you for your trouble.",
            ""),
        // ---------------------------------------------------------------- the west: the port
        new("w_queen", 0, true, "The Spider Queen", QuestGoal.Boss, 0, null, "spiderqueen", 180, 120,
            "Our fishermen won't go near {place} since the Spider Queen made her nest at the bottom of it. Kill her, and the whole harbour will thank you. It lies {way}.",
            "The Spider Queen, dead! The fishermen have taken up a collection for you."),
        new("w_undead", 0, true, "Restless Bones", QuestGoal.Dungeon, 8, new[] { "skeleton", "zombie" }, null, 150, 120,
            "The dead walk in {place}, {way}. My grandfather is buried beneath it. Put eight of the skeletons and zombies back to rest, and I'll pay you well.",
            "Grandfather can rest easy now. Thank you, truly."),

        // ---------------------------------------------------------------- the east: the main town
        new("e_wilds", 1, false, "Hold the Line", QuestGoal.Wilds, 15, null, null, 250, 250,
            "Every week the beasts of the east come closer to our walls. Go out and slay fifteen of them before they come for us.",
            "The watch says the hills are quieter than they've been in years. Here's your pay."),
        new("e_wraith", 1, false, "The Wraith Lord", QuestGoal.Boss, 0, null, "wraithlord", 400, 350,
            "A Wraith Lord rules the deeps of {place}, {way}, and his cold reaches all the way to our wells. End him.",
            "The wells are warm again! The town council sends this, with its thanks."),
        new("e_letter", 1, false, "Word to the Harbour", QuestGoal.Letter, 0, null, null, 120, 100,
            "The harbour must hear that the ogres are massing. Take this letter to the innkeeper at {place}, {way}. They'll pay you when it's in their hands.",
            ""),
        // ---------------------------------------------------------------- the east: the port
        new("e_cave", 1, true, "Clear the Deeps", QuestGoal.Cave, 15, null, null, 300, 300,
            "The miners fled {place}, {way}, when the creatures came. Slay fifteen of them and the miners can go back to work.",
            "The miners are back at the rock face. They asked me to give you this."),
        new("e_ogres", 1, true, "Ogre Hunter", QuestGoal.Wilds, 6, new[] { "ogre", "troll", "marshtroll" }, null, 450, 400,
            "The ogres burned my farm, and the trolls picked over what was left. Go out into the wilds and slay six of them: ogres or trolls, I don't care which. You'll find them far from the coast.",
            "Six of the brutes! That's a start on what they owe me. Here, take this."),

        // ---------------------------------------------------------------- the Shattered Isles: Gullhaven
        new("i_raiders", 2, true, "Raiders on the Shore", QuestGoal.Wilds, 12, new[] { "raider" }, null, 550, 550,
            "The Ember Witch's raiders land on our beaches by night and burn whatever they can't carry off. Slay twelve of them, wherever on the Isles you find them.",
            "Twelve fewer torches on our beaches! The harbour's chest is open to you.", Town: "Gullhaven"),
        new("i_supplies", 2, true, "Supplies for Emberwatch", QuestGoal.Letter, 0, null, null, 300, 300,
            "The miners of {place} haven't had a supply boat in a month, not with Old Gnasher in the water. Would you carry this crate to the innkeeper there? It lies {way}.",
            "Flour, salt, and lamp oil! Bless you, and bless Gullhaven. Here's what we promised.", Town: "Gullhaven", At: "Emberwatch", Parcel: "crate of supplies"),
        new("i_gnasher", 2, true, "Net Breaker", QuestGoal.Boss, 0, null, "oldgnasher", 900, 800,
            "Old Gnasher has broken every net in the harbour and sunk three boats this year. He haunts {place}, {way}. Kill that beast, and every fisherman on the Isles will owe you.",
            "Old Gnasher, dead! The boats went out this morning, all of them. This is from every fisherman in Gullhaven.", Town: "Gullhaven"),
        // ---------------------------------------------------------------- the Shattered Isles: Frostmere
        new("i_wolves", 2, false, "Wolves at the Door", QuestGoal.Wilds, 10, new[] { "icewolf" }, null, 500, 500,
            "The ice wolves took two of our goats last night, right from inside the walls. Go out into the snow and slay ten of them.",
            "Ten wolves! The goats are sleeping easy, and so am I. Take this.", Town: "Frostmere"),
        new("i_expedition", 2, false, "The Lost Expedition", QuestGoal.Cave, 12, null, null, 600, 600,
            "An expedition went down into {place}, {way}, and never came back. Fight your way in, slay twelve of the creatures there, and look for any sign of them.",
            "Their journal... so they reached the deep ice before the end. Thank you for bringing them home, in a way. Please, take this.", Town: "Frostmere",
            Found: "Beside the frozen remains of a camp, you find the lost expedition's journal."),
        new("i_yeti", 2, false, "A Yeti's Bounty", QuestGoal.Wilds, 3, new[] { "yeti" }, null, 450, 450,
            "The furriers of Frostmere pay well for yeti hide, and the yetis have been getting bold. Hunt three of them in the snows of the Isles.",
            "Three yeti hides! The furriers will be busy all winter. Here's your bounty.", Town: "Frostmere"),
        // ---------------------------------------------------------------- the Shattered Isles: Emberwatch
        new("i_dig", 2, false, "Too Hot to Dig", QuestGoal.Dungeon, 8, new[] { "lavahound", "ashimp" }, null, 600, 600,
            "The lava hounds and ash imps in {place} chased every miner out. Slay eight of them, and we can start digging again. The halls lie {way}.",
            "Eight of them! The picks are ringing in the halls again. Here, from the miners.", Town: "Emberwatch", At: "the Obsidian Halls"),
        new("i_queen", 2, false, "The Cinder Queen", QuestGoal.Boss, 0, null, "cinderqueen", 800, 700,
            "As long as the Cinder Queen lives, the deep halls belong to her. She nests at the bottom of {place}, {way}. Put out her fire for good.",
            "The Cinder Queen is gone! Emberwatch will never forget it. Take this, with all our thanks.", Town: "Emberwatch", At: "the Obsidian Halls"),
    };

    // ------------------------------------------------------------------ state

    bool QuestTaken(SideQuest q) => flags.Contains("quest:" + q.Id);
    /// <summary>Tasks in the old lands still undone (the Shattered Isles' tasks don't count towards the Ogre King).</summary>
    int TasksLeft => SideQuests.Count(q => q.Continent < 2 && !QuestPaid(q));
    static int OldLandTasks => SideQuests.Count(q => q.Continent < 2);
    /// <summary>Every side quest of the old lands is paid for: only then do you learn where the Ogre King hides, and can go in after him.</summary>
    bool AllTasksDone => TasksLeft == 0;
    bool QuestPaid(SideQuest q) => flags.Contains("questdone:" + q.Id);

    int QuestCount(SideQuest q)
    {
        string prefix = $"qk:{q.Id}=";
        foreach (var f in flags)
            if (f.StartsWith(prefix) && int.TryParse(f.AsSpan(prefix.Length), out int n)) return n;
        return 0;
    }

    void SetQuestCount(SideQuest q, int n)
    {
        flags.RemoveWhere(f => f.StartsWith($"qk:{q.Id}="));
        flags.Add($"qk:{q.Id}={n}");
    }

    /// <summary>Done and waiting for its reward.</summary>
    bool QuestReady(SideQuest q) => QuestTaken(q) && !QuestPaid(q) && q.Goal switch
    {
        QuestGoal.Boss => flags.Contains("slain:" + q.Boss),
        QuestGoal.Letter => false,   // the innkeeper pays as soon as you hand it over
        _ => QuestCount(q) >= q.Need,
    };

    /// <summary>Where the quest sends you.</summary>
    Place QuestPlace(SideQuest q) => q.At != null ? world.Places.First(p => p.Name == q.At)
        : q.Boss == "oldgnasher" ? GnasherReach   // a stretch of shore, not a place (GameGnasher.cs)
        : q.Goal switch
    {
        QuestGoal.Cave => world.Places.First(p => p.Continent == q.Continent && p.Kind == PlaceKind.Cave),
        QuestGoal.Dungeon => world.Places.First(p => p.Continent == q.Continent && p.Kind == PlaceKind.Dungeon),
        QuestGoal.Boss => world.Places.First(p => p.Continent == q.Continent && p.Kind == PlaceKind.Cave),
        QuestGoal.Letter => world.Places.First(p => p.Continent == q.Continent && p.IsPort),
        _ => QuestTown(q),
    };

    Place QuestTown(SideQuest q) => q.Town != null ? world.Places.First(p => p.Name == q.Town)
        : world.Places.First(p => p.Continent == q.Continent && p.Kind == PlaceKind.Town && p.IsPort == q.AtPort);

    /// <summary>The quest this townsperson gives, if any.</summary>
    SideQuest? QuestOf(Npc n)
    {
        if (n.Role != NpcRole.Villager || n.Town == null || map.Key != n.Town.Key) return null;   // townsfolk in the street, not in their houses
        int index = 0;
        foreach (var v in map.Npcs)
        {
            if (v.Role != NpcRole.Villager) continue;
            if (v == n) break;
            index++;
        }
        return SideQuests.Where(q => QuestTown(q) == n.Town).ElementAtOrDefault(index);
    }

    /// <summary>Has something to say about their quest: one to offer, or a reward to hand over.</summary>
    bool QuestWaiting(Npc n) => QuestOf(n) is { } q && (!QuestTaken(q) || QuestReady(q));

    string QuestText(SideQuest q, string text)
    {
        var place = QuestPlace(q);
        var town = QuestTown(q);
        string way = place == town ? "close by" : $"{Compass(place.X - town.X, place.Z - town.Z)} of here, {HowFar(place, town)}";
        return text.Replace("{place}", place.Name).Replace("{way}", way);
    }

    string QuestGiver(SideQuest q)
    {
        string prefix = $"qby:{q.Id}=";
        return flags.FirstOrDefault(f => f.StartsWith(prefix))?[prefix.Length..] ?? "the one who asked";
    }

    /// <summary>A few words on how far along it is.</summary>
    string QuestProgress(SideQuest q)
    {
        if (QuestReady(q)) return $"done! Return to {QuestGiver(q)} in {QuestTown(q).Name} for your reward.";
        return q.Goal switch
        {
            QuestGoal.Boss when q.Boss == "oldgnasher" => $"slay Old Gnasher, in the sea off {QuestPlace(q).Name} on {WorldGen.IsleName(WorldGen.Saltspray)}.",
            QuestGoal.Boss => $"slay the {Bestiary.Defs[q.Boss!].Name} in {QuestPlace(q).Name}.",
            QuestGoal.Letter => $"take {QuestGiver(q)}'s {q.Parcel} to the innkeeper at {QuestPlace(q).Name}.",
            QuestGoal.Wilds when q.Species == null => $"slay creatures in the wilds ({QuestCount(q)}/{q.Need}).",
            QuestGoal.Wilds => $"slay {Listing(q.Species.Select(s => Plural(Bestiary.Defs[s].Name)))} in the wilds ({QuestCount(q)}/{q.Need}).",
            _ => $"slay {(q.Species == null ? "creatures" : Listing(q.Species.Select(s => Plural(Bestiary.Defs[s].Name))))} in {QuestPlace(q).Name} ({QuestCount(q)}/{q.Need}).",
        };
    }

    /// <summary>"ice wolf" to "ice wolves", "yeti" to "yetis".</summary>
    static string Plural(string name) => name.EndsWith("wolf") ? name[..^1] + "ves" : name + "s";

    /// <summary>"a, b and c".</summary>
    static string Listing(IEnumerable<string> items)
    {
        var l = items.ToList();
        return l.Count <= 1 ? string.Concat(l) : string.Join(", ", l.Take(l.Count - 1)) + " and " + l[^1];
    }

    /// <summary>Lines for the character sheet: every quest you've taken and not yet been paid for.</summary>
    IEnumerable<string> QuestSheetLines() =>
        SideQuests.Where(q => QuestTaken(q) && !QuestPaid(q)).Select(q => $"Task, {q.Title}: {QuestProgress(q)}");

    // ------------------------------------------------------------------ talking

    /// <summary>A quest giver: offers the task, reminds you of it, or pays you. False = nothing to do with quests, just chat.</summary>
    bool QuestDialog(Npc npc)
    {
        if (QuestOf(npc) is not { } q || QuestPaid(q)) return false;
        var d = new Dialog { Title = $"{npc.Name}: {q.Title}" };
        if (!QuestTaken(q))
        {
            d.Lines.Add($"\"{QuestText(q, q.Pitch)}\"");
            d.Lines.Add(q.Goal == QuestGoal.Letter
                ? $"Reward: {q.Gold} gold and {q.Xp} experience, paid on delivery."
                : $"Reward: {q.Gold} gold and {q.Xp} experience.");
            d.Options.Add(("I'll do it", () => TakeQuest(q, npc)));
            d.Options.Add(("Not now", null));
            d.Options.Add(("Any news?", () => dialog = new Dialog { Title = npc.Name, Lines = { $"\"{VillagerLine(npc)}\"" }, Options = { ("Goodbye", null) } }));
        }
        else if (QuestReady(q))
        {
            d.Lines.Add($"\"{q.Thanks}\"");
            d.Lines.Add($"You receive {q.Gold} gold and {q.Xp} experience.");
            d.Options.Add(("Thank you", null));
            PayQuest(q);
            if (KingRevealLine() is { } news) d.Lines.Add(news);
        }
        else
        {
            d.Lines.Add(q.Goal == QuestGoal.Letter
                ? $"\"Have you taken my {q.Parcel} to {QuestPlace(q).Name} yet? The innkeeper there is waiting for it.\""
                : $"\"How goes it? I'm counting on you.\"");
            d.Lines.Add($"Your task: {QuestProgress(q)}");
            d.Options.Add(("I'm on it", null));
            d.Options.Add(("Any news?", () => dialog = new Dialog { Title = npc.Name, Lines = { $"\"{VillagerLine(npc)}\"" }, Options = { ("Goodbye", null) } }));
        }
        dialog = d;
        return true;
    }

    void TakeQuest(SideQuest q, Npc npc)
    {
        flags.Add("quest:" + q.Id);
        flags.Add($"qby:{q.Id}={npc.Name}");
        var place = QuestPlace(q);
        if (place != map.Place && flags.Add("told:" + place.Key))
            Log($"{place.Name} is marked on your map (M).", GoldC);
        Log(q.Goal == QuestGoal.Letter ? $"New task: {q.Title}. You carry {npc.Name}'s {q.Parcel}." : $"New task: {q.Title}. Press I to see your tasks.", GoldC);
        Sfx.Play(Snd.Pickup, 0.8f, 0f);
        if (q.Goal == QuestGoal.Boss && QuestReady(q))
            Log($"You've already slain the {Bestiary.Defs[q.Boss!].Name}! Tell {npc.Name}.", GoldC);
    }

    void PayQuest(SideQuest q)
    {
        flags.Add("questdone:" + q.Id);
        flags.RemoveWhere(f => f.StartsWith($"qk:{q.Id}="));
        gold += q.Gold;
        Sfx.Play(Snd.Coin);
        Log($"Task complete: {q.Title}. +{q.Gold} gold, +{q.Xp} xp.", GoldC);
        GainXp(q.Xp);
    }

    /// <summary>An innkeeper at a port takes the letter you carry and pays you. True if a letter was delivered (the dialog is set).</summary>
    bool DeliverLetter(Npc innkeeper)
    {
        var town = map.Place;
        if (town == null) return false;
        var q = SideQuests.FirstOrDefault(q => q.Goal == QuestGoal.Letter && QuestPlace(q) == town && QuestTaken(q) && !QuestPaid(q));
        if (q == null) return false;
        string from = QuestGiver(q);
        PayQuest(q);
        dialog = new Dialog
        {
            Title = q.Title,
            Lines =
            {
                $"You hand the innkeeper the {q.Parcel} from {from}.",
                q.Thanks != "" ? $"Innkeeper: \"{q.Thanks}\""
                : q.Continent == 0
                    ? $"Innkeeper: \"Word from my old friend at last! Here, for your trouble.\""
                    : $"Innkeeper: \"Ogres massing... I'll see the harbour hears of it tonight. You've done us a real service.\"",
                $"You receive {q.Gold} gold and {q.Xp} experience.",
            },
            Options = { ("Continue", InnDialog) },
        };
        if (KingRevealLine() is { } news) dialog.Lines.Add(news);
        return true;
    }

    /// <summary>Right after the last task is paid for: where the Ogre King hides, marked on your map. Null otherwise.</summary>
    string? KingRevealLine()
    {
        if (!AllTasksDone || flags.Contains("slain:ogreking")) return null;
        var falls = world.Places.First(p => p.IsFinal);
        if (!flags.Add("told:" + falls.Key)) return null;   // already told
        Sfx.Play(Snd.LevelUp, 0.8f, 0f);
        Log($"Every task is done! The Ogre King waits beneath {falls.Name}, now marked on your map.", GoldC);
        return $"\"You've helped every town in both lands, so you should hear this: the Ogre King hides in the caverns beneath {falls.Name}. The great stones that sealed them have been rolled away. Go, and end him.\"";
    }

    /// <summary>Walking up to Ogre Falls before every task is done: the way in is sealed.</summary>
    void SealedFalls(Place falls)
    {
        dialog = new Dialog
        {
            Title = falls.Name,
            Lines =
            {
                "Great stones seal the way into the caverns. You can hear the ogres moving somewhere far below.",
                $"Only those who have helped every town in both lands will be shown the way in. {(TasksLeft == 1 ? "One task is" : $"{TasksLeft} tasks are")} still undone: look for the gold ! over a townsperson's head.",
            },
            Options = { ("Leave", null) },
        };
    }

    // ------------------------------------------------------------------ slaying

    /// <summary>Called when any foe dies (host or single player): counts it for every quest it fits.</summary>
    void QuestKill(Enemy e)
    {
        if (IsGuest) return;   // the host counts, and the flags reach the guest in the next snapshot
        foreach (var q in SideQuests)
        {
            if (!QuestTaken(q) || QuestPaid(q)) continue;
            if (q.Goal == QuestGoal.Boss)
            {
                if (e.Def.Key == q.Boss) Log($"Task done: {q.Title}. Return to {QuestGiver(q)} in {QuestTown(q).Name}.", GoldC);
                continue;
            }
            if (q.Goal == QuestGoal.Letter || QuestCount(q) >= q.Need || e.Has(Trait.Boss)) continue;
            bool fits = q.Goal == QuestGoal.Wilds
                ? map == world && WorldGen.ContinentOf(e.X) == q.Continent
                : map.Place == QuestPlace(q);
            if (!fits || (q.Species != null && !q.Species.Contains(e.Def.Key))) continue;
            int n = QuestCount(q) + 1;
            SetQuestCount(q, n);
            if (n >= q.Need && q.Found != null) Log(q.Found, GoldC);
            if (n >= q.Need) { Log($"Task done: {q.Title}. Return to {QuestGiver(q)} in {QuestTown(q).Name}.", GoldC); Sfx.Play(Snd.Pickup, 0.8f, 0f); }
            else Log($"{q.Title}: {n}/{q.Need}", Gray);
        }
    }

    // ------------------------------------------------------------------ the marks over their heads

    /// <summary>A gold "!" over anyone with a task to offer, a "?" over anyone waiting to pay you.</summary>
    void DrawQuestMarks()
    {
        if (map.Place?.Kind != PlaceKind.Town) return;
        foreach (var n in map.Npcs)
        {
            if (QuestOf(n) is not { } q || QuestPaid(q)) continue;
            bool ready = QuestReady(q);
            bool underway = QuestTaken(q) && !ready;   // taken but not finished: a silver "?"
            var at = Vector2.Lerp(n.From, n.To, Ease(npcAnim));
            if (Vector2.Distance(at, Me) > 16) continue;
            if (!OnScreen(new Vector3(at.X, 1.12f + MathF.Sin(time * 3f) * 0.04f, at.Y), out var s)) continue;
            float dist = Vector3.Distance(new Vector3(at.X, 1f, at.Y), camPos);
            int size = (int)Math.Clamp(260f / MathF.Max(dist, 0.5f), 28f, 64f);
            string mark = ready || underway ? "?" : "!";
            TextCentered(mark, (int)s.X + 2, (int)s.Y - size + 2, size, C(0, 0, 0, 160));
            TextCentered(mark, (int)s.X, (int)s.Y - size, size, underway ? C(200, 210, 224) : ready ? C(140, 230, 120) : GoldC);
        }
    }
}

partial class Game
{
    /// <summary>
    /// Testing aid (--questtest): in every town, finds each quest giver, takes their task, slays the right foes
    /// (and a few wrong ones), delivers the letters, and collects every reward, printing what happens.
    /// </summary>
    void StartQuestTest()
    {
        echoLog = true;
        Sfx.SetMode(2);   // silent, and not saved
        StartNewGame(PartyClass.Warrior, 11);
        dialog = null;
        int problems = 0;
        void Fail(string why) { problems++; Console.WriteLine("  PROBLEM: " + why); }
        string Say() => dialog == null ? "(no dialog)" : dialog.Title + " | " + string.Join(" | ", dialog.Lines) + " || " + string.Join(" / ", dialog.Options.Select(o => o.Label));
        void Choose(string label) { var o = dialog!.Options.First(o => o.Label == label); dialog = null; o.Act?.Invoke(); }
        void Slay(GameMap where, string key, int count, int x = -1)
        {
            map = where;
            for (int i = 0; i < count; i++)
            {
                var e = Bestiary.Make(Bestiary.Defs[key], x >= 0 ? x : where.W / 4 + 3, where.H / 2, 0);
                where.Enemies.Add(e);
                Kill(e);
            }
        }

        var falls = world.Places.First(p => p.IsFinal);
        void Guides(string when)
        {
            Console.WriteLine($"--- {when}: {QuestLine()}");
            foreach (var t in world.Places.Where(p => p.Kind == PlaceKind.Town))
            {
                var tm = GetMap(t.Key); map = tm;
                var v = tm.Npcs.First(n => n.Role == NpcRole.Villager);
                v.LineIndex = 0;
                Console.WriteLine($"  {t.Name} ({v.Name}): {GuideLine(v)}");
            }
        }
        void TryFalls(bool shouldOpen)
        {
            map = world; dialog = null;
            EnterPlace(falls);
            bool opened = map != world;
            Console.WriteLine($"  at {falls.Name}: {(opened ? "went in, to " + map.Name : Say())}");
            if (opened != shouldOpen) Fail(shouldOpen ? "Ogre Falls stayed shut" : "got into Ogre Falls too early");
            map = world; dialog = null;
        }
        flags.Add("seal");
        Guides("with the seal, no tasks done");
        TryFalls(false);
        if (flags.Contains("told:" + falls.Key)) Fail("Ogre Falls marked on the map too early");

        foreach (var q in SideQuests)
        {
            var townPlace = QuestTown(q);
            var town = GetMap(townPlace.Key);
            map = town;
            var giver = town.Npcs.FirstOrDefault(n => QuestOf(n) == q);
            Console.WriteLine($"=== {q.Id} in {townPlace.Name}: giver {giver?.Name ?? "NONE"}");
            if (giver == null) { Fail("nobody gives this quest"); continue; }
            if (town.Npcs.Count(n => QuestOf(n) == q) != 1) Fail("more than one giver");
            if (!QuestWaiting(giver)) Fail("no ! over the giver");
            Interact(giver);
            Console.WriteLine("  offer: " + Say());
            Choose("I'll do it");
            if (!QuestTaken(q)) Fail("not taken");
            Interact(giver);
            Console.WriteLine("  again: " + Say());
            dialog = null;
            int goldBefore = gold;

            var place = QuestPlace(q);
            switch (q.Goal)
            {
                case QuestGoal.Wilds:
                    string beast = q.Species?[0] ?? "wolf";
                    int here = q.Continent switch { 0 => WorldGen.MainW / 4, 1 => WorldGen.MainW * 3 / 4, _ => WorldGen.MainW + 10 },
                        there = q.Continent == 0 ? WorldGen.MainW * 3 / 4 : WorldGen.MainW / 4;
                    Slay(GetMap($"{town.Key}/b0") ?? town, beast, 3);   // indoors: doesn't count
                    if (QuestCount(q) != 0) Fail("a foe in a house counted");
                    if (q.Species != null) { Slay(world, "wolf", 3, here); if (QuestCount(q) != 0) Fail("the wrong kind of foe counted"); }
                    Slay(world, beast, q.Need - 1, here);
                    Slay(world, beast, 2, there);   // the other continent: doesn't count
                    if (QuestReady(q)) Fail("ready too soon");
                    Slay(world, beast, 1, here);
                    break;
                case QuestGoal.Cave or QuestGoal.Dungeon:
                    var floor = GetMap($"{place.Key}/L1");
                    string right = q.Species?[0] ?? "bat", wrong = q.Species == null ? "rat" : "bat";
                    if (q.Species != null) { Slay(floor, wrong, 3); if (QuestCount(q) != 0) Fail("the wrong kind of foe counted"); }
                    Slay(world, right, 2, q.Continent switch { 0 => WorldGen.MainW / 4, 1 => WorldGen.MainW * 3 / 4, _ => WorldGen.MainW + 10 });   // outside: doesn't count
                    if (QuestCount(q) != 0) Fail("a foe outside counted");
                    Slay(floor, right, q.Need);
                    break;
                case QuestGoal.Boss when q.Boss == "oldgnasher":
                    Slay(world, q.Boss, 1, place.X);   // out at sea, off Gnasher's Reach
                    dialog = null;
                    break;
                case QuestGoal.Boss:
                    Slay(GetMap($"{place.Key}/L{place.Levels}"), q.Boss!, 1);
                    dialog = null;
                    break;
                case QuestGoal.Letter:
                    var port = GetMap(place.Key);
                    map = port;
                    var inn = GetMap($"{port.Key}/b{port.Buildings.First(b => b.Kind == BuildingKind.Inn).Index}");
                    map = inn;
                    var keeper = inn.Npcs.First(n => n.Role == NpcRole.Innkeeper);
                    Interact(keeper);
                    Console.WriteLine("  deliver: " + Say());
                    if (!QuestPaid(q)) Fail("letter not delivered");
                    Choose("Continue");
                    if (dialog?.Title != inn.Name && dialog?.Lines.FirstOrDefault()?.StartsWith("Innkeeper") != true) Fail("the inn dialog didn't follow");
                    dialog = null;
                    break;
            }
            Console.WriteLine($"  progress: {QuestProgress(q)}");
            if (q.Goal != QuestGoal.Letter)
            {
                if (!QuestReady(q)) Fail("not ready after the work was done");
                map = town;
                if (!QuestWaiting(giver)) Fail("no ? over the giver");
                Console.WriteLine("  sheet: " + string.Join(" / ", QuestSheetLines()));
                Interact(giver);
                Console.WriteLine("  reward: " + Say());
                dialog = null;
            }
            if (!QuestPaid(q)) Fail("not paid");
            if (gold - goldBefore < q.Gold) Fail($"gold went up by {gold - goldBefore}, expected {q.Gold}");
            map = town;
            Interact(giver);
            Console.WriteLine("  after: " + Say());
            if (QuestWaiting(giver)) Fail("still marked after being paid");
            dialog = null;
            var lastOld = SideQuests.Last(o => o.Continent < 2);
            if (SideQuests.TakeWhile(o => o != lastOld).Contains(q) && flags.Contains("told:" + falls.Key)) Fail("Ogre Falls revealed before the last task");
            if (q.Continent == 2 && !AllTasksDone) Fail("the old lands' tasks aren't all done by the Isles' tasks");
            if (q == SideQuests[4]) { Guides("the west's tasks done"); TryFalls(false); }
        }
        if (!flags.Contains("told:" + falls.Key)) Fail("Ogre Falls not marked after the last task");
        Guides("every task done");
        TryFalls(true);
        Console.WriteLine($"Sheet: {string.Join(" / ", QuestSheetLines().DefaultIfEmpty("(no open tasks)"))}");
        Console.WriteLine(problems == 0 ? "QUESTTEST OK" : $"QUESTTEST FAILED: {problems} problems");
        Environment.Exit(problems == 0 ? 0 : 1);
    }
}

partial class Game
{
    /// <summary>
    /// Testing aid (--questsnap picture.png): stands you in the home town a few steps from its quest givers, one of
    /// whom is waiting to pay you, and saves three pictures (picture-1.png...) so the "!" and "?" marks can be checked.
    /// </summary>
    void StartQuestSnap(string outPath)
    {
        Sfx.SetMode(2);   // silent, and not saved
        StartShowcase(outPath);
        party.Clear();
        var home = world.Places.First(p => p.IsHome);
        var town = GetMap(home.Key);
        map = town;
        var givers = town.Npcs.Where(n => QuestOf(n) != null).ToList();
        foreach (var n in town.Npcs) n.Wanders = false;
        var ready = QuestOf(givers[1])!;
        flags.Add("quest:" + ready.Id); flags.Add($"qby:{ready.Id}={givers[1].Name}"); SetQuestCount(ready, ready.Need);
        // Stand back from the first giver, on a free square, looking at them.
        var g = givers[0];
        for (int r = 4; r <= 7; r++)
            foreach (int d in new[] { 0, 1, 2, 3 })
            {
                int x = g.X + Dirs.DX[d] * r, z = g.Z + Dirs.DZ[d] * r;
                if (!town.Walkable(x, z)) continue;
                EnterMap(town, x, z, 0);
                yaw = yawTarget = MathF.Atan2(g.X - x, -(g.Z - z)) * 180f / MathF.PI;
                dialog = null;
                Console.WriteLine($"questsnap: in {home.Name} at {x},{z}, looking at {g.Name}; {givers[1].Name} is waiting to pay");
                return;
            }
    }
}
