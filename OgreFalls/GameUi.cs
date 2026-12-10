using System.Numerics;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>HUD, party panel, minimap, dialogs and full-screen menus.</summary>
partial class Game
{
    static void Text(string s, int x, int y, int size, Color c)
    {
        Raylib.DrawText(s, x + 2, y + 2, size, C(0, 0, 0, c.A));
        Raylib.DrawText(s, x, y, size, c);
    }

    static void TextCentered(string s, int cx, int y, int size, Color c) =>
        Text(s, cx - Raylib.MeasureText(s, size) / 2, y, size, c);

    static void Bar(int x, int y, int w, int h, float frac, Color fill, string label, int font = 16)
    {
        Raylib.DrawRectangle(x - 2, y - 2, w + 4, h + 4, C(0, 0, 0));
        Raylib.DrawRectangle(x, y, w, h, C(45, 35, 35));
        Raylib.DrawRectangle(x, y, (int)(w * Math.Clamp(frac, 0f, 1f)), h, fill);
        if (label.Length > 0) Text(label, x + 5, y + (h - font) / 2, font, White);
    }

    static List<string> Wrap(string text, int size, int width)
    {
        var lines = new List<string>();
        string cur = "";
        foreach (var word in text.Split(' '))
        {
            string next = cur.Length == 0 ? word : cur + " " + word;
            if (Raylib.MeasureText(next, size) > width && cur.Length > 0) { lines.Add(cur); cur = word; }
            else cur = next;
        }
        if (cur.Length > 0) lines.Add(cur);
        return lines;
    }

    void DrawUi()
    {
        // Menu buttons are collected while drawing and clicked on the next frame.
        lastButtons = buttons.ToList();
        buttons.Clear();
        optionRects.Clear();
        gridRects.Clear();
        if (state == GameState.Title)
        {
            DrawTitle();
            DrawDialog(); // the class choice appears over the title
            DrawPrompt();
            DrawPadPage();
            return;
        }
        DrawQuestMarks();   // Quests.cs
        DrawEnemyLabels();
        DrawFloats();
        if (hurtFlash > 0) Raylib.DrawRectangle(0, 0, ScreenW, ScreenH, C(200, 0, 0, (int)(hurtFlash / 0.35f * 90)));
        DrawHud();
        DrawCrosshair();
        if (state == GameState.Playing && dialog == null) DrawHoverTip();
        if (state == GameState.Dead) DeadScreen();
        if (state == GameState.Won) WonScreen();
        DrawCoopStatus();
        DrawDialog();
        DrawPrompt();
        DrawPadPage();
    }

    bool OnScreen(Vector3 p, out Vector2 screen)
    {
        screen = default;
        if (Vector3.Dot(p - camPos, camFwd) < 0.2f) return false;
        screen = Raylib.GetWorldToScreenEx(p, cam, ScreenW, ScreenH);
        return true;
    }

    /// <summary>Level tags over nearby foes, coloured by how dangerous they are for you.</summary>
    void DrawEnemyLabels()
    {
        foreach (var e in map.Enemies)
        {
            if (Dist(e.X, e.Z, px, pz) > 6 || !map.LineOfSight(px, pz, e.X, e.Z) || Submerged(e)) continue;
            var p2 = Vector2.Lerp(e.From, e.To, Ease(enemyAnim));
            if (!OnScreen(new Vector3(p2.X, Math.Min(1.05f, e.Def.Size + 0.12f), p2.Y), out var s)) continue;
            int diff = e.Level - level;
            var c = diff <= -3 ? Gray : diff <= 0 ? Green : diff <= 2 ? GoldC : Red;
            TextCentered($"Lv {e.Level} {e.Name}", (int)s.X, (int)s.Y - 18, 16, c);
            if (e.Hp < e.MaxHp) Bar((int)s.X - 30, (int)s.Y, 60, 5, e.Hp / (float)e.MaxHp, C(200, 50, 40), "");
        }
    }

    void DrawFloats()
    {
        foreach (var f in floats)
        {
            if (!OnScreen(f.Pos, out var s)) continue;
            var c = f.Color;
            c.A = (byte)(Math.Clamp(f.Life / 0.6f, 0f, 1f) * 255);
            TextCentered(f.Text, (int)s.X, (int)s.Y, 28, c);
        }
    }

