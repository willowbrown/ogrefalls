using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace OgreFalls.World
{
    /// <summary>Everything a controller button can be set to do in play (GamePad.cs).</summary>
    enum PadAction
    {
        Attack, Skill, Use, Potion, Arrow, Bag, FireScroll, ThunderScroll,
        Elixir, Recall, Party, Stats, Menu, Map, AutoRun, LookAhead, Zoom,
        Eat,
    }

    /// <summary>
    /// Which controller button does what (GamePad.cs). The sticks always walk (left) and look (right); every other
    /// button can be changed on the Controller page (pause menu), and the choices are kept in controller.json, the
    /// same file and the same button numbers (raylib's GamepadButton) as the raylib version, so they carry over.
    /// </summary>
    sealed class PadMap
    {
        // raylib's GamepadButton numbers, which controller.json uses.
        public const int NotSet = -1, LeftFaceUp = 1, LeftFaceRight = 2, LeftFaceDown = 3, LeftFaceLeft = 4, RightFaceUp = 5,
            RightFaceRight = 6, RightFaceDown = 7, RightFaceLeft = 8, LeftTrigger1 = 9, LeftTrigger2 = 10, RightTrigger1 = 11,
            RightTrigger2 = 12, MiddleLeft = 13, Middle = 14, MiddleRight = 15, LeftThumb = 16, RightThumb = 17;

        public static readonly Dictionary<PadAction, int> Defaults = new Dictionary<PadAction, int>
        {
            [PadAction.Attack] = RightTrigger2, [PadAction.Skill] = LeftTrigger2, [PadAction.Use] = RightFaceDown,
            [PadAction.Potion] = RightFaceRight, [PadAction.Arrow] = RightFaceLeft, [PadAction.Bag] = RightFaceUp,
            [PadAction.FireScroll] = RightTrigger1, [PadAction.ThunderScroll] = LeftTrigger1, [PadAction.Elixir] = LeftFaceUp,
            [PadAction.Recall] = LeftFaceDown, [PadAction.Party] = LeftFaceLeft, [PadAction.Stats] = LeftFaceRight,
            [PadAction.Menu] = MiddleRight, [PadAction.Map] = MiddleLeft, [PadAction.AutoRun] = LeftThumb,
            [PadAction.LookAhead] = NotSet, [PadAction.Eat] = NotSet, [PadAction.Zoom] = RightThumb,
        };

        public static readonly Dictionary<PadAction, string> Names = new Dictionary<PadAction, string>
        {
            [PadAction.Attack] = "Attack", [PadAction.Skill] = "Class skill (Heal / Firebolt)", [PadAction.Use] = "Talk, shop, open doors",
            [PadAction.Potion] = "Drink a potion", [PadAction.Arrow] = "Shoot an arrow", [PadAction.Bag] = "Open the bag",
            [PadAction.FireScroll] = "Read a fire scroll", [PadAction.ThunderScroll] = "Read a thunder scroll", [PadAction.Elixir] = "Drink an elixir",
            [PadAction.Recall] = "Read the Scroll of Return", [PadAction.Party] = "Party", [PadAction.Stats] = "Character sheet",
            [PadAction.Menu] = "Pause menu", [PadAction.Map] = "Map", [PadAction.AutoRun] = "Auto-run on / off",
            [PadAction.LookAhead] = "Look straight ahead", [PadAction.Zoom] = "Camera zoom (tap to step, hold + right stick)",
            [PadAction.Eat] = "Eat some food",
        };

        public static string ButtonName(int b) => b switch
        {
            RightFaceDown => "A", RightFaceRight => "B", RightFaceLeft => "X", RightFaceUp => "Y",
            LeftTrigger1 => "LB", RightTrigger1 => "RB", LeftTrigger2 => "LT", RightTrigger2 => "RT",
            LeftFaceUp => "D-pad up", LeftFaceDown => "D-pad down", LeftFaceLeft => "D-pad left", LeftFaceRight => "D-pad right",
            MiddleLeft => "Back / View", MiddleRight => "Start / Menu", LeftThumb => "L3 (press left stick)",
            RightThumb => "R3 (press right stick)", _ => b == NotSet ? "Not set" : "?",
        };

        static readonly int[] Buttons = { LeftFaceUp, LeftFaceRight, LeftFaceDown, LeftFaceLeft, RightFaceUp, RightFaceRight, RightFaceDown,
            RightFaceLeft, LeftTrigger1, LeftTrigger2, RightTrigger1, RightTrigger2, MiddleLeft, MiddleRight, LeftThumb, RightThumb };

        static ButtonControl Control(Gamepad p, int b) => b switch
        {
            LeftFaceUp => p.dpad.up, LeftFaceRight => p.dpad.right, LeftFaceDown => p.dpad.down, LeftFaceLeft => p.dpad.left,
            RightFaceUp => p.buttonNorth, RightFaceRight => p.buttonEast, RightFaceDown => p.buttonSouth, RightFaceLeft => p.buttonWest,
            LeftTrigger1 => p.leftShoulder, LeftTrigger2 => p.leftTrigger, RightTrigger1 => p.rightShoulder, RightTrigger2 => p.rightTrigger,
            MiddleLeft => p.selectButton, MiddleRight => p.startButton, LeftThumb => p.leftStickButton, RightThumb => p.rightStickButton,
            _ => null,
        };

        public static readonly PadAction[] Order = (PadAction[])Enum.GetValues(typeof(PadAction));

        readonly Dictionary<PadAction, int> map = new Dictionary<PadAction, int>(Defaults);
        public bool Vibration = true;

        public int this[PadAction a] => map[a];
        public bool IsDefault(PadAction a) => map[a] == Defaults[a];

        public void Load()
        {
            var saved = Storage.LoadPad();
            if (saved == null) return;
            if (saved.TryGetValue("Vibration", out int vib)) Vibration = vib != 0;
            foreach (var kv in saved)
                if (Enum.TryParse(kv.Key, out PadAction a) && (kv.Value == NotSet || Buttons.Contains(kv.Value))) map[a] = kv.Value;
            // Settings saved before zoom existed may have R3 on "look straight ahead": give zoom a button anyway.
            if (!saved.ContainsKey(nameof(PadAction.Zoom)) && map[PadAction.LookAhead] == RightThumb) { map[PadAction.LookAhead] = NotSet; map[PadAction.Zoom] = RightThumb; }
        }

        bool Save()
        {
            var all = map.ToDictionary(p => p.Key.ToString(), p => p.Value);
            all["Vibration"] = Vibration ? 1 : 0;
            return Storage.SavePad(all);
        }

        public bool Pressed(Gamepad p, PadAction a) => p != null && Control(p, map[a]) is ButtonControl c && c.wasPressedThisFrame;
        public bool Held(Gamepad p, PadAction a) => p != null && Control(p, map[a]) is ButtonControl c && c.isPressed;

        /// <summary>The button just pressed on this controller, or NotSet.</summary>
        public static int JustPressed(Gamepad p)
        {
            if (p == null) return NotSet;
            foreach (int b in Buttons) if (Control(p, b).wasPressedThisFrame) return b;
            return NotSet;
        }

        /// <summary>Gives an action a new button. If another action had it, the two swap. Returns what happened.</summary>
        public string Assign(PadAction a, int button)
        {
            string note;
            var other = Order.Where(o => o != a && map[o] == button).Cast<PadAction?>().FirstOrDefault();
            if (other is PadAction o2)
            {
                map[o2] = map[a];
                note = map[a] == NotSet
                    ? $"{ButtonName(button)} now does \"{Names[a]}\"; \"{Names[o2]}\" has no button now."
                    : $"{ButtonName(button)} now does \"{Names[a]}\"; \"{Names[o2]}\" moved to {ButtonName(map[a])}.";
            }
            else note = $"{ButtonName(button)} now does \"{Names[a]}\".";
            map[a] = button;
            return Save() ? note : note + " (Couldn't save your buttons; they'll last until you close the game.)";
        }

        public string Reset()
        {
            foreach (var kv in Defaults) map[kv.Key] = kv.Value;
            Vibration = true;
            Save();
            return "All buttons are back to the defaults, and vibration is on.";
        }

        public string ToggleVibration()
        {
            Vibration = !Vibration;
            Save();
            return Vibration ? "Vibration is on: the controller shakes when you're hit." : "Vibration is off.";
        }
    }
}
