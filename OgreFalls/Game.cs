using System.Numerics;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

enum GameState { Title, Playing, Dead, Won }

class FloatText { public Vector3 Pos; public string Text = ""; public Color Color; public float Life = 1f; }
class Message { public string Text = ""; public Color Color; public float Age; }
class Flash { public Vector3 Pos; public float Life; }

/// <summary>An arrow, spell or thrown thing in flight. It flies until it hits a body or a surface (Realtime.cs).</summary>
class Projectile
{
    public Vector3 Pos, Vel;
    public float Life = 2f, Traveled;
    public Texture2D Tex;
    public float Size;
    public bool Glow;
    public bool Hostile;                    // thrown by a foe: hits the party instead of foes
    public Action<Enemy>? OnFoe;            // struck a foe
    public Action<Companion?>? OnFriend;    // struck the party (null = the player)
    public Action<Vector3>? OnSurface;      // struck a wall or the ground, or ran out of range
    public Vector3 From => Pos - Vel * 0.05f;  // a moment ago: gives the drawing its direction
    public Vector3 To => Pos;
}

readonly record struct Light(Vector3 Pos, float Radius, float Strength);

class Dialog
{
    public string Title = "";
    public List<string> Lines = new();
    public List<(string Label, Action? Act)> Options = new();
    // Optional grid of item slots drawn above the options (the bag window, GameBag.cs). Empty slots have no Icon.
    public List<GridCell> Grid = new();
    public int GridCols = 16;
}

/// <summary>
/// One slot of a dialog's grid: an icon, a stack count (shown when above 1), and what clicking it does.
/// Shade darkens that fraction of the slot, for something still cooling down.
/// </summary>
record GridCell(string Name, string Info, Texture2D? Icon, int Count = 1, Action? Act = null, Color? Frame = null, float Shade = 0f);

/// <summary>Core state, map management and travel between maps. See GamePlay, GameRender and GameUi for the rest.</summary>
partial class Game
{
    const int ScreenW = 1280, ScreenH = 720;
    const int RtW = 640, RtH = 360;
    const float StepTime = 0.15f;

    static readonly Color White = C(255, 255, 255), Gray = C(150, 150, 150), Red = C(235, 70, 60),
        GoldC = C(245, 200, 70), Green = C(110, 220, 110), Blue = C(120, 170, 255), Orange = C(255, 140, 40), Purple = C(190, 130, 255);

    readonly Random rng = new();
    int seed;
    GameMap world = null!, map = null!;
    readonly Dictionary<string, GameMap> cache = new();
    Dictionary<string, MapDelta> deltas = new();
    HashSet<string> flags = new();
    readonly List<Companion> party = new();

    // Player
    int px, pz;