    void DrawHud()
    {
        const int panelH = 96;
        int py = ScreenH - panelH;
        Raylib.DrawRectangle(0, py, ScreenW, panelH, C(14, 11, 16, 235));
        Raylib.DrawRectangle(0, py, ScreenW, 3, C(140, 90, 40));

        Bar(20, py + 14, 260, 24, hp / (float)maxHp, C(175, 32, 32), $"HP {hp}/{maxHp}");
        Bar(20, py + 54, 260, 16, xp / (float)xpNext, C(60, 110, 210), $"Lv {level} {playerClass}   XP {xp}/{xpNext}");

        Text($"ATK {Attack}{(blessTurns > 0 ? "*" : "")}  DEF {Defense}", 300, py + 12, 20, White);
        Text($"Gold {gold}", 300, py + 40, 20, GoldC);
        Text(EmberKeys > 0 ? $"Ember Keys {EmberKeys}/3" : flags.Contains("chart") ? "Sea Chart" : flags.Contains("seal") ? "Captain's Seal" : "", 300, py + 66, 16, GoldC);
        Text($"Potions {potions} (F)", 490, py + 12, 20, Green);
        Text($"Elixirs {elixirs} (G)", 490, py + 40, 20, Green);
        if (playerClass == PartyClass.Mage && !IsGuest)
            Text(time < boltReadyAt ? "Firebolt (T): ..." : "Firebolt (T): ready", 490, py + 68, 16, time < boltReadyAt ? Gray : Purple);
        else if (AbilityName != "")
            Text(abilityCooldown > 0 ? $"{AbilityName} (T): {abilityCooldown}" : $"{AbilityName} (T): ready", 490, py + 68, 16, abilityCooldown > 0 ? Gray : Purple);
        Text(hasBow ? $"Arrows {arrows} (Z)" : "No bow", 680, py + 12, 20, hasBow ? White : Gray);
        Text(frostScrolls > 0 ? $"Fire {fireScrolls} (X)  Thunder {thunderScrolls} (C)  Frost {frostScrolls} (Q)" : $"Fire {fireScrolls} (X)   Thunder {thunderScrolls} (C)", 680, py + 42, 16, Orange);
        bool recallReady = hasRecall && recallCooldown == 0;
        Text(!hasRecall ? "Return: none" : recallReady ? "Return (R): ready" : $"Return (R): {RecallWait}", 680, py + 66, 16, recallReady ? Purple : Gray);

        // Key hints, moved left just enough that the longest line fits on screen.
        string k1 = "WASD move  Mouse look  L-click attack", k2 = "R-click/T skill  E talk/use  Tab pointer",
               k3 = "B bag  P party  M map  Esc menu", k4 = $"V sound: {Sfx.ModeName}   -/= volume {Sfx.Volume}%";
        int kw = Math.Max(Raylib.MeasureText(k1, 15), Math.Max(Raylib.MeasureText(k2, 14), Math.Max(Raylib.MeasureText(k3, 14), Raylib.MeasureText(k4, 14))));
        int kx = Math.Min(1000, ScreenW - 14 - kw);
        Text(k1, kx, py + 10, 15, Gray);
        Text(k2, kx, py + 31, 14, Gray);
        Text(k3, kx, py + 52, 14, Gray);
        Text(k4, kx, py + 73, 14, Sfx.MusicOn ? Gray : C(200, 170, 110));

        // Location and danger
        string where = map == world ? $"The Wilds  -  danger level {WorldGen.DangerAt(world, px, pz)}"
            : map.Style is MapStyle.Cave or MapStyle.Dungeon ? $"{map.Name}  -  danger level {map.Tier}" : map.Name;
        int ww = Raylib.MeasureText(where, 20) + 70;
        Raylib.DrawRectangle(ScreenW / 2 - ww / 2, 8, ww, 34, C(0, 0, 0, 150));
        Text(Dirs.Names8[dir8], ScreenW / 2 - ww / 2 + 8, 13, 24, GoldC);
        Text(where, ScreenW / 2 - ww / 2 + 50, 15, 20, White);

        var boss = map.Enemies.FirstOrDefault(e => e.Has(Trait.Boss) && e.Awake);
        if (boss != null)
            Bar(ScreenW / 2 - 230, py - 40, 460, 22, boss.Hp / (float)boss.MaxHp, C(220, 90, 20), $"{boss.Name}  {Math.Max(0, boss.Hp)}/{boss.MaxHp}");

        // Party. Companions (and a co-op friend) always share your level, so one badge above the names says it for everyone.
        int y = py - 12 - party.Count * 30;
        string lv = party.Count > 0 ? $"Party level {level}" : $"Level {level}";
        int lw = Raylib.MeasureText(lv, 22) + 20;
        Raylib.DrawRectangle(12, y - 36, lw, 32, C(0, 0, 0, 150));
        Raylib.DrawRectangle(12, y - 36, 4, 32, GoldC);
        Text(lv, 24, y - 31, 22, GoldC);
        foreach (var c in party)
        {
            Raylib.DrawRectangle(12, y - 2, 230, 28, C(0, 0, 0, 130));
            Text($"{c.Name} ({c.Class})", 18, y, 14, c.Hurt > 0 ? Red : White);
            Bar(18, y + 16, 216, 7, c.Hp / (float)c.MaxHp, c.Hp * 3 < c.MaxHp ? C(220, 60, 40) : C(70, 170, 70), "");
            y += 30;
        }

        int my = 50;
        foreach (var m in messages)
        {
            var c = m.Color;
            c.A = (byte)(Math.Clamp(1f - (m.Age - 6f) / 2f, 0.35f, 1f) * 255);
            Text(m.Text, 14, my, 18, c);
            my += 22;
        }

        if (showMap) DrawMinimap();
    }

