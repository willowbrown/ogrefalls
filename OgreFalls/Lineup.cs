using System.Numerics;
using Raylib_cs;

namespace OgreFalls;

/// <summary>
/// Testing aid: "OgreFalls --lineup people|monsters picture.png" starts a new game, stands every person (or every
/// monster) in rows on open ground, saves a picture of them to picture.png and quits. Used to compare how the
/// characters look (set OGREFALLS_CLASSIC=1 for the old figures). Nothing is saved to the player's game.
/// </summary>
partial class Game
{
    string? lineupOut;
    int lineupFrames;
    Vector3 lineupEye, lineupLook;

    static readonly string[] LineupPeople =
    {
        "warrior", "archer", "cleric", "mage", "villager", "villager2", "villager3", "innkeeper",
        "shopkeeper", "smith", "wizard", "priest", "ferryman", "witchdoctor", "swamphag", "lizardman",
        "bandit", "banditlord", "goblin", "hobgoblin", "orc", "zombie", "mummy", "skeleton",
    };

    void StartLineup(string set, string outPath)
    {
        StartNewGame(PartyClass.Warrior, int.TryParse(Environment.GetEnvironmentVariable("OGREFALLS_LINEUP_SEED"), out int ls) ? ls : 11);   // the same world every time, so pictures compare
        dialog = null;
        lineupOut = Path.GetFullPath(outPath);
        // A named set, or a comma-separated list of sprite keys (one row of up to eight looks best).
        var keys = set switch
        {
            "people" => LineupPeople.ToList(),
            "monsters" => Bestiary.Defs.Keys.Where(k => !LineupPeople.Contains(k)).ToList(),
            _ => set.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList(),
        };
        int cols = Math.Min(keys.Count, 8), rows = (keys.Count + cols - 1) / cols;
        float gap = 1.05f;

        // Open, walkable ground in town big enough for the rows, near where the game starts.
        // Always look for room for a full row of eight, so every group stands in the same spot.
        int needW = (int)MathF.Ceiling(8 * gap) + 2, needD = (int)MathF.Ceiling(rows * gap) + 2;
        int bx = px, bz = pz; bool found = false;
        for (int r = 0; r < 60 && !found; r++)
            for (int dz = -r; dz <= r && !found; dz++)
                for (int dx = -r; dx <= r && !found; dx++)
                {
                    int x0 = px + dx, z0 = pz + dz;
                    bool ok = z0 + needD + 6 < map.H;   // the camera stands about six squares in front: keep it inside the town
                    for (int z = z0; z < z0 + needD && ok; z++)
                        for (int x = x0; x < x0 + needW && ok; x++)
                            ok = x > 0 && z > 0 && x < map.W - 1 && z < map.H - 1 && map.Walkable(x, z)
                                 && !map.Props.Any(p => MathF.Abs(p.X - x) < 0.6f && MathF.Abs(p.Z - z) < 0.6f);
                    if (ok) { bx = x0; bz = z0; found = true; }
                }
        map.Npcs.Clear(); map.Enemies.Clear(); party.Clear();
        // Rows run along x; the front row (largest z) is nearest the camera, which looks towards -z.
        for (int i = 0; i < keys.Count; i++)
        {
            float x = bx + 1f + (8 - cols) * gap / 2 + (i % cols) * gap + gap / 2, z = bz + 1f + (rows - 1 - i / cols) * gap + gap / 2;
            var pos = new Vector2(x, z);
            if (Bestiary.Defs.TryGetValue(keys[i], out var def))
            {
                var e = Bestiary.Make(def, (int)x, (int)z, 0);
                e.From = e.To = pos; e.NetGoal = pos;
                map.Enemies.Add(e);
            }
            else map.Npcs.Add(new Npc { Name = keys[i], Sprite = keys[i], X = (int)x, Z = (int)z, From = pos, To = pos });
        }
        float cx = bx + 1f + 8 * gap / 2, depth = rows * gap;
        lineupLook = new Vector3(cx, 0.45f, bz + 1f + depth * 0.5f);
        lineupEye = new Vector3(cx, 0.95f + depth * 0.5f, bz + 1f + depth + 0.8f + 8 * gap * 0.5f);
        float zoom = float.TryParse(Environment.GetEnvironmentVariable("OGREFALLS_LINEUP_ZOOM"), out float z1) ? z1 : 0.9f;
        lineupEye = lineupLook + (lineupEye - lineupLook) * zoom;
        // The world is drawn around the player, so the player stands (unseen: camDist below 0.5 hides them) in the middle.
        px = (int)cx; pz = (int)lineupLook.Z;
        posFrom = posTo = new Vector2(px, pz);
        camDist = 0.4f;
        if (!found) Console.Error.WriteLine("lineup: no open ground big enough; the picture may be blocked");
    }

