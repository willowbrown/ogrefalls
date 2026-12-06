// Ported from the raylib version (OgreFalls/Quests.cs): every side quest. Pure game logic: no engine code.
using System;

namespace OgreFalls
{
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

    static class SideQuests
    {
        public static readonly SideQuest[] All =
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
    }
}