    static Color MapColor(Tile t) => t switch
    {
        Tile.Ocean => C(28, 56, 112),
        Tile.Water => C(60, 110, 180),
        Tile.Grass => C(80, 140, 60),
        Tile.Forest => C(38, 92, 44),
        Tile.Sand => C(204, 188, 132),
        Tile.Swamp => C(78, 92, 60),
        Tile.Desert => C(214, 176, 110),
        Tile.Snow => C(232, 238, 246),
        Tile.Tundra => C(128, 130, 92),
        Tile.Jungle => C(28, 110, 48),
        Tile.Ash => C(78, 72, 70),
        Tile.Lava => C(240, 110, 30),
        Tile.Volcano => C(60, 40, 36),
        Tile.Mountain => C(124, 118, 112),
        Tile.Road => C(160, 128, 84),
        Tile.Bridge or Tile.Dock => C(130, 90, 50),
        Tile.TownSite or Tile.CaveSite or Tile.DungeonSite => C(250, 222, 90),
        Tile.Cobble => C(140, 135, 125),
        Tile.TownWall => C(96, 64, 38),
        Tile.HouseWall => C(186, 90, 62),
        Tile.HouseDoor or Tile.TownGate or Tile.ExitDoor => C(240, 200, 90),
        Tile.TownTree => C(46, 100, 50),
        Tile.WoodFloor => C(150, 105, 65),
        Tile.Plaster => C(200, 185, 160),
        Tile.CaveFloor => C(124, 108, 92),
        Tile.CaveWall => C(66, 56, 48),
        Tile.DungeonFloor or Tile.TrapHidden => C(132, 126, 118),
        Tile.Door or Tile.DoorOpen => C(185, 115, 50),
        Tile.TrapShown => C(170, 50, 45),
        Tile.StairsUp or Tile.StairsDown => C(245, 200, 70),
        _ => C(80, 70, 60),
    };

    // The map: M shows it in the corner, M again makes it big, M again hides it. [ and ] (or the mouse wheel with
    // the pointer over the map, or any time on the big map) zoom in and out. The view follows you.
    bool bigMap;
    static readonly int[] MapZooms = { 2, 3, 4, 5, 6, 8, 10, 12, 16, 20, 24 };
    // Zoom step for: the world in the corner, other maps in the corner, the world big, other maps big.
    readonly int[] mapZoom = { 2, 5, 5, 7 };
    Rectangle mapRect;

    int MapZoomSlot => (bigMap ? 2 : 0) + (map == world ? 0 : 1);

    /// <summary>M (or the controller's map button): corner map, big map, no map.</summary>
    void CycleMap()
    {
        if (!showMap) { showMap = true; bigMap = false; }
        else if (!bigMap) bigMap = true;
        else { showMap = false; bigMap = false; }
    }

    void ZoomMap(int steps)
    {
        int slot = MapZoomSlot;
        mapZoom[slot] = Math.Clamp(mapZoom[slot] + steps, 0, MapZooms.Length - 1);
    }

    /// <summary>True if the mouse wheel should zoom the map rather than the camera.</summary>
    bool WheelOnMap() => showMap && (bigMap || (!cursorHidden && Raylib.CheckCollisionPointRec(Raylib.GetMousePosition(), mapRect)));

