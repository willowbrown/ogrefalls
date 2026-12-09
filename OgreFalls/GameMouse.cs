using System.Numerics;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

enum HoverKind { None, Ground, Wall, Enemy, Npc }

readonly record struct Hover(HoverKind Kind, int X, int Z, Enemy? Foe = null, Npc? Person = null);

/// <summary>
/// Mouse control, action-game style: while you play the mouse steers the camera (the pointer is hidden and
/// the crosshair aims). Left click attacks (hold to keep attacking), right click uses your class skill,
/// the wheel moves the camera in and out, and holding both buttons walks forward.
/// Tab frees the pointer; then hold the right button to look.
/// Clicking a person or a door close by talks to them or opens it.
/// </summary>
partial class Game
{
    Hover hover;
    readonly List<Rectangle> optionRects = new();
    readonly List<(Rectangle Rect, Action Act)> buttons = new();
    List<(Rectangle Rect, Action Act)> lastButtons = new();

    const int HudTop = ScreenH - 96;

    /// <summary>Degrees of turn per pixel of mouse movement.</summary>
    const float MouseLookSpeed = 0.22f;
    bool cursorHidden, skipDelta;

    static bool Clicked(Rectangle r) =>
        Raylib.IsMouseButtonPressed(MouseButton.Left) && Raylib.CheckCollisionPointRec(Raylib.GetMousePosition(), r);

    /// <summary>Where the pointer is for hovering: the crosshair while the mouse steers the camera.</summary>
    Vector2 PointerPos => cursorHidden ? new Vector2(ScreenW / 2f, ScreenH / 2f) : Raylib.GetMousePosition();

    // ------------------------------------------------------------------ what's under the pointer

    void UpdateHover()
    {
        hover = default;
        if (state != GameState.Playing || dialog != null) return;
        var mouse = PointerPos;
        if (mouse.Y >= HudTop) return;

        // Creatures and people first: test the figure's rectangle on screen, nearest wins.
        float best = float.MaxValue;
        void TrySprite(Vector2 at, float bottom, float size, Texture2D tex, Hover h)
        {
            var foot = new Vector3(at.X, bottom, at.Y);
            if (Vector3.Dot(foot - camPos, camFwd) < 0.3f) return;
            var sb = Raylib.GetWorldToScreenEx(foot, cam, ScreenW, ScreenH);
            var st = Raylib.GetWorldToScreenEx(foot + new Vector3(0, size, 0), cam, ScreenW, ScreenH);
            float hpx = sb.Y - st.Y;
            if (hpx < 6) return;
            float wpx = hpx * tex.Width / tex.Height;
            if (!Raylib.CheckCollisionPointRec(mouse, new Rectangle(sb.X - wpx / 2, st.Y, wpx, hpx))) return;
            float dd = Vector3.DistanceSquared(foot, camPos);
            if (dd < best) { best = dd; hover = h; }
        }
        foreach (var e in map.Enemies)
        {
            if (Dist(e.X, e.Z, px, pz) > ViewRadius + 4) continue;
            TrySprite(e.To, EnemyFoot(e).Y, e.Def.Size, spr[e.Def.Key], new Hover(HoverKind.Enemy, e.X, e.Z, e));
        }
        foreach (var n in map.Npcs)
            if (Dist(n.X, n.Z, px, pz) <= ViewRadius + 4)
                TrySprite(Vector2.Lerp(n.From, n.To, Ease(npcAnim)), 0f, 0.84f, spr[n.Sprite], new Hover(HoverKind.Npc, n.X, n.Z, Person: n));
        if (hover.Kind != HoverKind.None) return;

        // Otherwise march along the pointer's ray until it meets a wall or the ground.
        var ray = Raylib.GetScreenToWorldRayEx(mouse, cam, ScreenW, ScreenH);
        bool roofed = map.Style != MapStyle.Outdoor;
        for (float t = 0.05f; t < 24f; t += 0.04f)
        {
            var q = ray.Position + ray.Direction * t;
            if (roofed && q.Y >= 1f) return;
            int tx = (int)MathF.Round(q.X), tz = (int)MathF.Round(q.Z);
            var tile = map.Get(tx, tz);
            float top = tile == Tile.Mountain ? 2.2f : 1f;
            bool solid = Tiles.IsBlock(tile) || tile is Tile.Door or Tile.TownTree;
            if (solid && q.Y <= top && !(tx == px && tz == pz))
            {
                if (map.In(tx, tz)) hover = new Hover(HoverKind.Wall, tx, tz);
                return;
            }
            if (q.Y <= 0f)
            {
                if (map.In(tx, tz)) hover = new Hover(HoverKind.Ground, tx, tz);
                return;
            }
        }
    }