    /// <summary>Replaces the follow camera while the lineup is on.</summary>
    void LineupCamera()
    {
        if (lineupOut == null) return;
        camPos = lineupEye;
        camFwd = Vector3.Normalize(lineupLook - lineupEye);
        camFlat = Vector3.Normalize(new Vector3(camFwd.X, 0, camFwd.Z));
        cam = new Camera3D { Position = camPos, Target = lineupLook, Up = Vector3.UnitY, FovY = 55f, Projection = CameraProjection.Perspective };
    }

    /// <summary>Instead of playing: let the idle animations run a moment, then save the picture and quit.</summary>
    void LineupTick(float dt)
    {
        time += dt;
        fade = 0f;
        if (++lineupFrames < 45) return;
        var img = Raylib.LoadImageFromTexture(frame.Texture);
        Raylib.ImageFlipVertical(ref img);
        Raylib.ExportImage(img, lineupOut!);
        Raylib.UnloadImage(img);
        quit = true;
    }

    // ---- "OgreFalls --showcase picture" : a real fight, photographed while it plays.
    string? showcaseOut;
    float showcaseStart;
    int showcaseShots;

    /// <summary>
    /// Testing aid: a new warrior with an archer, a cleric and a mage, and a few monsters charging in. The game then
    /// plays by itself for a few seconds (nobody touches the controls) and saves pictures picture-1.png, -2, -3.
    /// </summary>
    void StartShowcase(string outPath)
    {
        StartNewGame(PartyClass.Warrior, 11);
        dialog = null;
        showcaseOut = Path.GetFullPath(outPath);
        // Out of town, on the road: the overworld beside the home town.
        var home = world.Places.First(p => p.IsHome);
        EnterMap(GetMap("world"), home.X, home.Z, OpenDir(world, home.X, home.Z));
        dialog = null;
        foreach (var (cls, name) in new[] { (PartyClass.Archer, "Wren"), (PartyClass.Cleric, "Mira"), (PartyClass.Mage, "Tobin") })
        {
            var c = Party.Make(cls, name, false);
            c.X = px; c.Z = pz; c.From = c.To = new Vector2(px, pz);
            party.Add(c);
        }
        map.Enemies.Clear();
        var fwd = new Vector2(LookDir(yaw, 0f).X, LookDir(yaw, 0f).Z);
        var side = new Vector2(-fwd.Y, fwd.X);
        int n = 0;
        foreach (var key in new[] { "goblin", "wolf", "skeleton", "orc" })
            for (float d = 4f; d < 9f; d += 0.5f)
            {
                var at = new Vector2(px, pz) + fwd * d + side * (n - 1.5f) * 1.2f;
                if (!map.Walkable((int)MathF.Round(at.X), (int)MathF.Round(at.Y))) continue;
                var e = Bestiary.Make(Bestiary.Defs[key], (int)MathF.Round(at.X), (int)MathF.Round(at.Y), 0);
                e.From = e.To = e.NetGoal = at; e.Awake = true; e.Live = true;
                map.Enemies.Add(e);
                n++;
                break;
            }
        showcaseStart = -1f;
    }

    void ShowcaseTick()
    {
        if (showcaseOut == null) return;
        dialog = null;
        if (showcaseStart < 0) showcaseStart = time;
        float t = time - showcaseStart;
        if (showcaseShots < 3 && t > 1.2f + showcaseShots * 0.9f)
        {
            showcaseShots++;
            var img = Raylib.LoadImageFromTexture(frame.Texture);
            Raylib.ImageFlipVertical(ref img);
            Raylib.ExportImage(img, Path.ChangeExtension(showcaseOut, null) + "-" + showcaseShots + ".png");
            Raylib.UnloadImage(img);
        }
        if (showcaseShots >= 3) quit = true;
    }