    void MapKeys()
    {
        if (!showMap) return;
        if (Raylib.IsKeyPressed(KeyboardKey.RightBracket)) ZoomMap(1);
        if (Raylib.IsKeyPressed(KeyboardKey.LeftBracket)) ZoomMap(-1);
    }

    void DrawMinimap()
    {
        int cs = MapZooms[mapZoom[MapZoomSlot]];
        // The world map shows one part at a time: the two old continents, or the Shattered Isles when you're there.
        int xs = 0, xe = map.W;
        if (map == world) { bool isles = WorldGen.ContinentOf(px) == 2; xs = isles ? WorldGen.MainW : 0; xe = isles ? map.W : WorldGen.MainW; }

        // The window: big in the middle of the screen, or in the top right corner; never bigger than the map.
        int maxW = bigMap ? ScreenW - 120 : 420, maxH = bigMap ? ScreenH - 96 - 90 : 300;
        int vw = Math.Min(maxW, (xe - xs) * cs), vh = Math.Min(maxH, map.H * cs);
        int wx = bigMap ? (ScreenW - vw) / 2 : ScreenW - vw - 14, wy = bigMap ? 60 : 54;
        mapRect = new Rectangle(wx - 5, wy - 5, vw + 10, vh + 10);

        // Which part of the map is in view: centred on you, but not past the map's edges.
        float camX = Math.Clamp(px + 0.5f - vw / 2f / cs, xs, xe - vw / (float)cs);
        float camZ = Math.Clamp(pz + 0.5f - vh / 2f / cs, 0, map.H - vh / (float)cs);
        Raylib.DrawRectangleRec(mapRect, C(0, 0, 0, bigMap ? 200 : 170));
        Raylib.DrawRectangleLinesEx(mapRect, 1, C(140, 110, 70, 200));

        // A square of the map in screen space, cut to the window.
        void Cell(float x, float z, float size, Color col, float grow = 0)
        {
            float sx = wx + (x - camX) * cs - grow, sz = wy + (z - camZ) * cs - grow, w = size + grow * 2;
            float l = Math.Max(sx, wx), t = Math.Max(sz, wy), r = Math.Min(sx + w, wx + vw), b = Math.Min(sz + w, wy + vh);
            if (r > l && b > t) Raylib.DrawRectangleRec(new Rectangle(l, t, r - l, b - t), col);
        }
        bool InView(float x, float z) => x + 1 >= camX && x <= camX + vw / (float)cs && z + 1 >= camZ && z <= camZ + vh / (float)cs;

        int tx0 = Math.Max(xs, (int)camX), tx1 = Math.Min(xe - 1, (int)(camX + vw / (float)cs));
        int tz0 = Math.Max(0, (int)camZ), tz1 = Math.Min(map.H - 1, (int)(camZ + vh / (float)cs));
        for (int z = tz0; z <= tz1; z++)
            for (int x = tx0; x <= tx1; x++)
                if (map.Explored[x, z]) Cell(x, z, cs, MapColor(map.T[x, z]));

        int mark = Math.Max(1, cs / 3);
        if (map == world)
            foreach (var p in world.Places)
                if (p.X >= xs && p.X < xe && InView(p.X, p.Z) && (world.Explored[p.X, p.Z] || flags.Contains("told:" + p.Key)))
                    Cell(p.X, p.Z, cs, p.Kind == PlaceKind.Town ? White : Orange, mark);
        // The place townsfolk sent you to: a blinking gold ring.
        if (map == world && MarkedGoal() is { } goal && goal.X >= xs && goal.X < xe && InView(goal.X, goal.Z) && (int)(Raylib.GetTime() * 2.5) % 2 == 0)
            Raylib.DrawRectangleLinesEx(new Rectangle(wx + (goal.X - camX) * cs - 5, wy + (goal.Z - camZ) * cs - 5, cs + 10, cs + 10), 2, GoldC);

        foreach (var e in map.Enemies)
            if (Dist(e.X, e.Z, px, pz) <= 8 && map.LineOfSight(px, pz, e.X, e.Z) && !Submerged(e))
                Cell(e.X, e.Z, cs, e.Has(Trait.Boss) ? Orange : Red);
        foreach (var c in party)
            Cell(c.X, c.Z, cs, C(120, 230, 120));
        if (IsGuest && joined) Cell(MathF.Round(hostTo.X), MathF.Round(hostTo.Y), cs, C(255, 255, 255), 1); // the leader

        // The names of the places you know: every place on the big map, just the towns on the small one.
        if (map == world && (!bigMap || cs >= 4))
            foreach (var p in world.Places)
                if ((bigMap || p.Kind == PlaceKind.Town) && p.X >= xs && p.X < xe && InView(p.X, p.Z) && (world.Explored[p.X, p.Z] || flags.Contains("told:" + p.Key)))
                {
                    int fs = bigMap ? 14 : 12;
                    int lx = (int)(wx + (p.X - camX) * cs + cs + 4), ly = (int)(wy + (p.Z - camZ) * cs + cs / 2f - fs / 2f);
                    if (lx < wx + vw - 20 && ly > wy && ly < wy + vh - fs)
                    {
                        Text(p.Name, lx + 1, ly + 1, fs, C(0, 0, 0, 200));
                        Text(p.Name, lx, ly, fs, p.Kind == PlaceKind.Town ? White : Orange);
                    }
                }

        var center = new Vector2(wx + (px - camX) * cs + cs / 2f, wy + (pz - camZ) * cs + cs / 2f);
        float yr = yaw * MathF.PI / 180f;
        var f = new Vector2(MathF.Sin(yr), -MathF.Cos(yr)); // points exactly where you're looking
        var side = new Vector2(-f.Y, f.X);
        float s = Math.Clamp(cs * 0.9f, 4f, 9f);
        var a = center + f * s * 1.4f;
        var b = center - f * s + side * s;
        var c2 = center - f * s - side * s;
        Raylib.DrawTriangle(a, b, c2, C(255, 240, 120));
        Raylib.DrawTriangle(a, c2, b, C(255, 240, 120));

        string help = padActive ? "Map button: bigger / hide" : "[ ] or wheel: zoom    M: " + (bigMap ? "hide" : "bigger");
        Text(help, wx, wy + vh + 8, 14, C(200, 200, 200, 200));
    }

