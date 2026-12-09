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
            if (Storage.HasSave) d.Options.Add(("Continue your adventure", null));
            d.Options.Add(("New adventure", ChooseClass));
            d.Options.Add(("Join a friend's game", JoinPrompt));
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
                d.Options.Add((c.ToString(), () => AskName(pick)));
            }
            d.Options.Add(("Back", TitleScreen));
            box.Show(d);
        }

        /// <summary>A fresh world with a new seed, ignoring the save (it is overwritten at the first save).</summary>
        internal void NewGame(PartyClass c, string name = null)
        {
            defaultClass = c;
            newName = name;
            world.Build(new System.Random().Next(1, int.MaxValue), true);
            // Spawn runs on the next frame (the build count changed) and makes a new character of this class.
        }

        void PauseMenu()
        {
            var d = new Dialog { Title = "Paused", Pauses = true };
            d.Options.Add(("Resume", null));
            d.Options.Add(("Save now", () => Say(SaveGame() ? "Game saved." : "Couldn't save the game.")));
            d.Options.Add(("Controls", () => ShowControls(PauseMenu)));
            d.Options.Add(($"Display: {DisplayModeName} (F11 to switch)", () => { ToggleFullscreen(); PauseMenu(); }));
            d.Options.Add(("Keyboard keys", () => KeysPage()));
            d.Options.Add(("Controller buttons", () => ControllerPage()));
            d.Options.Add(hosting ? ("Stop hosting co-op", () => { StopHosting(); Say("You are no longer hosting."); }) : ("Host co-op (a friend joins your party)", () => StartHosting()));
            d.Options.Add(("Title screen", () => { SaveGame(); NetShutdown(); TitleScreen(); }));
            d.Options.Add(("Save and quit", () => { SaveGame(); Quit(); }));
            box.Show(d);
        }

        void ShowControls(System.Action back)
        {
            var d = new Dialog { Title = "Controls", Pauses = true };
            d.Lines.Add($"{keys.Name(KeyAction.Forward)} / {keys.Name(KeyAction.StepLeft)} / {keys.Name(KeyAction.Back)} / {keys.Name(KeyAction.StepRight)} walk (the arrow keys too), mouse look, {keys.Name(KeyAction.Jump)} jump, {keys.Name(KeyAction.Use)} talk or use, left click attack, mouse wheel zoom.");
            d.Lines.Add($"{keys.Name(KeyAction.Ability)} class ability, {keys.Name(KeyAction.Arrow)} arrow, {keys.Name(KeyAction.FireScroll)} fire scroll, {keys.Name(KeyAction.ThunderScroll)} thunder scroll, {keys.Name(KeyAction.FrostScroll)} frost scroll, {keys.Name(KeyAction.Potion)} potion, {keys.Name(KeyAction.Elixir)} elixir.");
            d.Lines.Add($"{keys.Name(KeyAction.Eat)} eat, {keys.Name(KeyAction.Recall)} Scroll of Return, {keys.Name(KeyAction.Stats)} character sheet, {keys.Name(KeyAction.Bag)} bag, {keys.Name(KeyAction.Party)} party, {keys.Name(KeyAction.Map)} map ([ and ] zoom), Tab frees the mouse, Esc pause, {keys.Name(KeyAction.Sound)} sound, - and = volume, F11 full screen, F12 screenshot. Change them under Keyboard keys in the pause menu.");
            d.Lines.Add("Controller: left stick walk (L3 auto-run), right stick look. " + string.Join(", ", PadMap.Order.Where(a => pads[a] != PadMap.NotSet).Select(a => $"{PadMap.ButtonName(pads[a])} {PadMap.Names[a].ToLowerInvariant()}")) + ". Change them under Controller buttons in the pause menu.");
            d.Options.Add(("Back", back));
            box.Show(d);
        }

        void DeathScreen()
        {
            var d = new Dialog { Title = "You have fallen", Pauses = true };
            d.Lines.Add(message ?? "You were slain.");
            d.Lines.Add($"{(string.IsNullOrEmpty(Me.Data.Name) ? "" : Me.Data.Name + ", ")}level {Me.Level} {cls}, {Me.Kills} creatures slain.");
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
            if (CoopShot()) return;
            if (!System.Environment.GetCommandLineArgs().Contains("-autoshot")) return;
            float t = Time.realtimeSinceStartup;
            Storage.Off = true;
            if (t > 15f && autoShots == 0) { autoShots = 1; ScreenCapture.CaptureScreenshot("autoshot.png"); }
            else if (t > 16f && autoShots == 1) { autoShots = 2; box.Close(); TravelTo("world"); }
            else if (t > 25f && autoShots == 2) { autoShots = 3; ScreenCapture.CaptureScreenshot("autoshot-world.png"); LogTerrain(); }
            else if (t > 26f && autoShots == 3) { autoShots = 4; if (Me != null) trade.Bag(); }
            else if (t > 27.5f && autoShots == 4) { autoShots = 5; ScreenCapture.CaptureScreenshot("autoshot-bag.png"); }
            else if (t > 28.5f && autoShots == 5) { autoShots = 6; box.Close(); AskName(PartyClass.Warrior); }
            else if (t > 30f && autoShots == 6) { autoShots = 7; ScreenCapture.CaptureScreenshot("autoshot-name.png"); }
            if (t > 31.5f) Application.Quit();
        }
        int autoShots;

        /// <summary>Started with -coopshot (with -host or -join, for checking co-op between two copies): nothing is saved; at
        /// 30 s a picture goes to coopshot-host.png or coopshot-guest.png and what each side sees is logged; at 40 s it quits.</summary>
        bool CoopShot()
        {
            var args = System.Environment.GetCommandLineArgs();
            if (!args.Contains("-coopshot")) return false;
            float t = Time.realtimeSinceStartup;
            if (!guest) Storage.Off = true; else storageWasOff = true;
            if (t > 30f && autoShots == 0)
            {
                autoShots = 1;
                ScreenCapture.CaptureScreenshot(guest ? "coopshot-guest.png" : "coopshot-host.png");
                Debug.Log($"OgreFalls coopshot: {(guest ? "guest" : hosting ? "host" : "neither")} on {map?.Key} at {pos}, joined {joined}, snapshots {snapsTaken}, party {string.Join(", ", (Me?.Data.Party ?? new System.Collections.Generic.List<Companion>()).Select(c => $"{c.Name} the {c.Class} ({c.To.X:0.0}, {c.To.Y:0.0}){(c.Remote ? " (remote)" : "")}"))}, foes shown {life?.FoeCount}");
            }
            if (t > 40f) Application.Quit();
            return true;
        }

        static void LogTerrain()
        {
            foreach (var tr in Terrain.activeTerrains)
            {
                var m = tr.materialTemplate; var td = tr.terrainData;
                Debug.Log($"OgreFalls autoshot: terrain {tr.name} at {tr.transform.position}, size {td.size}, enabled {tr.enabled}/{tr.gameObject.activeInHierarchy}, drawInstanced {tr.drawInstanced}, height mid {td.GetHeight(td.heightmapResolution / 2, td.heightmapResolution / 2)}, layers {td.terrainLayers.Length}, material {(m == null ? "none" : m.shader.name + " supported " + m.shader.isSupported + " keywords " + string.Join(",", m.shaderKeywords))}");
            }
            Debug.Log("OgreFalls autoshot: " + Terrain.activeTerrains.Length + " terrains");
        }

        /// <summary>
        /// The victory screens (GameUi.WonScreen, IslesWonScreen): after the Ogre King, sail on to the Shattered Isles;
        /// after the Ember Witch, keep playing. Your game was saved the moment the boss fell.
        /// </summary>
        void WonScreen(string boss)
        {
            bool witch = boss == "morvanna";
            var d = new Dialog { Title = witch ? "THE EMBER WITCH IS DEFEATED" : "THE OGRE KING IS SLAIN", Pauses = true, Big = true };
            if (witch)
            {
                d.Lines.Add("The fire in the Titan's Forge burns low, and the titan sleeps on beneath Mount Kharun.");
                d.Lines.Add("The Shattered Isles are free, and both lands are safe at last.");
            }
            else d.Lines.Add("Peace returns to both continents. The bards will sing of this for years.");
            var party = life?.Party;
            d.Lines.Add(party == null || party.Count == 0 ? "You did it alone." : "With you stood: " + string.Join(", ", party.Select(c => c.Title)) + ".");
            d.Lines.Add($"Level {Me.Level}   Gold {Me.Gold}   Foes slain {Me.Kills}");
            d.Lines.Add(witch ? "Thank you for playing Ogre Falls: The Shattered Isles." : "Among his treasure lies a sea chart, marked with islands no one has ever reached...");
            if (witch) d.Options.Add(("Keep playing", PlayOn));
            else d.Options.Add(("Sail on: the Shattered Isles", SailOn));
            d.Options.Add(("Title screen", TitleScreen));
            d.Options.Add(("Quit", Quit));
            box.Show(d);
        }

        void SailOn()
        {
            Sounds.Play(Snd.Secret);
            var d = new Dialog { Title = "A sea chart" };
            d.Lines.Add("Among the Ogre King's treasure you find a sea chart, drawn on sealskin. It shows islands far to the east, past reefs no ship from either land has ever crossed: the Shattered Isles.");
            d.Lines.Add("Scrawled in the corner, in a woman's hand: \"For the ogres' gold. The titan stirs. M.\"");
            d.Lines.Add("Someone sent the Ogre King his orders. The captain at the docks of the eastern port might be able to read this chart.");
            d.Lines.Add("Your game has been saved.");
            d.Options.Add(("Onward", null));
            box.Show(d);
        }

        void PlayOn()
        {
            Sounds.Play(Snd.Secret);
            var d = new Dialog { Title = "The Isles are free" };
            d.Lines.Add("With the Ember Witch gone, the fire in the Titan's Forge burns low, and deep below Mount Kharun the titan sleeps on.");
            d.Lines.Add("The boats are out on the water again, and every inn on the Isles will want to hear the story.");
            d.Lines.Add("There's still plenty to do: any tasks left undone, and every land to explore. Your game has been saved.");
            d.Options.Add(("Onward", null));
            box.Show(d);
        }

        /// <summary>The I key: who you are, what you carry and what you're about (GameUi's character sheet).</summary>
        Dialog CharacterSheet()
        {
            var d = quests.Sheet();
            d.Title = string.IsNullOrEmpty(Me.Data.Name) ? $"Level {Me.Level} {cls}" : $"{Me.Data.Name}, level {Me.Level} {cls}";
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
