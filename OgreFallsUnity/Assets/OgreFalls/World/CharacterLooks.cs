using System.Collections.Generic;
using UnityEngine;

namespace OgreFalls.World
{
    /// <summary>Something carried in one hand (a sword, staff or bow): itself a small model in Characters.</summary>
    sealed class HeldItem
    {
        public readonly string File, Bone;
        public readonly float Length, Grip;   // length as a share of the character's height; where the hand holds it (0 bottom, 1 top)
        public readonly Vector3 Turn;         // degrees about the hand bone's x, y and z
        public HeldItem(string file, string bone, float length, float grip, Vector3 turn) { File = file; Bone = bone; Length = length; Grip = grip; Turn = turn; }
    }

    /// <summary>How a person or creature looks: its model, size, tint, recoloured clothes and what it holds.</summary>
    sealed class Look
    {
        public readonly string File;
        public readonly float Height;                  // how tall it stands, as a share of the creature's size
        public readonly Color32? Tint;                 // multiplies every colour (a dark dire wolf, a white frost wolf)
        public readonly (string mat, Color32 col)[] Colours;   // replaces named materials' colours ("Shirt", "Skin")
        public readonly bool Long;                     // beasts longer than tall: sized by length rather than height
        public readonly HeldItem Held;
        public Look(string file, float height = 1f, Color32? Tint = null, (string, Color32)[] Colours = null, bool Long = false, HeldItem Held = null)
        {
            File = file; Height = height; this.Tint = Tint; this.Colours = Colours; this.Long = Long; this.Held = Held;
        }
    }

    /// <summary>
    /// Which model each person and creature uses, and how it is coloured and sized: the raylib game's table
    /// (CharacterModels.cs), unchanged. Keys are sprite keys (Npc.Sprite) and bestiary keys (EnemyDef.Key).
    /// The models are free CC0 models by Quaternius.
    /// </summary>
    static class CharacterLooks
    {
        static Color32 C(int r, int g, int b) => new Color32((byte)r, (byte)g, (byte)b, 255);
        static (string, Color32)[] Wear(params (string, Color32)[] c) => c;

        // Quaternius' adventurers hold with "Wrist", the townsfolk with "Palm", the rogue with "Fist". A hand bone points
        // down the arm towards the fingers, so an item turned (0, 0, 0) hangs from the hand (a lowered sword); turned
        // (180, 0, 0) it stands up out of the fist (a staff, an axe).
        static readonly Vector3 Hanging = new Vector3(0, 0, 0), Raised = new Vector3(180, 0, 0);
        static HeldItem Sword(string bone = "Wrist.R") => new HeldItem("sword", bone, 0.5f, 0.12f, Hanging);
        static HeldItem Staff(string bone = "Wrist.R") => new HeldItem("staff", bone, 1.05f, 0.4f, Raised);
        static HeldItem Bow(string bone = "Wrist.L") => new HeldItem("bow", bone, 0.6f, 0.5f, Hanging);
        static HeldItem Axe(string bone = "Palm.R") => new HeldItem("axe", bone, 0.42f, 0.55f, Raised);
        static HeldItem ShortSword(string bone = "Fist.R") => new HeldItem("short-sword", bone, 0.32f, 0.08f, Hanging);