    // ---- "OgreFalls --bosstest <boss> picture" and "OgreFalls --shoptest": check the smart bosses and shopkeepers.
    static bool echoLog;     // testing: every message also goes to the console
    string? bossTestOut;
    Enemy? bossTestFoe;
    float bossTestStart = -1f;
    int bossTestStep;

    /// <summary>
    /// Testing aid: a sturdy warrior and three companions on the road, with the given boss in front of them. Sound is
    /// off. Every two and a half seconds the boss loses an eighth of its health, so it goes through all its moods;
    /// every message is printed, and a picture is saved before each blow (picture-1.png, -2...). Then it quits.
    /// </summary>
    void StartBossTest(string key, string outPath)
    {
        echoLog = true;
        Sfx.SetMode(2);   // silent, and not saved
        StartShowcase(outPath);
        showcaseOut = null;   // this test takes its own pictures
        bossTestOut = Path.GetFullPath(outPath);
        level = 15; maxHp = hp = 5000; baseDef = 4;
        foreach (var c in party) { c.MaxHp = c.Hp = 3000; }
        if (key == "oldgnasher")
        {
            // He lives in the sea off Gnasher's Reach (GameGnasher.cs): stand a few steps back from the water, facing it.
            flags.Add("slain:ogreking"); FoundChart(); flags.Add("isles");
            var r = GnasherReach;
            EnterMap(world, r.X, r.Z, 0);
            var g = world.Enemies.First(e => e.Def.Key == "oldgnasher");
            world.Enemies.RemoveAll(e => e != g);
            var back = Vector2.Normalize(Me - g.To);
            var spot = Me;
            for (float b = 2.5f; b >= 0; b -= 0.5f)
                if (world.Walkable((int)MathF.Round(Me.X + back.X * b), (int)MathF.Round(Me.Y + back.Y * b))) { spot = Me + back * b; break; }
            posTo = posFrom = spot; (px, pz) = TileOf(spot);
            yaw = yawTarget = MathF.Atan2(g.To.X - spot.X, -(g.To.Y - spot.Y)) * 180f / MathF.PI;
            foreach (var c in party) { c.From = c.To = spot - back * 0.8f; (c.X, c.Z) = TileOf(c.To); }
            g.Awake = true; g.Live = true;
            bossTestFoe = g;
            return;
        }
        map.Enemies.Clear();
        var fwd = new Vector2(LookDir(yaw, 0f).X, LookDir(yaw, 0f).Z);
        for (float d = 3.5f; d < 9f; d += 0.5f)
        {
            var at = new Vector2(px, pz) + fwd * d;
            if (!map.Walkable((int)MathF.Round(at.X), (int)MathF.Round(at.Y))) continue;
            var e = Bestiary.Make(Bestiary.Defs[key], (int)MathF.Round(at.X), (int)MathF.Round(at.Y), 0);
            e.From = e.To = e.NetGoal = at; e.Live = true;
            map.Enemies.Add(e);
            bossTestFoe = e;
            break;
        }
        if (bossTestFoe == null) { Console.WriteLine("bosstest: no room for the boss"); quit = true; }
    }

    // ---- "OgreFalls --snap <class> picture.png": a clean picture for the website.
    string? snapOut;
    int snapFrames;
    bool snapNoHud;