    // Facing in degrees (0 = north, 90 = east), free to point anywhere. yaw eases toward yawTarget.
    float yaw, yawTarget;
    // Looking up (+) or down (-) in degrees. pitch eases toward pitchTarget. See GameAim.cs.
    float pitch, pitchTarget;
    static int Mod(int a, int m) => ((a % m) + m) % m;
    /// <summary>Nearest of N/E/S/W: used for attacking, talking and opening things.</summary>
    int dir => Mod((int)MathF.Round(yawTarget / 90f), 4);
    /// <summary>Nearest of the eight directions: used for walking and aiming.</summary>
    int dir8 => Mod((int)MathF.Round(yawTarget / 45f), 8);
    int hp, maxHp, baseAtk, baseDef, level, xp, xpNext, gold, kills, turn;
    int potions, arrows, fireScrolls, thunderScrolls, frostScrolls, elixirs;
    // The Scroll of Return: one reusable scroll, handed out by the innkeeper whenever you rest without one.
    // It fills a bag slot, and once read it needs RecallCooldownSecs of play before it works again.
    bool hasRecall;
    int recallCooldown;
    const int RecallCooldownSecs = 10 * 60;
    string RecallWait => $"{recallCooldown / 60}:{recallCooldown % 60:00}";
    bool hasBow, hasLantern;
    Gear myGear = new();
    readonly List<GearItem> bag = new();
    // The bag starts with BaseBagSlots; bags bought at a general store strap on and add their slots (up to MaxExtraBags).
    const int BaseBagSlots = 32, MaxExtraBags = 4;
    readonly List<int> extraBags = new();
    int BagSize => BaseBagSlots + extraBags.Sum();
    // Each piece of gear fills a slot; potions, elixirs and scrolls stack, up to StackSize of one kind per slot.
    // Arrows live in the quiver and take no slot, up to QuiverSize.
    const int StackSize = 20;
    static int Stacks(int count) => (count + StackSize - 1) / StackSize;
    int BagUsed => bag.Count + (hasRecall ? 1 : 0) + Stacks(potions) + Stacks(elixirs) + Stacks(fireScrolls) + Stacks(thunderScrolls) + Stacks(frostScrolls) + GoodsSlots;
    int BagFree => BagSize - BagUsed;
    /// <summary>True if adding `add` to a stack of `have` fits: only a new stack needs a free slot.</summary>
    bool Fits(int have, int add = 1) => Stacks(have + add) - Stacks(have) <= BagFree;
    const int QuiverSize = 1000;
    /// <summary>Puts as many arrows in the quiver as fit and returns how many went in.</summary>
    int AddArrows(int count)
    {
        int took = Math.Clamp(QuiverSize - arrows, 0, count);
        arrows += took;
        return took;
    }
    int wardBonus, blessTurns, blessBonus;
    int weaponBonus => myGear.WeaponBonus;
    int armorBonus => myGear.ArmorBonus;
    int shieldBonus => myGear.ShieldBonus;
    string recallKey = "";
    int recallX, recallZ;
    PartyClass playerClass;
    int abilityCooldown;      // whole seconds, ticked once a second (Heal)
    float boltReadyAt = -10f; // a mage's Firebolt is ready again at this game time (GamePlay.cs)

    int Attack => baseAtk + weaponBonus + (blessTurns > 0 ? blessBonus : 0);
    int Defense => baseDef + armorBonus + shieldBonus + wardBonus;

    // Where you stand (posTo) and where you stood a frame ago (posFrom). See Realtime.cs.
    Vector2 posFrom, posTo;
    float enemyAnim = 1;   // left over from step-by-step play; always 1, so Lerp(From, To, it) is the live position
    Action? pendingTravel;

    GameState state;
    float hurtFlash, fade, time;
    bool showMap = true, quit;
    Dialog? dialog;
    readonly List<FloatText> floats = new();
    readonly List<Message> messages = new();
    readonly List<Projectile> projectiles = new();
    readonly List<Flash> flashes = new();
    readonly List<Light> lights = new();

    public void Run()
    {
        // Resizable: the frame is scaled to fit whatever size the window is (GameWindow.cs).
        Raylib.SetConfigFlags(ConfigFlags.VSyncHint | ConfigFlags.ResizableWindow);
        Raylib.InitWindow(ScreenW, ScreenH, "OgreFalls");
        Raylib.SetWindowMinSize(640, 360);
        Raylib.SetExitKey(KeyboardKey.Null); // Esc opens the pause menu instead
        Raylib.SetTargetFPS(60);
        string iconPath = Path.Combine(AppContext.BaseDirectory, "icon.png");
        if (File.Exists(iconPath))
        {
            var icon = Raylib.LoadImage(iconPath);
            Raylib.SetWindowIcon(icon);
            Raylib.UnloadImage(icon);
        }

        Sfx.Init();
        LoadGraphics();
        InitDisplay();
        Sfx.SetVolume(settings.Volume); // the volume chosen with - and = last time
        Sfx.SetMode(settings.Sound);   // the sound setting chosen with V last time
        EnterTitle();
        ApplyStartArgs();
        while (!Raylib.WindowShouldClose() && !quit)
        {
            Sfx.Update();
            Update(Raylib.GetFrameTime());
            Draw();
        }
        StopRumble();
        NetShutdown();
        UnloadDisplay();
        UnloadGraphics();
        Voice.Shutdown();
        Sfx.Shutdown();
        Raylib.CloseWindow();
    }

    // ------------------------------------------------------------------ maps

