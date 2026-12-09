using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine.InputSystem;

namespace OgreFalls.World
{
    /// <summary>Everything a keyboard key can be set to do in play. (The arrow keys, Page Up / Down, Home, [ ], Tab, Enter, Esc, - = and F-keys stay as they are.)</summary>
    enum KeyAction
    {
        Forward, Back, StepLeft, StepRight, Jump, Use, Potion, Bag, Party, Map, Stats,
        Arrow, FireScroll, ThunderScroll, FrostScroll, Ability, Elixir, Eat, Recall, Sound,
    }

    /// <summary>
    /// Which keyboard key does what. The defaults are the old fixed keys; every one can be changed on the Keyboard keys
    /// page (pause menu) and the choices are kept in keys.json.
    /// </summary>
    sealed class KeyMap
    {
        public static readonly Dictionary<KeyAction, Key> Defaults = new Dictionary<KeyAction, Key>
        {
            [KeyAction.Forward] = Key.W, [KeyAction.Back] = Key.S, [KeyAction.StepLeft] = Key.A, [KeyAction.StepRight] = Key.D,
            [KeyAction.Jump] = Key.Space, [KeyAction.Use] = Key.E, [KeyAction.Potion] = Key.F, [KeyAction.Bag] = Key.B,
            [KeyAction.Party] = Key.P, [KeyAction.Map] = Key.M, [KeyAction.Stats] = Key.I, [KeyAction.Arrow] = Key.Z,
            [KeyAction.FireScroll] = Key.X, [KeyAction.ThunderScroll] = Key.C, [KeyAction.FrostScroll] = Key.Q,
            [KeyAction.Ability] = Key.T, [KeyAction.Elixir] = Key.G, [KeyAction.Eat] = Key.H, [KeyAction.Recall] = Key.R,
            [KeyAction.Sound] = Key.V,
        };

        public static readonly Dictionary<KeyAction, string> Names = new Dictionary<KeyAction, string>
        {
            [KeyAction.Forward] = "Walk forward", [KeyAction.Back] = "Walk back", [KeyAction.StepLeft] = "Step left", [KeyAction.StepRight] = "Step right",
            [KeyAction.Jump] = "Jump", [KeyAction.Use] = "Talk, shop, open doors", [KeyAction.Potion] = "Drink a potion", [KeyAction.Bag] = "Open the bag",
            [KeyAction.Party] = "Party", [KeyAction.Map] = "Map", [KeyAction.Stats] = "Character sheet", [KeyAction.Arrow] = "Shoot an arrow",
            [KeyAction.FireScroll] = "Read a fire scroll", [KeyAction.ThunderScroll] = "Read a thunder scroll", [KeyAction.FrostScroll] = "Read a frost scroll",
            [KeyAction.Ability] = "Class skill (Heal / Firebolt)", [KeyAction.Elixir] = "Drink an elixir", [KeyAction.Eat] = "Eat some food",
            [KeyAction.Recall] = "Read the Scroll of Return", [KeyAction.Sound] = "Sound on / off",
        };

        public static readonly KeyAction[] Order = (KeyAction[])Enum.GetValues(typeof(KeyAction));

        /// <summary>Keys the game needs for itself (menus, camera, free camera, debugging), so they can't be given to an action.</summary>
        static readonly HashSet<Key> Reserved = new HashSet<Key>
        {
            Key.None, Key.Escape, Key.Tab, Key.Enter, Key.NumpadEnter, Key.UpArrow, Key.DownArrow, Key.LeftArrow, Key.RightArrow,
            Key.PageUp, Key.PageDown, Key.Home, Key.LeftBracket, Key.RightBracket, Key.Minus, Key.Equals, Key.NumpadMinus, Key.NumpadPlus,
            Key.F1, Key.F11, Key.F12, Key.ContextMenu, Key.IMESelected,
        };

        public static bool CanUse(Key k) => !Reserved.Contains(k) && Enum.IsDefined(typeof(Key), k);

        public static string KeyName(Key k)
        {
            if (k == Key.None) return "Not set";
            string n = k.ToString();
            if (n.Length == 6 && n.StartsWith("Digit")) return n.Substring(5);
            if (n.StartsWith("Numpad")) return "Numpad " + n.Substring(6);
            var sb = new StringBuilder();
            for (int i = 0; i < n.Length; i++)
            {
                if (i > 0 && char.IsUpper(n[i]) && !char.IsUpper(n[i - 1])) sb.Append(' ');
                sb.Append(n[i]);
            }
            return sb.ToString();
        }

        readonly Dictionary<KeyAction, Key> map = new Dictionary<KeyAction, Key>(Defaults);

        public Key this[KeyAction a] => map[a];
        public bool IsDefault(KeyAction a) => map[a] == Defaults[a];
        public string Name(KeyAction a) => KeyName(map[a]);

        public void Load()
        {
            var saved = Storage.LoadKeys();
            if (saved == null) return;
            foreach (var kv in saved)
                if (Enum.TryParse(kv.Key, out KeyAction a) && Enum.TryParse(kv.Value, out Key k) && (k == Key.None || CanUse(k))) map[a] = k;
            // A hand-edited file that gave one key to two actions keeps the first; the other is left without a key.
            var used = new HashSet<Key>();
            foreach (var a in Order)
                if (map[a] != Key.None && !used.Add(map[a])) map[a] = Key.None;
        }

        bool Save() => Storage.SaveKeys(map.ToDictionary(p => p.Key.ToString(), p => p.Value.ToString()));

        public bool Pressed(Keyboard kb, KeyAction a) => kb != null && map[a] != Key.None && kb[map[a]].wasPressedThisFrame;
        public bool Held(Keyboard kb, KeyAction a) => kb != null && map[a] != Key.None && kb[map[a]].isPressed;

        /// <summary>The first bindable key pressed this frame, or Key.None.</summary>
        public static Key JustPressed(Keyboard kb)
        {
            if (kb == null) return Key.None;
            foreach (var c in kb.allKeys)
                if (c.wasPressedThisFrame && CanUse(c.keyCode)) return c.keyCode;
            return Key.None;
        }

        /// <summary>Gives an action a new key. If another action had it, the two swap. Returns what happened.</summary>
        public string Assign(KeyAction a, Key key)
        {
            string note;
            var other = Order.Where(o => o != a && map[o] == key).Cast<KeyAction?>().FirstOrDefault();
            if (other is KeyAction o2)
            {
                map[o2] = map[a];
                note = map[a] == Key.None
                    ? $"{KeyName(key)} now does \"{Names[a]}\"; \"{Names[o2]}\" has no key now."
                    : $"{KeyName(key)} now does \"{Names[a]}\"; \"{Names[o2]}\" moved to {KeyName(map[a])}.";
            }
            else note = $"{KeyName(key)} now does \"{Names[a]}\".";
            map[a] = key;
            return Save() ? note : note + " (Couldn't save your keys; they'll last until you close the game.)";
        }

        public string Reset()
        {
            foreach (var kv in Defaults) map[kv.Key] = kv.Value;
            Save();
            return "All keys are back to the defaults.";
        }
    }
}
