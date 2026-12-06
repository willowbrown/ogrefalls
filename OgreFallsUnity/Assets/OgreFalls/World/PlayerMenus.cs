using System.Linq;
using UnityEngine;

namespace OgreFalls.World
{
    /// <summary>
    /// The menus (GameUi's title, pause, death and character screens): the title screen when the game starts (carry on
    /// with your save or begin a new adventure as any class), Esc or Start to pause, the death screen (wake at your last
    /// save or start over) and I for your character sheet. While the title or pause menu is up the world stands still.
    /// </summary>
    public sealed partial class Player
    {
        bool titleShown;

        // For tests.
        internal Dialog Sheet() => CharacterSheet();
        internal void Pause() => PauseMenu();
        internal bool IsFrozen => Frozen;

        /// <summary>True while a menu that stops the world (title, pause) is open.</summary>
        bool Frozen => box.Open?.Pauses == true;

        static readonly string[] ClassBlurb =
        {
            "Warrior: strong and hard to kill; Shield Bash stuns.",
            "Archer: arrows from afar; Volley looses a fan of them.",
            "Cleric: heals himself and others; Holy Light smites the undead.",
            "Mage: fire, frost and thunder; Fireball burns a crowd.",
        };

        void TitleScreen()
        {
            titleShown = true;
            var d = new Dialog { Title = "Ogre Falls", Pauses = true };
            d.Lines.Add("A world of towns, caves and dungeons, and an Ogre King to bring down.");
            d.Lines.Add("Unity preview: spoken voices and co-op are still to come.");
            if (Storage.HasSave) d.Options.Add(("Continue your adventure", null));
            d.Options.Add(("New adventure", ChooseClass));
            d.Options.Add(("Controls", () => ShowControls(TitleScreen)));
            d.Options.Add(("Quit", Quit));
            box.Show(d);
        }

        void ChooseClass()
        {
            var d = new Dialog { Title = "Choose your class", Pauses = true };
            if (Storage.HasSave) d.Lines.Add("A new adventure replaces your saved game when it next saves.");
            foreach (var line in ClassBlurb) d.Lines.Add(line);
            foreach (PartyClass c in System.Enum.GetValues(typeof(PartyClass)))
            {
                var pick = c;
                d.Options.Add((c.ToString(), () => NewGame(pick)));
            }
            d.Options.Add(("Back", TitleScreen));
            box.Show(d);
        }

        /// <summary>A fresh world with a new seed, ignoring the save (it is overwritten at the first save).</summary>
        void NewGame(PartyClass c)
        {
            defaultClass = c;
            world.Build(new System.Random().Next(1, int.MaxValue), true);
            // Spawn runs on the next frame (the build count changed) and makes a new character of this class.
        }

        void PauseMenu()
        {
            var d = new Dialog { Title = "Paused", Pauses = true };
            d.Options.Add(("Resume", null));
            d.Options.Add(("Save now", () => Say(SaveGame() ? "Game saved." : "Couldn't save the game.")));
            d.Options.Add(("Controls", () => ShowControls(PauseMenu)));
            d.Options.Add(("Title screen", () => { SaveGame(); TitleScreen(); }));
            d.Options.Add(("Save and quit", () => { SaveGame(); Quit(); }));
            box.Show(d);
        }

        void ShowControls(System.Action back)
        {
            var d = new Dialog { Title = "Controls", Pauses = true };
            d.Lines.Add("WASD walk, mouse look, Space jump, E talk or use, left click attack, mouse wheel zoom.");
            d.Lines.Add("T class ability, Z arrow, X fire scroll, C thunder scroll, Q frost scroll, F potion, G elixir.");
            d.Lines.Add("I character sheet, B bag, P party, M map ([ and ] zoom), Tab frees the mouse, Esc pause, V sound, - and = volume, F12 screenshot.");
            d.Lines.Add("Pad: left stick walk, right stick look, A use, X or RT attack, Y potion, RB ability, LB arrow, Back bag, L3 auto-run, Start pause.");
            d.Options.Add(("Back", back));
            box.Show(d);
        }