    static GameMap GenerateWorld(ref int seed)
    {
        while (true)
        {
            try { return WorldGen.Overworld(seed); }
            catch (InvalidOperationException) { seed++; } // rare layouts with no room for a port: try the next seed
        }
    }

    GameMap GetMap(string key)
    {
        if (cache.TryGetValue(key, out var m)) return m;
        if (key == "world") m = world;
        else
        {
            var parts = key.Split('/');
            var place = world.Places[int.Parse(parts[0]["place".Length..])];
            int s = seed ^ Hashing.Fnv(key);
            if (parts.Length == 1) { m = TownGen.Town(place, s); IsleGround(m, place); }   // snow or ash on the Isles (GameIsles.cs)
            else if (parts[1][0] == 'b')
            {
                var town = GetMap(parts[0]);
                m = TownGen.Interior(town.Buildings[int.Parse(parts[1][1..])], place, key, s);
            }
            else m = Underground.Level(place, int.Parse(parts[1][1..]), key, s);
            m.Key = key;
        }

        if (!deltas.TryGetValue(key, out var d)) deltas[key] = d = new MapDelta();
        m.ApplyDelta(d);
        m.Enemies.RemoveAll(e => e.Has(Trait.Boss) && flags.Contains("slain:" + e.Def.Key));
        if (flags.Contains("slain:morvanna")) m.Enemies.RemoveAll(e => e.Def.Key == "firecrystal");   // they went dark with her
        m.Npcs.RemoveAll(n => n.Role == NpcRole.Recruit && flags.Contains("hired:" + n.Name));
        if (m.Style == MapStyle.Interior || (m.Style == MapStyle.Outdoor && m != world))
            for (int x = 0; x < m.W; x++)
                for (int z = 0; z < m.H; z++)
                    m.Explored[x, z] = true;
        cache[key] = m;
        return m;
    }

    int OpenDir(GameMap m, int x, int z)
    {
        int best = 0, bestRun = -1;
        for (int d = 0; d < 4; d++)
        {
            int run = 0;
            while (run < 6 && m.Walkable(x + Dirs.DX[d] * (run + 1), z + Dirs.DZ[d] * (run + 1))) run++;
            if (run > bestRun) { bestRun = run; best = d; }
        }
        return best;
    }

    void EnterMap(GameMap m, int x, int z, int d)
    {
        map = m;
        px = x; pz = z;
        posFrom = posTo = new Vector2(x, z);
        yaw = yawTarget = d * 90f;
        pitch = pitchTarget = 0f;
        projectiles.Clear(); floats.Clear(); flashes.Clear(); burns.Clear(); fists.Clear();
        if (m == world) ForgetHaggling();   // out of town: shops will listen to haggling again next visit (ShopTalk.cs)
        foreach (var e in m.Enemies) { e.From = e.To = new Vector2(e.X, e.Z); e.Awake = false; }
        if (m == world) EnsureGnasher();   // Old Gnasher lurks off Saltspray (GameGnasher.cs)
        EnsureGuestInParty(); // a co-op friend travels with you (and gets back up if they had fallen)
        PlaceParty();
        ResetRealtime();
        UpdateExplored();
        fade = 1f;
        Sfx.SetAmbience(m.Style is MapStyle.Outdoor or MapStyle.Interior);
        if (m != world) Log(m.Name, Blue);
    }

    /// <summary>Puts companions on the nearest free tiles around the player.</summary>
    void PlaceParty()
    {
        if (guestMate != null && party.Contains(guestMate)) guestWarp++; // the co-op friend is moved too: tell them
        var taken = new HashSet<(int, int)> { (px, pz) };
        var q = new Queue<(int, int)>();
        var seen = new HashSet<(int, int)> { (px, pz) };
        q.Enqueue((px, pz));
        int placed = 0;
        while (q.Count > 0 && placed < party.Count)
        {
            var (x, z) = q.Dequeue();
            for (int k = 0; k < 4; k++)
            {
                int nx = x + Dirs.DX[k], nz = z + Dirs.DZ[k];
                if (!seen.Add((nx, nz)) || !map.Walkable(nx, nz)) continue;
                q.Enqueue((nx, nz));
                if (placed < party.Count && EnemyAt(nx, nz) == null && NpcAt(nx, nz) == null && !taken.Contains((nx, nz)) && !IsTrigger(map.Get(nx, nz)))
                {
                    var c = party[placed++];
                    c.X = nx; c.Z = nz;
                    c.From = c.To = new Vector2(nx, nz);
                    taken.Add((nx, nz));
                }
            }
        }
        // Anyone who didn't fit (tiny rooms) stands on the player's tile until there is space.
        for (; placed < party.Count; placed++)
        {
            var c = party[placed];
            c.X = px; c.Z = pz;
            c.From = c.To = new Vector2(px, pz);
        }
    }