    /// <summary>
    /// Testing aid: a new game as the given class (warrior, archer, cleric or mage), standing in the home town, and a
    /// picture after a moment. Settings, all optional: OGREFALLS_SNAP_SEED (the world), OGREFALLS_SNAP_X / _Z (squares
    /// from where you start), OGREFALLS_SNAP_YAW (which way you face, in degrees; 0 = north), OGREFALLS_SNAP_CAM
    /// (camera distance), OGREFALLS_SNAP_HUD=0 (no panel). Sound is off; nothing is saved.
    /// </summary>
    void StartSnap(string cls, string outPath)
    {
        static float Env(string name, float fallback) => float.TryParse(Environment.GetEnvironmentVariable(name), System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : fallback;
        Sfx.SetMode(2);
        var pc = Enum.TryParse<PartyClass>(cls, true, out var c) ? c : PartyClass.Warrior;
        StartNewGame(pc, (int)Env("OGREFALLS_SNAP_SEED", 11));
        dialog = null;
        foreach (var b in map.Buildings)   // where things are, from where you start (to help choose a spot)
            Console.WriteLine($"snap: {b.Kind} door at {b.DoorX - px},{b.DoorZ - pz}");
        px += (int)Env("OGREFALLS_SNAP_X", 0); pz += (int)Env("OGREFALLS_SNAP_Z", 0);
        posFrom = posTo = new Vector2(px, pz);
        yaw = yawTarget = Env("OGREFALLS_SNAP_YAW", yaw);
        camDist = Env("OGREFALLS_SNAP_CAM", camDist);
        // Townsfolk stand still, and none stand right in front of the camera.
        var me = new Vector2(px, pz);
        map.Npcs.RemoveAll(n => n.Wanders && Vector2.Distance(n.To, me) < 5f);
        foreach (var n in map.Npcs) n.Wanders = false;
        snapNoHud = Environment.GetEnvironmentVariable("OGREFALLS_SNAP_HUD") == "0";
        if (Environment.GetEnvironmentVariable("OGREFALLS_SNAP_WORLD") == "1")   // talk to a villager, then step out onto the world map with the map open
        {
            var home = map.Place!;
            GuideLine(map.Npcs.First(n => n.Role == NpcRole.Villager));
            EnterMap(world, home.X, home.Z + 1, 0);
            showMap = true;
        }
        snapOut = Path.GetFullPath(outPath);
    }

    void BossTestTick()
    {
        if (snapOut != null)
        {
            dialog = null;
            messages.Clear();
            if (++snapFrames == 60)
            {
                var pic = Raylib.LoadImageFromTexture(frame.Texture);
                Raylib.ImageFlipVertical(ref pic);
                Raylib.ExportImage(pic, snapOut);
                Raylib.UnloadImage(pic);
                quit = true;
            }
        }
        if (shopShotOut != null && ++shopShotFrames == 30)
        {
            var shot = Raylib.LoadImageFromTexture(frame.Texture);
            Raylib.ImageFlipVertical(ref shot);
            Raylib.ExportImage(shot, shopShotOut);
            Raylib.UnloadImage(shot);
            quit = true;
        }
        if (bossTestOut == null || bossTestFoe == null) return;
        dialog = null;
        hp = Math.Max(hp, 1000);   // the test is about the boss, so you don't die
        if (bossTestStart < 0) bossTestStart = time;
        float t = time - bossTestStart;
        if (t < 1.5f + bossTestStep * 2.5f) return;
        bossTestStep++;
        var img = Raylib.LoadImageFromTexture(frame.Texture);
        Raylib.ImageFlipVertical(ref img);
        Raylib.ExportImage(img, Path.ChangeExtension(bossTestOut, null) + "-" + bossTestStep + ".png");
        Raylib.UnloadImage(img);
        var e = bossTestFoe;
        Console.WriteLine($"[t={t:0.0}] {e.Name}: health {e.Hp}/{e.MaxHp}, phase {e.Phase}, foes {map.Enemies.Count}, " +
                          $"you {hp}, party {string.Join(", ", party.Select(c => $"{c.Name} {c.Hp}"))}");
        if (!map.Enemies.Contains(e) || bossTestStep >= 9) { quit = true; return; }
        HurtEnemy(e, Math.Min(e.Hp - 1, e.MaxHp / 8), "Test blow on", White, true);
        if (bossTestStep == 8) HurtEnemy(e, e.Hp, "The final test blow on", White, true);
    }

    /// <summary>Testing aid: what the shopkeepers in the first town say to you in different situations. Prints and quits.</summary>
    string? shopShotOut;
    int shopShotFrames;

    void StartShopTest(string? outPath = null)
    {
        echoLog = true;
        StartNewGame(PartyClass.Warrior, 11);
        dialog = null;
        var town = map;
        Npc Keeper(BuildingKind kind)
        {
            var b = town.Buildings.First(b => b.Kind == kind);
            return GetMap($"{town.Key}/b{b.Index}").Npcs.First(n => n.Shop == kind);
        }
        void Show(string title)
        {
            Console.WriteLine($"--- {title}");
            if (dialog == null) { Console.WriteLine("(no dialog)"); return; }
            Console.WriteLine($"[{dialog.Title}]");
            foreach (var l in dialog.Lines) Console.WriteLine("  " + l);
            for (int i = 0; i < dialog.Options.Count; i++) Console.WriteLine($"  [{(i + 1) % 10}] {dialog.Options[i].Label}");
        }
        var arms = Keeper(BuildingKind.Weapons);
        gold = 120;
        ShopDialog(arms, fresh: true); Show("Weaponsmith, first visit, 120 gold");
        gold = 400;
        ShopDialog(arms, fresh: true); Show("Weaponsmith, second visit, 400 gold");
        var axe = dialog!.Options.First(o => o.Label.StartsWith("Broadsword"));
        axe.Act!();
        dialog!.Options.Last().Act?.Invoke();   // keep it in the bag
        Console.WriteLine($"gold after buying: {gold}, spent here: {shopSpent.GetValueOrDefault(ShopKey(arms))}");
        flags.Add("slain:spiderqueen"); flags.Add("slain:banditlord"); flags.Add("seal");
        hp = maxHp / 5; gold = 15;
        ShopDialog(arms, fresh: true); Show("Weaponsmith: badly hurt, 15 gold, two bosses slain");
        gold = 1000;
        foreach (var _ in Enumerable.Range(0, 1)) Haggle(arms);
        Show("after haggling");
        var shop = Keeper(BuildingKind.General);
        potions = 0;
        ShopDialog(shop, fresh: true); Show("General store, no potions");
        var temple = Keeper(BuildingKind.Temple);
        ShopDialog(temple, fresh: true); Show("Temple, badly hurt");
        SellMenu(arms, 0); Show("Selling to the weaponsmith");
        if (outPath != null)
        {
            // Leave the weaponsmith talking on screen and take a picture of it (BossTestTick).
            hp = maxHp; gold = 450; potions = 3; echoLog = false;
            ForgetHaggling();
            ShopDialog(arms, fresh: true);
            shopShotOut = Path.GetFullPath(outPath);
            return;
        }
        quit = true;
    }

    /// <summary>Testing aid: "--bagtest picture" fills the bag with a bit of everything, opens it and takes a picture.</summary>
    void StartBagTest(string outPath, bool big = false)
    {
        StartNewGame(PartyClass.Warrior, 11);
        dialog = null;
        potions = 27; elixirs = 3; fireScrolls = 5; thunderScrolls = 2; arrows = 140;
        recallCooldown = RecallCooldownSecs / 3;
        if (big) extraBags.AddRange(new[] { 32, 32, 32, 32 }); else extraBags.Add(8);   // "big": four Merchant's Trunks
        goods[Good.Apple] = 6; goods[Good.Bread] = 23; goods[Good.RoastMeat] = 2;
        foreach (var gem in Gems) goods[gem] = 1 + (int)gem % 3;
        // A meal heals bit by bit: print the health over its ten seconds.
        hp = maxHp - 30;
        Eat(Good.Bread);
        var seen = new List<int> { hp };
        for (int i = 0; i < MealSecs + 2; i++) { DigestTick(); seen.Add(hp); }
        Console.WriteLine($"meal of {MealHeal(Good.Bread)}: hp {string.Join(" ", seen)} / {maxHp}; bread left {Count(Good.Bread)}");
        var west = world.Places.First(p => p.IsHome);
        var east = world.Places.FirstOrDefault(p => p.Continent == 1) ?? west;
        foreach (var t in new[] { west, east })
            foreach (var k in new[] { BuildingKind.Weapons, BuildingKind.Armor, BuildingKind.Magic })
                foreach (var s in Shops.Stock(k, t).Where(s => s.Ware is Ware.Weapon or Ware.Armor or Ware.Shield))
                    if (BagFree > 0 && bag.All(b => b.Name != s.Name)) bag.Add(GearItem.From(s));
        InventoryMenu();
        shopShotOut = Path.GetFullPath(outPath);
    }
}
