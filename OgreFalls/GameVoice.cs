using System.Numerics;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// Bosses speak out loud (what they say, and when, is in BossBrain.cs), and common foes shout battle cries.
/// The host decides when, and sends each line to their co-op friend so everyone hears it (Voice.cs does the talking).
/// </summary>
partial class Game
{
    readonly List<NetSpeech> pendingSpeech = new();
    void BossSay(Enemy e, string text)
    {
        Voice.Speak(text, e.Def.Key);
        if (IsHost && guestMate != null) pendingSpeech.Add(new NetSpeech { Who = e.Def.Key, Text = text, Volume = 1f, Important = true });
    }

    // ------------------------------------------------------------------ battle cries

    static readonly string[] BanditSpotted =
    {
        "Your money or your life!", "Fresh meat on the road, lads!", "Nobody passes without paying the toll!",
        "Empty your pockets, traveller!", "Cut them down!", "There's one! Get them!", "Nice boots. I'll have those.",
    };
    static readonly string[] BanditSwing = { "Hold still!", "Take that!", "Down you go!", "Ha! Too slow!", "Die already!" };
    static readonly string[] RaiderSpotted =
    {
        "For the Ember Witch!", "Burn their boats! Burn them all!", "A mainlander! The Witch wants this one!",
        "You're a long way from home, hero.", "The fire will have you!", "There! Cut them down!",
    };
    static readonly string[] RaiderSwing = { "For Morvanna!", "Burn!", "Kneel!", "The Witch sees you!", "Fall!" };
    static readonly string[] OrcSpotted =
    {
        "For the horde!", "Blood and glory!", "Smash the little one!", "Rip them apart!", "Kill! Kill! Kill!",
        "Your skull will hang from my belt!", "Fresh meat! Ha ha!",
    };
    static readonly string[] OrcSwing = { "Crush!", "Bleed, weakling!", "Ha! You break easy!", "Die!", "Orc strong!" };

    static readonly string[] GoblinSpotted =
    {
        "Shiny! It has shinies!", "Stab it! Stab it!", "Ours! It's all ours!", "Hee hee! Fresh meat!",
        "Get it before the others do!", "Poke its eyes out!", "Intruder! Intruder!",
    };
    static readonly string[] GoblinSwing = { "Stabby stab!", "Hee hee!", "Gotcha!", "Squeal for me!", "Mine!" };
    static readonly string[] OgreSpotted =
    {
        "Ogre smell man flesh!", "Ogre hungry!", "Little thing make good snack!", "Ogre squash you flat!",
        "Food walk in by itself!", "Ogre break you in half!", "Ha! Dinner!",
    };
    static readonly string[] OgreSwing = { "Smash!", "Ogre crush!", "Squish!", "Stop wiggling!", "Ogre hit hard!" };
    static readonly string[] ShamanSpotted =
    {
        "The bones said you would come.", "Your spirit will feed the totem!", "Burn, little one, burn!",
        "The fire spirits hunger for you!", "I see your death in the smoke.",
    };
    static readonly string[] ShamanSwing = { "Burn!", "Feel the spirit's fire!", "Ashes to ashes!", "The flames take you!" };

