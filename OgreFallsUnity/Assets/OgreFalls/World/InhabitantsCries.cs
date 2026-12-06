using UnityEngine;

namespace OgreFalls.World
{
    /// <summary>
    /// Bandits, raiders, orcs, goblins and ogres shout when they spot you, and now and then as they swing (GameVoice.cs):
    /// one shout at a time, never over a boss's speech, quieter the further away they are, and shown above their heads.
    /// </summary>
    sealed partial class Inhabitants
    {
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

        float lastCry = -99f;
        /// <summary>For tests: the last battle cry, and how many there have been.</summary>
        internal string LastCry; internal int Cries;

        void BattleCry(Enemy e, Vector2 you, bool spotted)
        {
            string[] seen, swing;
            switch (e.Def.Key)
            {
                case "bandit": seen = BanditSpotted; swing = BanditSwing; break;
                case "raider": seen = RaiderSpotted; swing = RaiderSwing; break;
                case "orc": seen = OrcSpotted; swing = OrcSwing; break;
                case "goblin": case "hobgoblin": seen = GoblinSpotted; swing = GoblinSwing; break;
                case "ogre": case "brute": seen = OgreSpotted; swing = OgreSwing; break;
                case "shaman": seen = ShamanSpotted; swing = ShamanSwing; break;
                default: return;
            }
            if (time - lastCry < (spotted ? 2.5f : 5f)) return;   // a pack shouts one at a time
            if (!spotted && rng.NextDouble() > 0.2) return;          // most swings are just a grunt
            if (spotted && rng.NextDouble() > 0.75) return;
            if (Voice.BossTalking) return;
            lastCry = time;
            var lines = spotted ? seen : swing;
            string text = lines[rng.Next(lines.Length)];
            float d = Vector2.Distance(V(e.To), you);
            float vol = Mathf.Clamp(1.1f - d / 14f, 0.35f, 1f);
            int id = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(e);   // each foe keeps its own voice
            Voice.Speak(text, $"{e.Def.Key}#{id}", vol, important: false);
            Float(V(e.To), e.Def.Size * 0.9f + 0.25f, text, new Color(1f, 0.78f, 0.47f));
            LastCry = text; Cries++;
        }
    }
}