    void DrawDialog()
    {
        if (dialog == null) return;
        const int w = 920, pad = 22, font = 20;
        var body = dialog.Lines.SelectMany(l => Wrap(l, font, w - pad * 2)).ToList();
        int gridRows = (dialog.Grid.Count + dialog.GridCols - 1) / dialog.GridCols;
        int gridH = gridRows > 0 ? 10 + gridRows * SlotLook(dialog).Step + 30 : 0;   // the slots, then a line about the one under the pointer
        int h = pad * 2 + 36 + body.Count * 26 + gridH + (dialog.Options.Count > 0 ? 14 + dialog.Options.Count * 28 : 0) + 24;
        int x = ScreenW / 2 - w / 2, y = Math.Max(10, (ScreenH - 96) / 2 - h / 2);

        Raylib.DrawRectangle(x - 3, y - 3, w + 6, h + 6, C(140, 90, 40));
        Raylib.DrawRectangle(x, y, w, h, C(18, 14, 22, 245));
        Text(dialog.Title, x + pad, y + pad, 26, GoldC);
        int ly = y + pad + 36;
        foreach (var line in body) { Text(line, x + pad, ly, font, White); ly += 26; }
        if (gridRows > 0)
        {
            ly += 10;
            DrawGrid(dialog, ScreenW / 2 - (dialog.GridCols * SlotLook(dialog).Step - (SlotLook(dialog).Step - SlotLook(dialog).Size)) / 2, ly);
            ly += gridRows * SlotLook(dialog).Step + 30;
        }
        if (dialog.Options.Count > 0) ly += 14;
        int optSel = dialogSel - dialog.Grid.Count;   // the controller picks slots first, then options
        for (int i = 0; i < dialog.Options.Count; i++)
        {
            var row = new Rectangle(x + pad - 6, ly - 3, w - pad * 2 + 12, 26);
            optionRects.Add(row);
            if (padActive ? i == optSel && selFor == dialog : Raylib.CheckCollisionPointRec(Raylib.GetMousePosition(), row))
                Raylib.DrawRectangleRec(row, C(255, 200, 120, padActive ? 70 : 40));
            Text($"[{(i + 1) % 10}]", x + pad, ly, font, Orange);
            Text(dialog.Options[i].Label, x + pad + 44, ly, font, White);
            ly += 28;
        }
        Text(padActive
                ? (dialog.Options.Count > 1 ? "D-pad or stick to choose, A to pick, B to close." : "Press A to continue.")
                : (dialog.Options.Count > 1 ? "Click an option or press its number. Esc or right-click closes." : "Click or press Enter to continue."),
            x + pad, y + h - 26, 15, Gray);
    }