    float lastCry = -99f;    /// <summary>
    /// Bandits, orcs, goblins and ogres shout when they spot you, and now and then as they swing. One shout at a time, never
    /// over a boss's speech, and quieter the further away they are. Shown above their heads too.
    /// </summary>
    void BattleCry(Enemy e, bool spotted)
    {
        var (seen, swing) = e.Def.Key switch
        {
            "bandit" => (BanditSpotted, BanditSwing),
            "raider" => (RaiderSpotted, RaiderSwing),
            "orc" => (OrcSpotted, OrcSwing),
            "goblin" or "hobgoblin" => (GoblinSpotted, GoblinSwing),
            "ogre" or "brute" => (OgreSpotted, OgreSwing),
            "shaman" => (ShamanSpotted, ShamanSwing),
            _ => ((string[]?)null, (string[]?)null),
        };
        if (seen == null || swing == null) return;
        if (time - lastCry < (spotted ? 2.5f : 5f)) return;       // a pack shouts one at a time
        if (!spotted && rng.NextDouble() > 0.2) return;           // most swings are just a grunt
        if (spotted && rng.NextDouble() > 0.75) return;
        if (Voice.BossTalking) return;
        lastCry = time;

        var lines = spotted ? seen : swing;
        string text = lines[rng.Next(lines.Length)];
        float d = Vector2.Distance(e.To, Me);
        float vol = Math.Clamp(1.1f - d / 14f, 0.35f, 1f);
        // Each foe keeps its own voice (the co-op id when hosting, otherwise just which foe it is).
        int id = e.NetId != 0 ? e.NetId : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(e);
        string who = $"{e.Def.Key}#{id}";
        Voice.Speak(text, who, vol, important: false);
        if (IsHost && guestMate != null) pendingSpeech.Add(new NetSpeech { Who = who, Text = text, Volume = vol, Important = false });
        AddFloat(new Vector3(e.To.X, e.Def.Size * 0.9f + 0.25f, e.To.Y), text, C(255, 200, 120));
    }
}

/// <summary>
/// Townsfolk speak out loud too: villagers, quest givers, innkeepers, shopkeepers, priests, the ferryman and adventurers
/// for hire. Whatever they say in quotes in the dialog window is read out in their own voice, once per conversation, so
/// buying something doesn't repeat the greeting. Only you hear your own conversations (it isn't sent to a co-op friend).
/// </summary>
partial class Game
{
    Npc? talkingTo, lastTalker;
    float lastTalkEnd = -99f;
    Dialog? heardDialog;
    readonly HashSet<string> saidThisTalk = new();

    static readonly HashSet<string> WomensNames = new()
    {
        "Ada", "Della", "Greta", "Jessa",                                                  // villagers
        "Sela", "Mira", "Kaye", "Ysolde", "Wren", "Isa", "Elowen", "Nessa",               // adventurers
        "Kira Stormblade", "Sigrun Frostbow", "Ashara Flamecaller",                       // islanders (Party.cs)
    };

    /// <summary>Starts a conversation with <paramref name="npc"/> (just before their dialog opens).</summary>
    void StartTalk(Npc npc)
    {
        // Coming straight back to the same person (a co-op shop refreshing after a purchase) carries on the same talk.
        if (npc != lastTalker || time - lastTalkEnd > 3f) saidThisTalk.Clear();
        talkingTo = lastTalker = npc;
        heardDialog = null;
    }

    /// <summary>Once a frame: speak any new words in the open dialog; forget the conversation once it closes.</summary>
    void UpdateTownTalk()
    {
        if (dialog == null)
        {
            if (talkingTo != null) lastTalkEnd = time;
            talkingTo = null; heardDialog = null;
            return;
        }
        if (talkingTo == null || dialog == heardDialog) return;
        heardDialog = dialog;
        var said = new List<string>();
        foreach (var line in dialog.Lines)
            foreach (var q in Quoted(line))
                if (saidThisTalk.Add(q)) said.Add(q);
        if (said.Count == 0) return;
        Voice.Speak(string.Join(" ", said), TownVoice(talkingTo), 1f, important: false);
    }

    /// <summary>The parts of a line between double quotes.</summary>
    static IEnumerable<string> Quoted(string line)
    {
        int at = 0;
        while (true)
        {
            int a = line.IndexOf('"', at);
            if (a < 0) yield break;
            int b = line.IndexOf('"', a + 1);
            if (b < 0) yield break;
            string s = line[(a + 1)..b].Trim();
            if (s.Length > 0) yield return s;
            at = b + 1;
        }
    }

    /// <summary>Which voice a townsperson has: their job, and a number that makes each person sound a bit different.</summary>
    static string TownVoice(Npc n)
    {
        int id = n.X * 31 + n.Z * 7;
        foreach (char ch in n.Name) id = id * 17 + ch;
        id = Math.Abs(id % 1000);
        string key = n.Role switch
        {
            NpcRole.Innkeeper => "innkeeper",
            NpcRole.Priest => "priest",
            NpcRole.Ferryman or NpcRole.Boatman => "ferryman",
            NpcRole.Captain => "captain",
            NpcRole.Shopkeeper => n.Sprite is "smith" or "wizard" ? n.Sprite : "shopkeeper",
            NpcRole.Recruit => WomensNames.Contains(n.Hire?.Name ?? "") ? "recruitf" : "recruit",
            _ => WomensNames.Contains(n.Name) ? "villagerf" : "villager",
        };
        return $"{key}#{id}";
    }
}

