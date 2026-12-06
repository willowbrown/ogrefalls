// Ported from the raylib version (OgreFalls/BossBrain.cs): what each boss says. Pure game logic: no engine code.
using System;

namespace OgreFalls
{
    /// <summary>What a boss says. ClassLines are in PartyClass order: warrior, archer, cleric, mage.</summary>
    record BossScript(string[] Spiel, string[] ClassLines, string Furious, string Desperate, string Gloat,
        (string Boss, string Line)[] Deeds, string Minion, int Minions);

    static class BossScripts
    {
        public static BossScript? Script(string key) => key switch
        {
            "spiderqueen" => new(
                new[]
                {
                    "Another fly has wandered into my web.",
                    "My children are hungry, little morsel, and you will feed them well.",
                    "I will wrap you in silk, and drink you slowly, while you still squirm.",
                },
                new[]
                {
                    "All that metal. You will rattle so nicely in my web.",
                    "Your little arrows tickle, archer.",
                    "Pray all you like, priest. No god hears inside my web.",
                    "A spark of fire? My silk will smother it.",
                },
                "Struggle all you like. The web only tightens.",
                "Children! Come to your mother! Feast!",
                "Hush now. Mother is going to eat.",
                new (string, string)[] { ("banditlord", "You killed the Bandit Lord? Then you will be a meal worth savouring.") },
                "spider", 3),
            "banditlord" => new(
                new[]
                {
                    "Well, well. A hero, come for the Captain's Seal?",
                    "Every fool who walked through that door is buried under this keep.",
                    "I'll take your gold, your boots, and your head. In that order.",
                },
                new[]
                {
                    "A sword-swinger. I've buried better.",
                    "Keep your distance, archer. It won't save you.",
                    "Your god won't stop my blade, priest.",
                    "A spell-flinger. You'll die mid-sentence.",
                },
                "Lucky blows. And your luck just ran out.",
                "To me, lads! Cut them to ribbons!",
                "Strip the body. Boots first.",
                new (string, string)[] { ("spiderqueen", "So you're the fool who squashed the Spider Queen. Brave. Stupid, but brave.") },
                "bandit", 2),
            "wraithlord" => new(
                new[]
                {
                    "The living. How warm you are.",
                    "I was a king when your ancestors were dust.",
                    "I will tear the breath from your chest, and you will serve me in the dark, forever.",
                },
                new[]
                {
                    "Steel cannot cut what is already dead.",
                    "Arrows pass through shadow, little hunter.",
                    "Your prayers wither in my presence, priest.",
                    "Your fire flickers, mage. Mine is the cold that never ends.",
                },
                "Pain means nothing to the dead. Soon, you will learn that too.",
                "Rise, my servants! Drag them into the dark!",
                "Rise now. You serve me.",
                new (string, string)[] { ("banditlord", "You carry the Bandit Lord's seal. His blood is still on your hands.") },
                "skeleton", 3),
            "ogreking" => new(
                new[]
                {
                    "Tiny thing come to Ogre King's hall?",
                    "Ogre King crush your little bones, and grind you into bread.",
                    "Then Ogre King eat you for supper!",
                },
                new[]
                {
                    "Tiny metal man! Ogre King crack you open like nut!",
                    "Pointy sticks! Ogre King pick teeth with them!",
                    "Little priest pray? Ogre King not listen!",
                    "Fire man! Ogre King not afraid of little sparks!",
                },
                "You make Ogre King angry! Now Ogre King smash harder!",
                "Ogres! Come help Ogre King smash!",
                "Ha! Ogre King eat good tonight!",
                new (string, string)[] { ("wraithlord", "You kill Wraith Lord? Ogre King not scared. Ogre King much bigger.") },
                "ogre", 2),
            "hrimfang" => new(
                new[]
                {
                    "So. The little hero who killed the Ogre King comes knocking at my door.",
                    "The Witch warned me you would come. She did not say you would be so small.",
                    "I am Hrimfang, Jarl of Rimeholm. These caverns will be your tomb, and the ice will keep you forever.",
                },
                new[]
                {
                    "Your armour will freeze to your skin, warrior.",
                    "Shoot, archer. Ice does not bleed.",
                    "Pray to your warm gods, priest. They do not come this far north.",
                    "Fire? Here? Your little flames will die in my cold, mage.",
                },
                "You draw the blood of a Jarl! Now feel the winter!",
                "Wolves of Rimeholm! To me! Tear them apart!",
                "Another statue for my hall.",
                new (string, string)[] { ("ogreking", "The Ogre King was a fool and a glutton. I am neither.") },
                "icewolf", 3),
            "cinderqueen" => new(
                new[]
                {
                    "Sssso. Something soft and cool has crawled into my halls.",
                    "The Witch gave me her key to keep. Come and take it, if you can bear the heat.",
                    "I am the Cinder Queen. Every stone of these halls was poured molten, and I will pour you with them.",
                },
                new[]
                {
                    "Iron armour, warrior? Iron melts.",
                    "Your arrows will burn before they reach me, archer.",
                    "Pray, priest. The smoke will carry it nowhere.",
                    "A mage who plays with fire, in my house? How sweet.",
                },
                "You burn me? Me? Then let it all burn!",
                "My children! Come out of the fire and feed!",
                "Ash. Everything ends as ash.",
                new (string, string)[]
                {
                    ("ogreking", "The Ogre King was a brute. The Witch only kept him for his strength."),
                    ("hrimfang", "You killed my brother Jarl in his ice. Hrimfang always thought the cold would save him. Fire is not so forgiving."),
                },
                "salamander", 3),
            "morvanna" => new(
                new[]
                {
                    "So. The little hero from the mainland, with my three keys in their pocket.",
                    "You killed my ogres, my Jarl, my Queen, even my poor old serpent. I suppose I should be flattered.",
                    "I am Morvanna. Beneath us sleeps the titan, and when he wakes, the Isles and both your lands will burn.",
                    "Kneel, and I may let you watch.",
                },
                new[]
                {
                    "Swords. Always swords. This forge made better blades before your grandmother was born, warrior.",
                    "Your arrows will melt in the air, archer.",
                    "Your gods have no temples here, priest. Only mine.",
                    "A mage! Come, let me show you what fire really is.",
                },
                "Enough! Crystals, burn! Carry me!",
                "Titan! Wake! WAKE, and crush them!",
                "Ash and cinders. Now, where was I? Ah, yes. The titan.",
                new (string, string)[] { ("ogreking", "That fat fool of a king was useful, for a while.") },
                "forgeguardian", 2),
            // Old Gnasher has no words (Wordless): his lines are what you see him do.
            "oldgnasher" => new(
                new[] { "The sea heaves, and a head as big as a boat rises from the waves, rows of teeth bared. Old Gnasher!" },
                new[] { "", "", "", "" },
                "Old Gnasher thrashes in fury, churning the sea white!",
                "Old Gnasher bellows, and sea serpents crawl out of the surf!",
                "Old Gnasher slides back under the waves, satisfied.",
                Array.Empty<(string, string)>(),
                "seaserpent", 3),
            _ => null,
        };
    }
}