    bool NearHover(float reach) => Vector2.Distance(new Vector2(hover.X, hover.Z), Me) <= reach;

    static bool IsUsable(Tile t) => t is Tile.HouseDoor or Tile.ExitDoor or Tile.Door or Tile.Secret;

    /// <summary>A short description of what's under the pointer, shown beside it.</summary>
    string HoverAction()
    {
        switch (hover.Kind)
        {
            case HoverKind.Enemy:
                var e = hover.Foe!;
                return $"Lv {e.Level} {e.Name}";
            case HoverKind.Npc:
                return (NearHover(2.2f) ? $"E: talk to {hover.Person!.Name}" : hover.Person!.Name) + (QuestWaiting(hover.Person!) ? " (task)" : "");
            case HoverKind.Wall:
                var t = map.Get(hover.X, hover.Z);
                if (!IsUsable(t) || (IsGuest && t is Tile.HouseDoor or Tile.ExitDoor)) return "";
                string what = t switch
                {
                    Tile.HouseDoor => "Enter", Tile.ExitDoor => "Leave", Tile.Door => "Open the door", _ => "Search the cracked wall",
                };
                return NearHover(1.8f) ? what : "";
        }
        return "";
    }

    // ------------------------------------------------------------------ the mouse each frame

    /// <summary>Hides the pointer and lets the mouse steer while you play; shows it for menus, or after Tab.</summary>
    void UpdateMouseLock()
    {
        bool playing = state == GameState.Playing && dialog == null && prompt == null && !padPage;
        if (playing && Raylib.IsKeyPressed(KeyboardKey.Tab)) cursorFree = !cursorFree;
        bool look = playing && Raylib.IsWindowFocused() && (!cursorFree || Raylib.IsMouseButtonDown(MouseButton.Right));
        if (look == cursorHidden) return;
        cursorHidden = look;
        skipDelta = true;   // the first movement after hiding the pointer can be a jump
        if (look) Raylib.DisableCursor(); else Raylib.EnableCursor();
    }

    void HandleMouse()
    {
        bool left = Raylib.IsMouseButtonDown(MouseButton.Left);
        bool right = Raylib.IsMouseButtonDown(MouseButton.Right);
        if (cursorHidden)
        {
            var delta = Raylib.GetMouseDelta();
            if (skipDelta) { skipDelta = false; delta = Vector2.Zero; }
            if (delta.X != 0) { yawTarget += delta.X * MouseLookSpeed; yaw = yawTarget; }
            if (delta.Y != 0) SetPitch(pitchTarget - delta.Y * MouseLookSpeed);
        }
        float wheel = Raylib.GetMouseWheelMove();
        if (wheel != 0 && WheelOnMap()) ZoomMap(wheel > 0 ? 1 : -1);
        else if (wheel != 0) camDist = Math.Clamp(camDist - wheel * 0.35f, 0.4f, 5f);

        // Holding both buttons walks forward (steer with the mouse as you go). Each button waits a moment
        // before acting, so pressing both together starts you walking instead of swinging or casting.
        if (Raylib.IsMouseButtonPressed(MouseButton.Left)) leftDownAt = time;
        if (Raylib.IsMouseButtonPressed(MouseButton.Right)) rightDownAt = time;
        if (left && right) bothHeld = true;
        else if (!left && !right) bothHeld = false;
        if (!left) leftActed = false;
        if (!right) rightActed = false;
        autoRun = left && right;
        if (bothHeld) return;
        if (Raylib.GetMousePosition().Y >= HudTop && !cursorHidden) return;

        const float Grace = 0.1f;
        if (left && !right && time - leftDownAt >= Grace)
        {
            if (!leftActed) { leftActed = true; OnLeftClick(); }
            else if (hover.Kind is not HoverKind.Wall) PrimaryAttack(); // held: keep attacking
        }
        if (!cursorFree && right && !left && !rightActed && time - rightDownAt >= Grace)
        {
            rightActed = true;
            UseAbility();
        }
    }