partial class Game
{
    Npc? guestTalkNpc;

    /// <summary>On a co-op guest's screen: the townsperson they just spoke to answers out loud.</summary>
    void SayToGuest(string text)
    {
        if (guestTalkNpc == null) return;
        string words = string.Join(" ", Quoted(text));
        if (words.Length > 0) Voice.Speak(words, TownVoice(guestTalkNpc), 1f, important: false);
        guestTalkNpc = null;
    }
}

partial class Game
{
    /// <summary>Testing aid (--voicetest): talks to every kind of townsperson and checks they speak, then that the voices are made.</summary>
    void StartVoiceTest()
    {
        echoLog = true;
        Sfx.SetMode(2);   // silent, and not saved
        StartNewGame(PartyClass.Warrior, 11);
        dialog = null;
        int problems = 0, spoken = 0;
        var seen = new HashSet<string>();
        void Fail(string why) { problems++; Console.WriteLine("  PROBLEM: " + why); }
        var all = new List<List<GameMap>> { new() { world } };   // the ferrymen wait on the world map
        foreach (var town in world.Places.Where(p => p.Kind == PlaceKind.Town))
        {
            var outside = GetMap(town.Key);
            var maps = new List<GameMap> { outside };
            for (int b = 0; b < outside.Buildings.Count; b++) maps.Add(GetMap($"{town.Key}/b{b}"));
            all.Add(maps);
        }
        foreach (var maps in all)
        {
            foreach (var m in maps)
            {
                map = m;
                foreach (var n in m.Npcs)
                {
                    Voice.LastText = "";
                    dialog = null; UpdateTownTalk();
                    Interact(n);
                    UpdateTownTalk();
                    string key = TownVoice(n);
                    key = key[..key.IndexOf('#')];
                    if (dialog == null) { Fail($"{n.Name} in {m.Name} opened no dialog"); continue; }
                    if (Voice.LastText == "") { Fail($"{n.Name} ({n.Role}) in {m.Name} said nothing out loud: {string.Join(" | ", dialog.Lines)}"); continue; }
                    if (Voice.LastText.Contains('"')) Fail($"{n.Name} reads out a quote mark: {Voice.LastText}");
                    spoken++;
                    if (seen.Add(key)) Console.WriteLine($"  {key,-11} {n.Name} in {m.Name}: {Voice.LastText}");
                    // Clicking on in the same talk doesn't repeat what was already said.
                    var again = dialog; Voice.LastText = "";
                    dialog = new Dialog { Title = again.Title, Lines = new(again.Lines) };
                    UpdateTownTalk();
                    if (Voice.LastText != "") Fail($"{n.Name} repeated themselves: {Voice.LastText}");
                }
            }
        }
        dialog = null;
        Console.WriteLine($"{spoken} townsfolk spoke; voices: {string.Join(", ", seen)}");
        foreach (var k in new[] { "villager", "villagerf", "innkeeper", "shopkeeper", "smith", "wizard", "priest", "ferryman", "recruit" })
            if (!seen.Contains(k)) Fail($"nobody used the {k} voice");
        // Wait for the voices to really be made (Windows speech, on the background thread).
        var start = DateTime.Now;
        while (Voice.Made == 0 && !Voice.Broken && (DateTime.Now - start).TotalSeconds < 20) { Voice.Update(); Thread.Sleep(50); }
        if (Voice.Broken || Voice.Made == 0) Fail("Windows speech made no sound");
        Console.WriteLine(problems == 0 ? "VOICETEST OK" : $"VOICETEST: {problems} problems");
        Environment.Exit(problems == 0 ? 0 : 1);
    }
}