    /// <summary>Slot size, spacing and icon scale: big slots normally, smaller ones packed tighter for a huge bag.</summary>
    static (int Size, int Step, float Scale) SlotLook(Dialog d) => d.GridCols > 16 ? (34, 36, 2f) : (46, 50, 2.5f);
    readonly List<Rectangle> gridRects = new();

    /// <summary>The dialog's item slots, with the pointed-at (or controller-chosen) slot described underneath.</summary>
    void DrawGrid(Dialog d, int gx, int gy)
    {
        GridCell? shown = null;
        var (size, step, scale) = SlotLook(d);
        int pad = (size - (int)(16 * scale)) / 2;
        var mouse = Raylib.GetMousePosition();
        for (int i = 0; i < d.Grid.Count; i++)
        {
            var cell = d.Grid[i];
            int cx = gx + i % d.GridCols * step, cy = gy + i / d.GridCols * step;
            var r = new Rectangle(cx, cy, size, size);
            gridRects.Add(r);
            bool chosen = padActive ? i == dialogSel && selFor == d : Raylib.CheckCollisionPointRec(mouse, r);
            if (chosen) shown = cell;

            Raylib.DrawRectangleRec(r, cell.Icon == null ? C(30, 25, 34) : C(44, 36, 48));
            Raylib.DrawRectangleLinesEx(r, 2, chosen ? C(255, 210, 120) : cell.Frame ?? C(70, 58, 72));
            if (cell.Icon is { } icon)
            {
                Raylib.DrawTextureEx(icon, new System.Numerics.Vector2(cx + pad, cy + pad), 0f, scale, White);
                if (cell.Shade > 0)
                    Raylib.DrawRectangle(cx + 2, cy + 2, size - 4, (int)((size - 4) * Math.Clamp(cell.Shade, 0f, 1f)), C(0, 0, 0, 160));
                if (cell.Count > 1)
                {
                    string n = cell.Count.ToString();
                    Text(n, cx + size - 4 - Raylib.MeasureText(n, 15), cy + size - 17, 15, White);
                }
            }
        }
        int infoY = gy + (d.Grid.Count + d.GridCols - 1) / d.GridCols * step + 6;
        if (shown is { Icon: not null })
            Text($"{shown.Name}{(shown.Count > 1 ? $" x{shown.Count}" : "")}   {shown.Info}", gx, infoY, 17, White);
        else
            Text(padActive ? "Choose a slot and press A to use it." : "Point at a slot to see what's in it. Click it to use, equip or drop it.", gx, infoY, 17, Gray);
    }

