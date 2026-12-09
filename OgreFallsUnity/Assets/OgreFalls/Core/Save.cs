// Ported from the raylib version (OgreFalls/Save.cs). Pure game logic: no engine code.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Newtonsoft.Json;

namespace OgreFalls
{
    class SaveData
    {
        public int Version = 1;
        public int Seed;
        public string Name = "";   // your hero's name (the raylib game doesn't know it, and ignores it)
        public int Hp, MaxHp, BaseAtk, BaseDef, Level, Xp, XpNext, Gold, Kills, Turn;
        public int Potions, Arrows, FireScrolls, ThunderScrolls, FrostScrolls, Elixirs;
        public int RecallScrolls = 0;          // read only from saves made before the Scroll of Return
        public bool HasBow, HasLantern;
        public bool HasRecall;                 // the reusable Scroll of Return (RecallScrolls is only read from older saves)
        public int RecallCooldown;             // seconds of play until it can be read again
        public List<int>? ExtraBags = new();   // slots each bought bag adds to the 32-slot bag
        public Dictionary<string, int>? Goods = new();   // food and gems by name (GameGoods.cs)
        public Gear? MyGear;
        public List<GearItem> Bag = new();
        public int WardBonus;
        // Read only from saves made before the inventory existed.
        public string WeaponName = "", ArmorName = "", ShieldName = "";
        public int WeaponBonus = 0, ArmorBonus = 0, ShieldBonus = 0;
        public string MapKey = "", RecallKey = "";
        public int X, Z, Dir, RecallX, RecallZ;
        public PartyClass PlayerClass = PartyClass.Warrior;
        public List<string> Flags = new();
        public Dictionary<string, int>? ShopSpent = new(), ShopVisits = new();   // what each shop remembers about you (ShopTalk.cs)
        public List<Companion> Party = new();
        public Dictionary<string, MapDelta> Deltas = new();
    }

    class Settings
    {
        public bool Fullscreen;
        public int Sound;   // 0 = all sound, 1 = no music (effects and voices only), 2 = silent; the V key
        public int Volume = 80;   // master volume in percent, 0-100; the - and = keys (and the pause menu)
        public string LastHost = "", LastName = "";   // co-op: what you typed last time you joined a friend
    }

    /// <summary>The single save slot, written only when resting at an inn. save.json in Dir (shared with the raylib version).</summary>
    static class Storage
    {
        // Newtonsoft (Unity has no System.Text.Json). Same file, same JSON shape as the raylib version, so its saves load
        // here: public fields by name, enums as numbers. Replace, not merge, so lists aren't appended to their defaults.
        static readonly JsonSerializerSettings Opts = new JsonSerializerSettings
        {
            ObjectCreationHandling = ObjectCreationHandling.Replace,
            NullValueHandling = NullValueHandling.Include,
        };

        /// <summary>
        /// Where the raylib version (.NET 10) keeps its files: %LocalAppData%\OgreFalls on Windows and
        /// ~/Library/Application Support/OgreFalls on a Mac. Unity's Mono maps LocalApplicationData to ~/.local/share
        /// on a Mac, so the Mac path is spelled out.
        /// </summary>
        // The play test points this somewhere of its own (OGREFALLS_DATA_DIR, which lasts across Unity's script reloads),
        // so it never even reads your files.
        static string Dir => Environment.GetEnvironmentVariable("OGREFALLS_DATA_DIR") is string test && test.Length > 0 ? test
            : RuntimeInformation.IsOSPlatform(OSPlatform.OSX)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "Library", "Application Support", "OgreFalls")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OgreFalls");
        static string SavePath => Path.Combine(Dir, "save.json");

        public static bool HasSave => File.Exists(SavePath);

        /// <summary>Set by the testing aids, so a test run never writes over the player's real save.</summary>
        public static bool Off;
        /// <summary>How many times the game has saved (counted even when Off), for the tests.</summary>
        public static int Writes;

        public static bool Save(SaveData data)
        {
            Writes++;
            if (Off) return true;
            try
            {
                Directory.CreateDirectory(Dir);
                string tmp = SavePath + ".tmp";
                File.WriteAllText(tmp, JsonConvert.SerializeObject(data, Opts));
                if (File.Exists(SavePath)) File.Replace(tmp, SavePath, null);   // .NET Standard 2.1 has no File.Move(..., overwrite)
                else File.Move(tmp, SavePath);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }

        static string SettingsPath => Path.Combine(Dir, "settings.json");

        /// <summary>Player preferences (display mode), kept apart from the save so they survive a new game.</summary>
        public static Settings LoadSettings()
        {
            try
            {
                return File.Exists(SettingsPath) ? JsonConvert.DeserializeObject<Settings>(File.ReadAllText(SettingsPath), Opts) ?? new Settings() : new Settings();
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
            {
                return new();
            }
        }

        /// <summary>The controller buttons (controller.json, shared with the raylib version): action name to button number.</summary>
        public static Dictionary<string, int>? LoadPad()
        {
            try
            {
                string p = Path.Combine(Dir, "controller.json");
                return File.Exists(p) ? JsonConvert.DeserializeObject<Dictionary<string, int>>(File.ReadAllText(p)) : null;
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return null; }
        }

        public static bool SavePad(Dictionary<string, int> buttons)
        {
            if (Off) return true;
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(Path.Combine(Dir, "controller.json"), JsonConvert.SerializeObject(buttons));
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        }

        /// <summary>The keyboard keys (keys.json): action name to key name.</summary>
        public static Dictionary<string, string>? LoadKeys()
        {
            try
            {
                string p = Path.Combine(Dir, "keys.json");
                return File.Exists(p) ? JsonConvert.DeserializeObject<Dictionary<string, string>>(File.ReadAllText(p)) : null;
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return null; }
        }

        public static bool SaveKeys(Dictionary<string, string> keys)
        {
            if (Off) return true;
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(Path.Combine(Dir, "keys.json"), JsonConvert.SerializeObject(keys));
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        }

        public static void SaveSettings(Settings s)
        {
            if (Off) return;
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(SettingsPath, JsonConvert.SerializeObject(s, Opts));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }

        public static SaveData? Load()
        {
            try
            {
                return File.Exists(SavePath) ? JsonConvert.DeserializeObject<SaveData>(File.ReadAllText(SavePath), Opts) : null;
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }
}