    static bool IsTrigger(Tile t) => t is Tile.TownSite or Tile.CaveSite or Tile.DungeonSite or Tile.TownGate or Tile.StairsUp or Tile.StairsDown;

    void EnterPlace(Place p)
    {
        if (p.IsFinal && !AllTasksDone && !flags.Contains("slain:ogreking")) { SealedFalls(p); return; }   // Quests.cs
        if (IsleSealed(p)) return;   // the Shattered Isles' caves and dungeons open in a later update (GameIsles.cs)
        if (p.Kind == PlaceKind.Town)
        {
            var town = GetMap(p.Key);
            EnterMap(town, town.StartX, town.StartZ, 0);
            Log($"You enter {p.Name}.", White);
        }
        else
        {
            var lvl = GetMap(p.Key + "/L1");
            EnterMap(lvl, lvl.UpX, lvl.UpZ, OpenDir(lvl, lvl.UpX, lvl.UpZ));
        }
    }

    void LeaveToWorld(Place p)
    {
        EnterMap(GetMap("world"), p.X, p.Z, OpenDir(world, p.X, p.Z));
        Log($"You leave {p.Name}.", Gray);
    }

    void EnterBuilding(Building b)
    {
        var inside = GetMap($"{map.Key}/b{b.Index}");
        EnterMap(inside, inside.StartX, inside.StartZ, 0);
    }

    void ExitBuilding()
    {
        var parts = map.Key.Split('/');
        var town = GetMap(parts[0]);
        var b = town.Buildings[int.Parse(parts[1][1..])];
        EnterMap(town, b.DoorX, b.DoorZ + 1, 2);
    }

    void GoUp()
    {
        var p = map.Place!;
        if (map.Level <= 1) { LeaveToWorld(p); return; }
        var m = GetMap($"{p.Key}/L{map.Level - 1}");
        EnterMap(m, m.DownX, m.DownZ, OpenDir(m, m.DownX, m.DownZ));
    }

    void GoDown()
    {
        var p = map.Place!;
        var m = GetMap($"{p.Key}/L{map.Level + 1}");
        EnterMap(m, m.UpX, m.UpZ, OpenDir(m, m.UpX, m.UpZ));
    }

    // ------------------------------------------------------------------ game start / save / load

    void EnterTitle()
    {
        NetShutdown(); // leaving to the title ends any co-op game
        state = GameState.Title;
        dialog = null;
        seed = Hashing.Fnv("title") + 7;
        world = GenerateWorld(ref seed);
        cache.Clear(); deltas = new(); flags = new(); party.Clear(); shopSpent = new(); shopVisits = new(); ForgetHaggling();
        world.Enemies.Clear();
        var home = world.Places.First(p => p.IsHome);
        map = world;
        px = home.X; pz = home.Z; yaw = yawTarget = 0; pitch = pitchTarget = 0;
        posFrom = posTo = new Vector2(px, pz);
        fade = 1f;
        Sfx.SetAmbience(true);
    }

