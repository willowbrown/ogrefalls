using System.Text.Json;

namespace OgreFalls;

class SaveData
{
    public int Version = 1;
    public int Seed;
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

/// <summary>The single save slot, written only when resting at an inn. %LocalAppData%\OgreFalls\save.json</summary>
static class Storage
{
    static readonly JsonSerializerOptions Opts = new() { IncludeFields = true };
    static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OgreFalls");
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
            File.WriteAllText(tmp, JsonSerializer.Serialize(data, Opts));
            File.Move(tmp, SavePath, overwrite: true);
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
            return File.Exists(SettingsPath) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath), Opts) ?? new() : new();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    public static void SaveSettings(Settings s)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(s, Opts));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static SaveData? Load()
    {
        try
        {
            return File.Exists(SavePath) ? JsonSerializer.Deserialize<SaveData>(File.ReadAllText(SavePath), Opts) : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