        void DeathScreen()
        {
            var d = new Dialog { Title = "You have fallen", Pauses = true };
            d.Lines.Add(message ?? "You were slain.");
            d.Lines.Add($"Level {Me.Level} {cls}, {Me.Kills} creatures slain.");
            if (Storage.HasSave) d.Options.Add(("Wake at your last save", LoadLastSave));
            else d.Options.Add(("Wake on the road", WakeUp));
            d.Options.Add(("New adventure", ChooseClass));
            d.Options.Add(("Quit", Quit));
            box.Show(d);
        }

        void LoadLastSave()
        {
            var save = Storage.Load();
            if (save == null) { WakeUp(); return; }
            world.Build(save.Seed);
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        /// <summary>
        /// Started with -autoshot (for checking a build): after 15 s, a picture of the title screen goes to the
        /// game's data folder as autoshot.png; then you go out to the world, and at 25 s a picture of it goes to
        /// autoshot-world.png. At 30 s the game quits. Nothing is saved.
        /// </summary>
        void AutoShot()
        {
            if (!System.Environment.GetCommandLineArgs().Contains("-autoshot")) return;
            float t = Time.realtimeSinceStartup;
            Storage.Off = true;
            if (t > 15f && autoShots == 0) { autoShots = 1; ScreenCapture.CaptureScreenshot("autoshot.png"); }
            else if (t > 16f && autoShots == 1) { autoShots = 2; box.Close(); TravelTo("world"); }
            else if (t > 25f && autoShots == 2) { autoShots = 3; ScreenCapture.CaptureScreenshot("autoshot-world.png"); LogTerrain(); }
            if (t > 30f) Application.Quit();
        }
        int autoShots;

        static void LogTerrain()
        {
            foreach (var tr in Terrain.activeTerrains)
            {
                var m = tr.materialTemplate; var td = tr.terrainData;
                Debug.Log($"OgreFalls autoshot: terrain {tr.name} at {tr.transform.position}, size {td.size}, enabled {tr.enabled}/{tr.gameObject.activeInHierarchy}, drawInstanced {tr.drawInstanced}, height mid {td.GetHeight(td.heightmapResolution / 2, td.heightmapResolution / 2)}, layers {td.terrainLayers.Length}, material {(m == null ? "none" : m.shader.name + " supported " + m.shader.isSupported + " keywords " + string.Join(",", m.shaderKeywords))}");
            }
            Debug.Log("OgreFalls autoshot: " + Terrain.activeTerrains.Length + " terrains");
        }

        /// <summary>The I key: who you are, what you carry and what you're about (GameUi's character sheet).</summary>
        Dialog CharacterSheet()
        {
            var d = quests.Sheet();
            d.Title = $"Level {Me.Level} {cls}";
            var flags = Me.Flags;
            int keys = new[] { "ice", "fire", "sea" }.Count(k => flags.Contains("emberkey:" + k));
            var held = new System.Collections.Generic.List<string>();
            if (flags.Contains("seal")) held.Add("the King's Seal");
            if (flags.Contains("chart")) held.Add("the sea chart");
            if (keys > 0) held.Add($"{keys} of 3 Ember Keys");
            if (flags.Contains("cloak")) held.Add("the fireproof cloak");
            d.Lines.InsertRange(0, new[]
            {
                $"Health {Me.Hp}/{Me.MaxHp}   Attack {Me.Attack}   Defense {Me.Defense}   XP {Me.Xp}/{Me.XpNext}",
                $"Gold {Me.Gold}   Creatures slain {Me.Kills}   Potions {Me.Potions}   Arrows {Me.Arrows}",
                held.Count > 0 ? "You carry " + string.Join(", ", held) + "." : "You carry nothing of note yet.",
                life?.Party != null && life.Party.Count > 0 ? "Companions: " + string.Join(", ", life.Party.Select(c => c.Title + $" ({c.Hp}/{c.MaxHp})")) + "." : "No companions. Hire one at an inn.",
                "",
            });
            return d;
        }
    }
}