    /// <summary>Asks for the hero's class, then starts the adventure.</summary>
    void NewGame()
    {
        dialog = new Dialog
        {
            Title = "Choose your class",
            Lines =
            {
                "Warrior: the most health and defense, starts with an old sword. Gains extra health and defense as they level.",
                "Archer: starts with a hunting bow and 20 arrows. Arrows hit harder, and sharp eyes see further in the dark.",
                "Cleric: casts Heal (T) on themselves and every nearby companion. Starts with sturdy robes.",
                "Mage: the least health, but casts Firebolt (T), which ignores armor. Starts with a fire scroll.",
            },
            Options =
            {
                ("Warrior", () => StartNewGame(PartyClass.Warrior)),
                ("Archer", () => StartNewGame(PartyClass.Archer)),
                ("Cleric", () => StartNewGame(PartyClass.Cleric)),
                ("Mage", () => StartNewGame(PartyClass.Mage)),
            },
        };
    }

    void StartNewGame(PartyClass cls, int? fixedSeed = null)
    {
        seed = fixedSeed ?? rng.Next(1, int.MaxValue / 2);
        world = GenerateWorld(ref seed);
        cache.Clear(); deltas = new(); flags = new(); party.Clear(); shopSpent = new(); shopVisits = new(); ForgetHaggling();
        messages.Clear();

        hp = maxHp = 40; baseAtk = 4; baseDef = 0;
        level = 1; xp = 0; xpNext = 14;
        gold = 100; kills = 0; turn = 0;
        potions = 2; arrows = 0; fireScrolls = 0; thunderScrolls = 0; frostScrolls = 0; elixirs = 0;
        hasRecall = true; recallCooldown = 0;   // everyone sets out with a Scroll of Return to their home town
        hasBow = false; hasLantern = false;
        wardBonus = blessTurns = blessBonus = 0;
        bag.Clear(); extraBags.Clear();
        goods.Clear(); goods[Good.Bread] = 3; mealLeft = mealSecs = 0;   // a little bread for the road
        myGear = new Gear { Armor = GearItem.Basic("Tattered Tunic", Ware.Armor, 0) };
        playerClass = cls;
        abilityCooldown = 0;
        switch (cls)
        {
            case PartyClass.Warrior:
                hp = maxHp = 52; baseDef = 1;
                myGear.Weapon = GearItem.Basic("Old Sword", Ware.Weapon, 2, PartyClass.Warrior);
                break;
            case PartyClass.Archer:
                hasBow = true; arrows = 20;
                myGear.Weapon = GearItem.Basic("Hunting Knife", Ware.Weapon, 0);
                break;
            case PartyClass.Cleric:
                hp = maxHp = 38; baseDef = 1;
                myGear.Armor = GearItem.Basic("Sturdy Robes", Ware.Armor, 1, PartyClass.Cleric, PartyClass.Mage);
                myGear.Weapon = GearItem.Basic("Cudgel", Ware.Weapon, 0);
                break;
            case PartyClass.Mage:
                hp = maxHp = 30; baseAtk = 3;
                fireScrolls = 1;
                myGear.Weapon = GearItem.Basic("Walking Stick", Ware.Weapon, 0);
                break;
        }

        var home = world.Places.First(p => p.IsHome);
        var town = GetMap(home.Key);
        recallKey = home.Key; recallX = town.StartX; recallZ = town.StartZ;
        state = GameState.Playing;
        EnterMap(town, town.StartX, town.StartZ, 0);

        dialog = new Dialog
        {
            Title = "OgreFalls",
            Lines =
            {
                "Ogres have poured out of the caverns beneath Ogre Falls, on the eastern continent, and their King means to rule both lands.",
                "No ship will sail east without the Captain's Seal, and the Bandit Lord of the Old Keep has stolen it.",
                "Gather gold and gear, hire adventurers at the inns, and grow strong enough to face what waits in the east.",
                "The road is dangerous. You can only record your progress by resting at an inn.",
                cls switch
                {
                    PartyClass.Cleric => "As a cleric, press T to cast Heal on yourself and your companions.",
                    PartyClass.Mage => "As a mage, press T to cast Firebolt at whatever is in front of you.",
                    PartyClass.Archer => "As an archer, press Z to loose an arrow at whatever is in front of you.",
                    _ => "As a warrior, you fight up close. Walk into a foe to strike it.",
                },
            },
            Options = { ("Begin", null) },
        };
    }