    float leftDownAt = -10f, rightDownAt = -10f;
    bool bothHeld, leftActed, rightActed;

    /// <summary>
    /// E: talk to the person you're pointing at if they're close, otherwise to whoever is right beside you,
    /// or open the door or wall in front of you. (Left click no longer talks, so it always attacks.)
    /// </summary>
    void TalkKey()
    {
        if (hover.Kind == HoverKind.Npc && NearHover(2.2f))
        {
            if (IsGuest) GuestTalkTo(hover.Person!);   // shops open on the guest's screen (GameNetShop.cs)
            else Interact(hover.Person!);
            return;
        }
        if (IsGuest) GuestUseInFront();
        else UseInFront();
    }

    void OnLeftClick()
    {
        var h = hover;
        if (h.Kind == HoverKind.Wall && NearHover(1.8f) && IsUsable(map.Get(h.X, h.Z)))
        {
            if (IsGuest) GuestUseTile(h.X, h.Z);
            else UseTile(h.X, h.Z);
            return;
        }
        PrimaryAttack();
    }

    // ------------------------------------------------------------------ drawing

    /// <summary>Outline of the hovered door or wall square on the ground (drawn inside 3D mode).</summary>
    void DrawHover3D()
    {
        if (hover.Kind != HoverKind.Wall || HoverAction() == "") return;
        var c = C(120, 230, 120);
        float x0 = hover.X - 0.48f, x1 = hover.X + 0.48f, z0 = hover.Z - 0.48f, z1 = hover.Z + 0.48f, y = 0.015f;
        Raylib.DrawLine3D(new(x0, y, z0), new(x1, y, z0), c);
        Raylib.DrawLine3D(new(x1, y, z0), new(x1, y, z1), c);
        Raylib.DrawLine3D(new(x1, y, z1), new(x0, y, z1), c);
        Raylib.DrawLine3D(new(x0, y, z1), new(x0, y, z0), c);
    }

    void DrawHoverTip()
    {
        string tip = HoverAction();
        if (tip == "") return;
        var m = PointerPos;
        int w = Raylib.MeasureText(tip, 16) + 14;
        int x = (int)Math.Min(m.X + 16, ScreenW - w - 4), y = (int)m.Y + 18;
        Raylib.DrawRectangle(x, y, w, 24, C(0, 0, 0, 170));
        Text(tip, x + 7, y + 4, 16, hover.Kind == HoverKind.Enemy ? C(255, 150, 130) : White);
    }

    /// <summary>A clickable line of text on a full-screen menu (title, death screen).</summary>
    void Button(string text, int cx, int y, int size, Color color, Action act)
    {
        int w = Raylib.MeasureText(text, size);
        var r = new Rectangle(cx - w / 2 - 10, y - 4, w + 20, size + 8);
        bool chosen = padActive ? buttons.Count == buttonSel : Raylib.CheckCollisionPointRec(Raylib.GetMousePosition(), r);
        if (chosen) Raylib.DrawRectangleRec(r, C(255, 255, 255, padActive ? 50 : 30));
        TextCentered(text, cx, y, size, color);
        buttons.Add((r, act));
    }

    /// <summary>Called from Update: clicks on menu buttons drawn last frame.</summary>
    bool HandleButtons()
    {
        if (!Raylib.IsMouseButtonPressed(MouseButton.Left)) return false;
        foreach (var (r, act) in lastButtons)
            if (Raylib.CheckCollisionPointRec(Raylib.GetMousePosition(), r)) { act(); return true; }
        return false;
    }
}
