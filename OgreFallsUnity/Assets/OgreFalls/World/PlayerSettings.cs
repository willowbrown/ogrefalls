using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OgreFalls.World
{
    /// <summary>
    /// Full screen or a window (F11, Alt+Enter, or the pause menu), remembered between runs (GameWindow.cs); and the
    /// controller's buttons, changed on the Controller page and kept in controller.json (GamePad.cs), with a shake
    /// when you're hit.
    /// </summary>
    public sealed partial class Player
    {
        readonly PadMap pads = new PadMap();
        readonly KeyMap keys = new KeyMap();
        KeyAction? keyListening;
        int keyListenPage;
        PadAction? listening;
        float listenFrom, displayChangedAt = -10f, rumbleUntil, lastHurtSeen = -10f;

        string DisplayModeName => settings.Fullscreen ? "Full screen" : "Windowed";

        void StartDisplay()
        {
            pads.Load();
            keys.Load();
            if (Application.isBatchMode || Application.isEditor || System.Environment.GetCommandLineArgs().Contains("-autoshot") || System.Environment.GetCommandLineArgs().Contains("-coopshot")) return;
            SetFullscreen(settings.Fullscreen, save: false);
        }

        void SetFullscreen(bool on, bool save = true)
        {
            if (on) Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);
            else Screen.SetResolution(1280, 720, FullScreenMode.Windowed);
            displayChangedAt = Time.unscaledTime;
            if (save) { settings.Fullscreen = on; Storage.SaveSettings(settings); }
        }

        void ToggleFullscreen()
        {
            bool on = !settings.Fullscreen;
            SetFullscreen(on);
            Say($"Display: {(on ? "full screen" : "windowed")}. (F11 or Alt+Enter to switch.)");
        }

        /// <summary>F11 switches at any time. Alt+Enter (and the Mac's green button) are Unity's own: the new mode is noticed and kept.</summary>
        void DisplayKeys(Keyboard kb)
        {
            if (kb != null && kb.f11Key.wasPressedThisFrame) { ToggleFullscreen(); return; }
            if (Application.isEditor || Application.isBatchMode || Time.unscaledTime - displayChangedAt < 1.5f) return;
            if (Screen.fullScreen != settings.Fullscreen) { settings.Fullscreen = Screen.fullScreen; Storage.SaveSettings(settings); }
        }

        /// <summary>A short shake of the controller when you're hit (if vibration is on).</summary>
        void UpdateRumble(Gamepad pad)
        {
            if (pad == null || life == null) return;
            if (life.YouHurtAt > lastHurtSeen + 0.01f)
            {
                lastHurtSeen = life.YouHurtAt;
                if (pads.Vibration && time - lastHurtSeen < 0.1f) { pad.SetMotorSpeeds(0.35f, 0.6f); rumbleUntil = Time.unscaledTime + 0.22f; }
            }
            if (rumbleUntil > 0 && Time.unscaledTime >= rumbleUntil) { pad.SetMotorSpeeds(0f, 0f); rumbleUntil = 0; }
        }

        bool PadPressed(Gamepad pad, PadAction a) => pads.Pressed(pad, a);

        /// <summary>The Controller page, in two halves so it fits: pick an action, then press the button you want for it.</summary>
        void ControllerPage(int page = 0, string note = "")
        {
            var pad = Gamepad.current;
            var d = new Dialog { Title = $"Controller buttons ({page + 1}/2)", Pauses = true };
            d.Lines.Add(pad != null ? "Using: " + pad.displayName + ". Left stick walks and right stick looks; those can't be changed."
                : "No controller connected. Connect one (or switch it on) to set its buttons.");
            if (note != "") d.Lines.Add(note);
            int half = (PadMap.Order.Length + 1) / 2;
            foreach (var a in PadMap.Order.Skip(page * half).Take(half))
            {
                var act = a;
                d.Options.Add(($"{PadMap.Names[a]}:  {PadMap.ButtonName(pads[a])}{(pads.IsDefault(a) ? "" : "  (changed)")}", () => Listen(act, page)));
            }
            if (page == 0) d.Options.Add(("More buttons...", () => ControllerPage(1)));
            else
            {
                d.Options.Add(($"Vibration when you're hit:  {(pads.Vibration ? "On" : "Off")}", () =>
                {
                    string n = pads.ToggleVibration();
                    if (pads.Vibration && pad != null) { pad.SetMotorSpeeds(0.4f, 0.4f); rumbleUntil = Time.unscaledTime + 0.3f; }
                    ControllerPage(1, n);
                }));
                d.Options.Add(("Reset all to defaults", () => ControllerPage(1, pads.Reset())));
                d.Options.Add(("Back", () => ControllerPage(0)));
            }
            d.Options.Add(("Done", PauseMenu));
            box.Show(d);
        }

        void Listen(PadAction a, int page)
        {
            if (Gamepad.current == null) { ControllerPage(page, "Connect a controller first, then pick an action and press the button you want."); return; }
            listening = a; listenPage = page;
            listenFrom = Time.unscaledTime + 0.25f;   // so the press that chose the row isn't taken as the new button
            box.Show(new Dialog { Title = "Press a button", Pauses = true, Big = true, Lines = { $"Press the controller button (or trigger) you want for \"{PadMap.Names[a]}\".", "Esc cancels." } });
        }
        int listenPage;

        /// <summary>While waiting for a button on the Controller page: true if it took this frame's input.</summary>
        bool PadListen(Keyboard kb, Gamepad pad)
        {
            if (!(listening is PadAction a)) return false;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) { listening = null; ControllerPage(listenPage, "Unchanged."); return true; }
            if (Time.unscaledTime < listenFrom) return true;
            int got = PadMap.JustPressed(pad);
            if (got == PadMap.NotSet) return true;
            listening = null;
            ControllerPage(listenPage, pads.Assign(a, got));
            return true;
        }

        /// <summary>For tests: gives an action a button as the Controller page would.</summary>
        internal string AssignPad(PadAction a, int button) => pads.Assign(a, button);
        internal int PadButton(PadAction a) => pads[a];
        internal string ResetPad() => pads.Reset();

        /// <summary>The Keyboard keys page, in two halves so it fits: pick an action, then press the key you want for it.</summary>
        void KeysPage(int page = 0, string note = "")
        {
            var d = new Dialog { Title = $"Keyboard keys ({page + 1}/2)", Pauses = true };
            d.Lines.Add("Pick an action, then press the key you want for it. The arrow keys, Page Up / Down, Home, [ ], - =, Tab, Enter, Esc and the F-keys keep their jobs.");
            if (note != "") d.Lines.Add(note);
            int half = (KeyMap.Order.Length + 1) / 2;
            foreach (var a in KeyMap.Order.Skip(page * half).Take(half))
            {
                var act = a;
                d.Options.Add(($"{KeyMap.Names[a]}:  {keys.Name(a)}{(keys.IsDefault(a) ? "" : "  (changed)")}", () => ListenKey(act, page)));
            }
            if (page == 0) d.Options.Add(("More keys...", () => KeysPage(1)));
            else
            {
                d.Options.Add(("Reset all to defaults", () => KeysPage(1, keys.Reset())));
                d.Options.Add(("Back", () => KeysPage(0)));
            }
            d.Options.Add(("Done", guest ? (System.Action)GuestPauseMenu : PauseMenu));
            box.Show(d);
        }

        void ListenKey(KeyAction a, int page)
        {
            keyListening = a; keyListenPage = page;
            listenFrom = Time.unscaledTime + 0.25f;   // so the press that chose the row isn't taken as the new key
            box.Show(new Dialog { Title = "Press a key", Pauses = true, Big = true, Lines = { $"Press the key you want for \"{KeyMap.Names[a]}\".", "Esc cancels." } });
        }

        /// <summary>While waiting for a key on the Keyboard keys page: true if it took this frame's input.</summary>
        bool KeyListen(Keyboard kb)
        {
            if (!(keyListening is KeyAction a)) return false;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) { keyListening = null; KeysPage(keyListenPage, "Unchanged."); return true; }
            if (Time.unscaledTime < listenFrom) return true;
            var got = KeyMap.JustPressed(kb);
            if (got == Key.None) return true;
            keyListening = null;
            KeysPage(keyListenPage, keys.Assign(a, got));
            return true;
        }

        /// <summary>For tests: gives an action a key as the Keyboard keys page would.</summary>
        internal string AssignKey(KeyAction a, Key key) => keys.Assign(a, key);
        internal Key KeyFor(KeyAction a) => keys[a];
        internal string ResetKeys() => keys.Reset();
    }
}