    void SaveGame()
    {
        foreach (var m in cache.Values) m.PackExplored();
        var s = new SaveData
        {
            Seed = seed, Hp = hp, MaxHp = maxHp, BaseAtk = baseAtk, BaseDef = baseDef, Level = level, Xp = xp, XpNext = xpNext,
            Gold = gold, Kills = kills, Turn = turn, Potions = potions, Arrows = arrows, FireScrolls = fireScrolls,
            ThunderScrolls = thunderScrolls, FrostScrolls = frostScrolls, Elixirs = elixirs,
            HasRecall = hasRecall, RecallCooldown = recallCooldown, ExtraBags = extraBags.ToList(),
            Goods = goods.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value), HasBow = hasBow, HasLantern = hasLantern,
            MyGear = myGear, Bag = bag.ToList(), WardBonus = wardBonus,
            MapKey = map.Key, X = px, Z = pz, Dir = dir, RecallKey = recallKey, RecallX = recallX, RecallZ = recallZ,
            PlayerClass = playerClass,
            Flags = flags.ToList(), ShopSpent = shopSpent, ShopVisits = shopVisits, Party = party.Where(c => !c.Remote).ToList(), Deltas = deltas, // a co-op friend isn't saved
        };
        if (!Storage.Save(s)) Log("Could not write the save file!", Red);
    }

    void LoadGame()
    {
        var s = Storage.Load();
        if (s == null) { Log("No saved game found.", Gray); return; }
        seed = s.Seed;
        world = GenerateWorld(ref seed);
        cache.Clear();
        deltas = s.Deltas;
        flags = s.Flags.ToHashSet();
        if (flags.Contains("slain:ogreking")) FoundChart();   // saved after the Ogre King fell, before the Isles existed
        shopSpent = s.ShopSpent ?? new(); shopVisits = s.ShopVisits ?? new(); ForgetHaggling();
        party.Clear();
        party.AddRange(s.Party);
        messages.Clear();

        hp = s.Hp; maxHp = s.MaxHp; baseAtk = s.BaseAtk; baseDef = s.BaseDef; level = s.Level; xp = s.Xp; xpNext = s.XpNext;
        gold = s.Gold; kills = s.Kills; turn = s.Turn; potions = s.Potions; arrows = s.Arrows; fireScrolls = s.FireScrolls;
        thunderScrolls = s.ThunderScrolls; frostScrolls = s.FrostScrolls; elixirs = s.Elixirs;
        // Older saves counted bought recall scrolls; any of those become the one Scroll of Return.
        hasRecall = s.HasRecall || s.RecallScrolls > 0; recallCooldown = Math.Max(0, s.RecallCooldown);
        extraBags.Clear(); extraBags.AddRange((s.ExtraBags ?? new()).Take(MaxExtraBags));
        goods.Clear(); mealLeft = mealSecs = 0;
        foreach (var (name, n) in s.Goods ?? new())
            if (Enum.TryParse<Good>(name, out var g) && n > 0) goods[g] = n; hasBow = s.HasBow; hasLantern = s.HasLantern;
        wardBonus = s.WardBonus;
        if (s.MyGear != null) myGear = s.MyGear;
        else
        {
            // Saves from before the inventory stored gear as plain names and bonuses.
            myGear = new Gear
            {
                Weapon = s.WeaponName is "" ? null : GearItem.Basic(s.WeaponName, Ware.Weapon, s.WeaponBonus),
                Armor = s.ArmorName is "" ? null : GearItem.Basic(s.ArmorName, Ware.Armor, s.ArmorBonus),
                Shield = s.ShieldName is "" or "none" ? null : GearItem.Basic(s.ShieldName, Ware.Shield, s.ShieldBonus),
            };
        }
        bag.Clear();
        bag.AddRange(s.Bag);
        foreach (var c in party) c.MigrateLegacyGear();
        blessTurns = 0;
        recallKey = s.RecallKey; recallX = s.RecallX; recallZ = s.RecallZ;
        playerClass = s.PlayerClass;
        abilityCooldown = 0;

        state = GameState.Playing;
        dialog = null;
        EnterMap(GetMap(s.MapKey), s.X, s.Z, s.Dir);
        Log("You wake, rested, and set out once more.", Blue);
    }
}