        public static readonly Dictionary<string, Look> Table = new Dictionary<string, Look>
    {
        // People
        ["villager"] = new Look("man-shirt", 0.98f),
        ["villager2"] = new Look("woman", 0.95f),
        ["villager3"] = new Look("man", 0.98f, Colours: Wear(("Shirt", C(150, 80, 60)), ("Hair", C(190, 190, 190)), ("Skin", C(170, 120, 86)))),
        ["innkeeper"] = new Look("woman-in-dress", 0.95f, Colours: Wear(("Dress", C(150, 60, 50)))),
        ["shopkeeper"] = new Look("man-long-sleeves", 0.98f, Colours: Wear(("Shirt", C(60, 140, 140)), ("Hair", C(170, 70, 40)))),
        ["smith"] = new Look("man", 1.02f, Colours: Wear(("Shirt", C(110, 75, 45)), ("Pants", C(60, 50, 45)), ("Hair", C(30, 30, 30)), ("Skin", C(170, 120, 86))), Held: Axe()),
        ["wizard"] = new Look("adventurer-man", 1f, Colours: Wear(("Green", C(90, 60, 160)), ("LightGreen", C(70, 45, 130)), ("Hair", C(215, 215, 220)), ("Eyebrows", C(215, 215, 220))), Held: Staff()),
        ["priest"] = new Look("man-long-sleeves", 0.98f, Colours: Wear(("Shirt", C(240, 240, 235)), ("Pants", C(225, 225, 220)), ("Hair", C(120, 110, 100))), Held: Staff("Palm.R")),
        ["captain"] = new Look("casual-man", 1.04f, Colours: Wear(("White", C(30, 30, 45)), ("LightBlue", C(150, 30, 30)), ("Hair", C(70, 50, 35)))),
        ["ferryman"] = new Look("casual-man", 1f, Colours: Wear(("White", C(40, 60, 100)), ("LightBlue", C(80, 65, 50)), ("Hair", C(150, 150, 150)))),

        // You and your companions
        ["warrior"] = new Look("king", 1f, Held: Sword()),
        ["archer"] = new Look("adventurer-woman", 1f, Held: Bow()),
        ["cleric"] = new Look("woman-green-dress", 1f, Colours: Wear(("LimeGreen", C(240, 240, 230)), ("Red", C(210, 170, 60))), Held: Staff()),
        ["mage"] = new Look("adventurer-man", 1f, Colours: Wear(("Green", C(170, 45, 45)), ("LightGreen", C(120, 30, 30)), ("Hair", C(60, 35, 25))), Held: Staff()),

        // Humanoid foes
        ["bandit"] = new Look("rogue", 1f, Colours: Wear(("Shirt", C(120, 40, 40)), ("UnderShirt", C(60, 50, 45)), ("Pants", C(40, 35, 35)), ("Hair", C(30, 30, 30))), Held: ShortSword()),
        ["raider"] = new Look("rogue", 1.02f, Colours: Wear(("Shirt", C(160, 65, 20)), ("UnderShirt", C(40, 30, 30)), ("Pants", C(35, 30, 30)), ("Hair", C(25, 20, 20))), Held: Sword()),
        ["banditlord"] = new Look("king", 1.05f, Colours: Wear(("Blue", C(150, 25, 25)), ("Metal", C(70, 70, 75)), ("Metal_Dark", C(40, 40, 45)), ("Hair_White", C(25, 25, 25))), Held: Sword()),
        ["goblin"] = new Look("orc", 0.85f),
        ["hobgoblin"] = new Look("orc", 0.95f, Colours: Wear(("Orc_Main", C(200, 120, 60)), ("Orc_Secondary", C(150, 80, 40)))),
        ["orc"] = new Look("orc", 1f, Colours: Wear(("Orc_Main", C(70, 110, 60)), ("Orc_Secondary", C(45, 75, 40)), ("Orc_Hair", C(30, 30, 30)))),
        ["zombie"] = new Look("zombie", 1f),
        ["mummy"] = new Look("zombie", 1f, Tint: C(225, 210, 175)),
        ["skeleton"] = new Look("skeleton", 0.9f),
        ["lizardman"] = new Look("frog", 0.9f, Tint: C(150, 255, 150)),
        ["swamphag"] = new Look("woman-in-dress", 0.95f, Colours: Wear(("Dress", C(70, 62, 50)), ("Skin", C(130, 160, 110)), ("Hair", C(175, 175, 165)))),
        ["witchdoctor"] = new Look("man", 1f, Colours: Wear(("Shirt", C(60, 110, 50)), ("Pants", C(90, 60, 40)), ("Skin", C(170, 120, 86)), ("Hair", C(200, 60, 40))), Held: Staff("Palm.R")),

        // Beasts
        ["rat"] = new Look("rat", 0.9f, Long: true),
        ["wolf"] = new Look("wolf", 1f, Long: true),
        ["direwolf"] = new Look("wolf", 1.1f, Tint: C(110, 100, 115), Long: true),
        ["frostwolf"] = new Look("wolf", 1f, Tint: C(255, 255, 255), Colours: Wear(("Main", C(225, 232, 240))), Long: true),
        ["hellhound"] = new Look("wolf", 1.05f, Tint: C(160, 60, 40), Long: true),
        ["panther"] = new Look("wolf", 1f, Tint: C(70, 65, 80), Long: true),
        ["boar"] = new Look("pig", 1f, Tint: C(140, 95, 70), Long: true),
        ["spider"] = new Look("spider", 1f, Long: true),
        ["spiderqueen"] = new Look("spider", 1.1f, Tint: C(200, 120, 255), Long: true),
        ["scorpion"] = new Look("spider", 1f, Tint: C(255, 170, 90), Long: true),
        ["crab"] = new Look("crab", 1f, Long: true),
        ["slime"] = new Look("slime", 0.8f, Long: true),
        ["bat"] = new Look("bat", 1f, Long: true),
        ["wasp"] = new Look("wasp", 1f, Long: true),
        ["bear"] = new Look("yeti", 1f, Tint: C(150, 105, 70)),
        ["polarbear"] = new Look("yeti", 1f, Tint: C(255, 255, 255)),
        ["yeti"] = new Look("yeti", 1f),
        ["ape"] = new Look("yeti", 1f, Tint: C(110, 85, 70)),

        // Monsters
        ["ogre"] = new Look("blue-demon", 1f, Colours: Wear(("BlueDemon_Main", C(120, 140, 70)), ("BlueDemon_Secondary", C(90, 105, 55)))),
        ["brute"] = new Look("blue-demon", 1.05f, Colours: Wear(("BlueDemon_Main", C(150, 110, 80)), ("BlueDemon_Secondary", C(110, 80, 60)))),
        ["shaman"] = new Look("blue-demon", 0.95f, Colours: Wear(("BlueDemon_Main", C(110, 130, 90)), ("BlueDemon_Secondary", C(100, 50, 130)))),
        ["troll"] = new Look("blue-demon", 1.05f, Colours: Wear(("BlueDemon_Main", C(100, 120, 110)), ("BlueDemon_Secondary", C(75, 90, 80)))),
        ["marshtroll"] = new Look("blue-demon", 1.05f, Colours: Wear(("BlueDemon_Main", C(80, 112, 82)), ("BlueDemon_Secondary", C(60, 85, 60)))),
        ["boglurker"] = new Look("blue-demon", 1f, Colours: Wear(("BlueDemon_Main", C(70, 92, 60)), ("BlueDemon_Secondary", C(60, 52, 40)))),
        ["ogreking"] = new Look("blue-demon", 1.1f, Colours: Wear(("BlueDemon_Main", C(140, 120, 60)), ("BlueDemon_Secondary", C(120, 30, 30)))),
        ["hrimfang"] = new Look("blue-demon", 1.22f, Colours: Wear(("BlueDemon_Main", C(95, 145, 215)), ("BlueDemon_Secondary", C(40, 45, 80)))),
        ["icewolf"] = new Look("wolf", 1.1f, Tint: C(200, 225, 255), Colours: Wear(("Main", C(185, 215, 245))), Long: true),
        ["frostwisp"] = new Look("ghost", 0.75f, Tint: C(200, 245, 255)),
        ["ashimp"] = new Look("winged-demon", 0.75f, Tint: C(120, 105, 100)),
        ["lavahound"] = new Look("wolf", 1.1f, Tint: C(90, 55, 40), Colours: Wear(("Main", C(60, 40, 35))), Long: true),
        ["forgeguardian"] = new Look("king", 1.15f, Colours: Wear(("Blue", C(60, 25, 20)), ("Metal", C(55, 50, 55)), ("Metal_Dark", C(30, 26, 30)), ("Hair_White", C(20, 18, 18))), Held: Sword()),
        ["morvanna"] = new Look("woman-in-dress", 1.05f, Colours: Wear(("Dress", C(130, 20, 30)), ("Hair", C(25, 18, 18)), ("Skin", C(230, 205, 195))), Held: Staff()),
        ["oldgnasher"] = new Look("dragon", 1.6f, Colours: Wear(("Main", C(45, 115, 120)), ("Belly", C(190, 200, 160)), ("Wings", C(30, 75, 85))), Long: true),
        ["cinderqueen"] = new Look("dragon", 1.3f, Colours: Wear(("Main", C(175, 55, 25)), ("Belly", C(255, 175, 50)), ("Wings", C(95, 30, 20))), Long: true),
        ["frostgiant"] = new Look("blue-demon", 1.1f, Colours: Wear(("BlueDemon_Main", C(130, 170, 210)), ("BlueDemon_Secondary", C(80, 100, 140)))),
        ["golem"] = new Look("giant", 1f, Tint: C(170, 165, 160)),
        ["magmagolem"] = new Look("giant", 1f, Tint: C(150, 80, 60)),
        ["wraith"] = new Look("ghost", 1f, Tint: C(200, 210, 255)),
        ["wraithlord"] = new Look("ghost", 1.1f),
        ["frostwraith"] = new Look("ghost", 1f, Tint: C(170, 220, 255)),
        ["djinn"] = new Look("ghost", 1f, Tint: C(120, 170, 255)),
        ["harpy"] = new Look("winged-demon", 1f, Tint: C(220, 180, 140)),
        ["fireimp"] = new Look("winged-demon", 0.9f),
        ["wyvern"] = new Look("dragon", 1f, Tint: C(120, 200, 130), Long: true),
        ["dunedrake"] = new Look("dragon", 1f, Tint: C(230, 180, 110), Long: true),
        ["firewyrm"] = new Look("dragon", 1.1f, Tint: C(255, 110, 70), Long: true),

        // Not in the raylib table (drawn there as the old sprite figures): the nearest model, recoloured.
        ["leech"] = new Look("slime", 0.7f, Tint: C(80, 60, 55), Long: true),
        ["seaserpent"] = new Look("dragon", 1f, Tint: C(70, 140, 150), Long: true),
        ["python"] = new Look("dragon", 0.8f, Tint: C(110, 140, 70), Long: true),
        ["sandviper"] = new Look("dragon", 0.7f, Tint: C(210, 180, 120), Long: true),
        ["salamander"] = new Look("dragon", 0.8f, Tint: C(230, 90, 50), Long: true),
    };

        /// <summary>The look for a key, or null if there's no model for it (drawn as a stand-in).</summary>
        public static Look For(string key) => key != null && Table.TryGetValue(key, out var l) ? l : null;
    }
}
