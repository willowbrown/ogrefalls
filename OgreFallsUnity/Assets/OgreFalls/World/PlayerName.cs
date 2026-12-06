namespace OgreFalls.World
{
    /// <summary>
    /// Your hero's name: asked for when you start a new adventure (after choosing your class), kept in the save, and
    /// shown on the character sheet, the death screen and the title screen. Saves without one call you by your class.
    /// </summary>
    public sealed partial class Player
    {
        string newName;   // the name for the hero the next Spawn makes

        static readonly string[][] NameIdeas =
        {
            new[] { "Bram", "Hilde", "Torvald", "Greta", "Roderic" },   // warrior
            new[] { "Wren", "Ash", "Linnea", "Tamsin", "Fletcher" },   // archer
            new[] { "Mira", "Aldric", "Seraphine", "Osric", "Elowen" },   // cleric
            new[] { "Corwin", "Isolde", "Maelis", "Thadeus", "Ysolde" },   // mage
        };

        /// <summary>Your name, or "the Warrior" (and so on) for a save that has none.</summary>
        internal string HeroName => Me == null ? "" : string.IsNullOrEmpty(Me.Data.Name) ? $"the {cls}" : Me.Data.Name;

        /// <summary>After choosing a class: what is your hero called? (Esc goes back to the title screen.)</summary>
        void AskName(PartyClass c)
        {
            var ideas = NameIdeas[(int)c % NameIdeas.Length];
            string idea = ideas[new System.Random().Next(ideas.Length)];
            Prompt($"Name your {c.ToString().ToLowerInvariant()}", "What is your hero called? Type a name, or keep this one, then press Enter.", idea, 14,
                name => NewGame(c, HeroNameFrom(name, idea)));
        }

        /// <summary>Letters, spaces, hyphens and apostrophes, up to 14; the suggestion if nothing is left.</summary>
        static string HeroNameFrom(string typed, string fallback)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char ch in (typed ?? "").Trim())
                if (char.IsLetter(ch) || ch == ' ' || ch == '-' || ch == '\'') sb.Append(ch);
            string name = System.Text.RegularExpressions.Regex.Replace(sb.ToString(), " +", " ").Trim();
            if (name.Length > 14) name = name.Substring(0, 14).Trim();
            if (name.Length == 0) return fallback;
            return char.ToUpperInvariant(name[0]) + name.Substring(1);
        }
    }
}