    /// <summary>The game's version, such as "4.8" (set by Version in OgreFalls.csproj).</summary>
    static readonly string GameVersion = typeof(Game).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}" : "?";

    void DrawTitle()
    {
        Raylib.DrawRectangle(0, 0, ScreenW, ScreenH, C(0, 0, 0, 110));
        TextCentered("OGREFALLS", ScreenW / 2, 110, 100, C(120, 200, 110));
        TextCentered("Two continents. One Ogre King. Gather a party and bring him down.", ScreenW / 2, 225, 24, White);
        int y = 300;
        Button("[N]  New adventure", ScreenW / 2, y, 32, White, NewGame);
        y += 48;
        if (Storage.HasSave) { Button("[C]  Continue from your last rest", ScreenW / 2, y, 32, White, LoadGame); y += 48; }
        Button("[J]  Join a friend's game (co-op)", ScreenW / 2, y, 32, White, JoinPrompt);
        y += 48;
        Button($"[F11]  {(fullscreen ? "Windowed" : "Full screen")}", ScreenW / 2, y, 32, Gray, ToggleFullscreen);
        y += 48;
        Button("[K]  Controller buttons", ScreenW / 2, y, 32, Gray, OpenPadPage);
        y += 48;
        Button("[Esc]  Quit", ScreenW / 2, y, 32, Gray, () => quit = true);
        TextCentered("Explore towns, forests, plains, caverns and dungeons. Hire up to four companions at the inns.", ScreenW / 2, ScreenH - 90, 20, Gray);
        TextCentered("Progress is saved only when you rest at an inn.", ScreenW / 2, ScreenH - 60, 20, Gray);
        string ver = $"Version {GameVersion}";
        Text(ver, ScreenW - Raylib.MeasureText(ver, 20) - 16, ScreenH - 32, 20, Gray);
    }

    void DeadScreen()
    {
        Raylib.DrawRectangle(0, 0, ScreenW, ScreenH, C(0, 0, 0, 175));
        TextCentered("YOU HAVE FALLEN", ScreenW / 2, ScreenH / 2 - 110, 60, Red);
        TextCentered($"Level {level}   Gold {gold}   Foes slain {kills}", ScreenW / 2, ScreenH / 2 - 20, 26, White);
        Button(Storage.HasSave ? "[L]  Wake at the inn where you last rested" : "[L]  Begin a new adventure", ScreenW / 2, ScreenH / 2 + 40, 26, White,
            () => { if (Storage.HasSave) LoadGame(); else NewGame(); });
        Button("[T]  Title screen", ScreenW / 2, ScreenH / 2 + 80, 26, Gray, EnterTitle);
    }

    void WonScreen()
    {
        Raylib.DrawRectangle(0, 0, ScreenW, ScreenH, C(0, 0, 0, 175));
        if (flags.Contains("slain:morvanna")) { IslesWonScreen(); return; }
        TextCentered("THE OGRE KING IS SLAIN", ScreenW / 2, ScreenH / 2 - 120, 56, GoldC);
        TextCentered("Peace returns to both continents. The bards will sing of this for years.", ScreenW / 2, ScreenH / 2 - 40, 24, White);
        string partyText = party.Count == 0 ? "You did it alone." : "With you stood: " + string.Join(", ", party.Select(c => c.Title));
        TextCentered(partyText, ScreenW / 2, ScreenH / 2, 22, Green);
        TextCentered($"Level {level}   Gold {gold}   Foes slain {kills}   Time {turn / 60} min", ScreenW / 2, ScreenH / 2 + 40, 24, White);
        TextCentered("Among his treasure lies a sea chart, marked with islands no one has ever reached...", ScreenW / 2, ScreenH / 2 + 80, 22, GoldC);
        if (!IsGuest) Button("[C]  Sail on: the Shattered Isles", ScreenW / 2, ScreenH / 2 + 130, 26, GoldC, SailOn);
        else TextCentered("Your leader can sail on to the Shattered Isles.", ScreenW / 2, ScreenH / 2 + 130, 22, Gray);
        Button("[T]  Title screen", ScreenW / 2 - 140, ScreenH / 2 + 180, 24, Gray, EnterTitle);
        Button("Quit", ScreenW / 2 + 140, ScreenH / 2 + 180, 24, Gray, () => quit = true);
    }

    /// <summary>The end of the Shattered Isles: Morvanna is defeated (GameForge.cs).</summary>
    void IslesWonScreen()
    {
        TextCentered("THE EMBER WITCH IS DEFEATED", ScreenW / 2, ScreenH / 2 - 140, 56, GoldC);
        TextCentered("The fire in the Titan's Forge burns low, and the titan sleeps on beneath Mount Kharun.", ScreenW / 2, ScreenH / 2 - 60, 24, White);
        TextCentered("The Shattered Isles are free, and both lands are safe at last.", ScreenW / 2, ScreenH / 2 - 28, 24, White);
        string partyText = party.Count == 0 ? "You did it alone." : "With you stood: " + string.Join(", ", party.Select(c => c.Title));
        TextCentered(partyText, ScreenW / 2, ScreenH / 2 + 12, 22, Green);
        TextCentered($"Level {level}   Gold {gold}   Foes slain {kills}   Time {turn / 60} min", ScreenW / 2, ScreenH / 2 + 52, 24, White);
        TextCentered("Thank you for playing Ogre Falls: The Shattered Isles.", ScreenW / 2, ScreenH / 2 + 92, 22, GoldC);
        if (!IsGuest) Button("[C]  Keep playing", ScreenW / 2, ScreenH / 2 + 140, 26, GoldC, PlayOn);
        else TextCentered("Your leader can keep playing.", ScreenW / 2, ScreenH / 2 + 140, 22, Gray);
        Button("[T]  Title screen", ScreenW / 2 - 140, ScreenH / 2 + 190, 24, Gray, EnterTitle);
        Button("Quit", ScreenW / 2 + 140, ScreenH / 2 + 190, 24, Gray, () => quit = true);
    }
}
