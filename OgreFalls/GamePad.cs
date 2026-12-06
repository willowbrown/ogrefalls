using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>Everything a controller button can be set to do in play.</summary>
enum PadAction
{
    Attack, Skill, Use, Potion, Arrow, Bag, FireScroll, ThunderScroll,
    Elixir, Recall, Party, Stats, Menu, Map, AutoRun, LookAhead, Zoom,
    Eat,
}

/// <summary>
/// Game controller support (Xbox-style layout; PlayStation pads map to the same positions).
/// The sticks always walk (left) and look (right). Every other button can be changed on the
/// Controller page (open it from the pause menu or the title screen); the choices are saved.
/// In menus the D-pad or left stick chooses, A picks and B closes, whatever the play buttons are.
/// </summary>
partial class Game
{
    const float StickDead = 0.2f, PadLookYaw = 170f, PadLookPitch = 100f;

    // An input is a GamepadButton number; the analog triggers count as LeftTrigger2 / RightTrigger2.
    static readonly Dictionary<PadAction, int> DefaultPad = new()
    {
        [PadAction.Attack] = (int)GamepadButton.RightTrigger2,
        [PadAction.Skill] = (int)GamepadButton.LeftTrigger2,
        [PadAction.Use] = (int)GamepadButton.RightFaceDown,
        [PadAction.Potion] = (int)GamepadButton.RightFaceRight,
        [PadAction.Arrow] = (int)GamepadButton.RightFaceLeft,
        [PadAction.Bag] = (int)GamepadButton.RightFaceUp,
        [PadAction.FireScroll] = (int)GamepadButton.RightTrigger1,
        [PadAction.ThunderScroll] = (int)GamepadButton.LeftTrigger1,
        [PadAction.Elixir] = (int)GamepadButton.LeftFaceUp,
        [PadAction.Recall] = (int)GamepadButton.LeftFaceDown,
        [PadAction.Party] = (int)GamepadButton.LeftFaceLeft,
        [PadAction.Stats] = (int)GamepadButton.LeftFaceRight,
        [PadAction.Menu] = (int)GamepadButton.MiddleRight,
        [PadAction.Map] = (int)GamepadButton.MiddleLeft,
        [PadAction.AutoRun] = (int)GamepadButton.LeftThumb,
        [PadAction.LookAhead] = NotSet,
        [PadAction.Eat] = NotSet,   // no button left over; set one on the Controller page (K)
        [PadAction.Zoom] = (int)GamepadButton.RightThumb,
    };

    /// <summary>An action with no button (there are more actions than buttons).</summary>
    const int NotSet = -1;

    // Camera distances a tap of the zoom button steps through, nearest first.
    static readonly float[] ZoomSteps = { 0.6f, 1.4f, 2.3f, 3.4f, 5f };

    static readonly Dictionary<PadAction, string> PadActionNames = new()
    {
        [PadAction.Attack] = "Attack (hold to keep swinging)",
        [PadAction.Skill] = "Class skill (Heal / Firebolt)",
        [PadAction.Use] = "Talk, shop, open doors",
        [PadAction.Potion] = "Drink a potion",
        [PadAction.Arrow] = "Shoot an arrow",
        [PadAction.Bag] = "Open the bag",
        [PadAction.FireScroll] = "Read a fire scroll",
        [PadAction.ThunderScroll] = "Read a thunder scroll",
        [PadAction.Elixir] = "Drink an elixir",
        [PadAction.Recall] = "Read the Scroll of Return",
        [PadAction.Party] = "Party",
        [PadAction.Stats] = "Character sheet",
        [PadAction.Menu] = "Pause menu",
        [PadAction.Map] = "Map",
        [PadAction.AutoRun] = "Auto-run on / off",
        [PadAction.LookAhead] = "Look straight ahead",
        [PadAction.Zoom] = "Camera zoom (tap to step, hold + right stick)",
        [PadAction.Eat] = "Eat some food",
    };

    static string PadInputName(int b) => (GamepadButton)b switch
    {
        GamepadButton.RightFaceDown => "A", GamepadButton.RightFaceRight => "B",
        GamepadButton.RightFaceLeft => "X", GamepadButton.RightFaceUp => "Y",
        GamepadButton.LeftTrigger1 => "LB", GamepadButton.RightTrigger1 => "RB",
        GamepadButton.LeftTrigger2 => "LT", GamepadButton.RightTrigger2 => "RT",
        GamepadButton.LeftFaceUp => "D-pad up", GamepadButton.LeftFaceDown => "D-pad down",
        GamepadButton.LeftFaceLeft => "D-pad left", GamepadButton.LeftFaceRight => "D-pad right",
        GamepadButton.MiddleLeft => "Back / View", GamepadButton.MiddleRight => "Start / Menu",
        GamepadButton.Middle => "Guide", GamepadButton.LeftThumb => "L3 (press left stick)",
        GamepadButton.RightThumb => "R3 (press right stick)", _ => b == NotSet ? "Not set" : "?",
    };

    readonly Dictionary<PadAction, int> padMap = new(DefaultPad);

    int pad = -1;                 // which controller is in use, -1 if none
    bool padActive;               // the last thing you touched was the controller (shows highlights and hints)
    bool rtWas, ltWas, rtNow, ltNow;
    float menuRepeat;             // so holding the stick down a menu steps steadily, not every frame
    int dialogSel, buttonSel;
    Dialog? selFor;
    bool autoRunPad;

    // ------------------------------------------------------------------ rumble

    // The game library can't shake a controller on Windows, so this talks to XInput (Xbox controllers) directly.
    [StructLayout(LayoutKind.Sequential)]
    struct XInputVibration { public ushort Left, Right; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputSetState")] static extern int XSet14(int user, ref XInputVibration v);
    [DllImport("xinput9_1_0.dll", EntryPoint = "XInputSetState")] static extern int XSet910(int user, ref XInputVibration v);

    bool vibration = true;        // the player can turn it off on the Controller page
    bool rumbling, xinputMissing;
    float rumbleUntil;
    int lastHp = int.MinValue;

    void SetMotors(float left, float right)
    {
        if (xinputMissing) return;
        var v = new XInputVibration { Left = (ushort)(Math.Clamp(left, 0f, 1f) * 65535), Right = (ushort)(Math.Clamp(right, 0f, 1f) * 65535) };
        for (int user = 0; user < 4; user++)
        {
            try { XSet14(user, ref v); }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
            {
                try { XSet910(user, ref v); }
                catch (Exception) { xinputMissing = true; return; }
            }
        }
    }

    /// <summary>Shakes the controller: <paramref name="strength"/> 0-1 for <paramref name="seconds"/>.</summary>
    void Rumble(float strength, float seconds)
    {
        if (!vibration) return;
        // The heavy left motor gives the thump, the light right one the buzz.
        SetMotors(strength, strength * 0.6f);
        rumbling = true;
        rumbleUntil = MathF.Max(rumbleUntil, time + seconds);
    }

    void StopRumble() { if (rumbling) { SetMotors(0, 0); rumbling = false; } }

    /// <summary>Once a frame: a jolt whenever your health drops (any cause), and stop shaking when time's up.</summary>
    void UpdateRumble()
    {
        bool alive = state == GameState.Playing || state == GameState.Dead;
        if (alive && lastHp != int.MinValue && hp < lastHp)
        {
            int lost = lastHp - hp;
            float share = maxHp > 0 ? lost / (float)maxHp : 0.1f;
            if (hp <= 0) Rumble(1f, 0.7f);                                   // knocked down
            else Rumble(0.3f + MathF.Min(0.6f, share * 3f), 0.18f + MathF.Min(0.3f, share * 1.5f));
        }
        lastHp = alive ? hp : int.MinValue;
        if (rumbling && time >= rumbleUntil) StopRumble();
        if (rumbling && (dialog != null || padPage) && time >= rumbleUntil - 0.05f) StopRumble();
    }

    // ------------------------------------------------------------------ reading the controller

    /// <summary>Once a frame: find a controller, read the triggers, and notice which input you're using.</summary>
    void UpdatePad(float dt)
    {
        UpdateRumble();
        pad = -1;
        for (int i = 0; i < 4; i++) if (Raylib.IsGamepadAvailable(i)) { pad = i; break; }
        rtWas = rtNow; ltWas = ltNow;
        if (pad < 0) { rtNow = ltNow = false; padActive = false; return; }
        rtNow = Trigger(GamepadAxis.RightTrigger) > 0.35f || Raylib.IsGamepadButtonDown(pad, GamepadButton.RightTrigger2);
        ltNow = Trigger(GamepadAxis.LeftTrigger) > 0.35f || Raylib.IsGamepadButtonDown(pad, GamepadButton.LeftTrigger2);
        menuRepeat -= dt;

        bool padTouched = Raylib.GetGamepadButtonPressed() != (int)GamepadButton.Unknown || rtNow || ltNow
            || LeftStick().LengthSquared() > 0 || RightStick().LengthSquared() > 0;
        if (padTouched) padActive = true;
        else if (Raylib.GetKeyPressed() != 0 || Raylib.GetMouseDelta().LengthSquared() > 4f || Raylib.IsMouseButtonPressed(MouseButton.Left))
            padActive = false;
    }

    /// <summary>A trigger from 0 (released) to 1 (fully pulled), whichever way the driver reports it.</summary>
    float Trigger(GamepadAxis axis)
    {
        float v = Raylib.GetGamepadAxisMovement(pad, axis);
        return v < -0.001f ? (v + 1f) / 2f : v; // most drivers rest at -1, some at 0
    }

    bool PadPressed(GamepadButton b) => pad >= 0 && Raylib.IsGamepadButtonPressed(pad, b);
    bool PadDown(GamepadButton b) => pad >= 0 && Raylib.IsGamepadButtonDown(pad, b);

    bool InputDown(int b) => pad >= 0 && b != NotSet && b switch
    {
        (int)GamepadButton.RightTrigger2 => rtNow,
        (int)GamepadButton.LeftTrigger2 => ltNow,
        _ => (bool)Raylib.IsGamepadButtonDown(pad, (GamepadButton)b),
    };

    bool InputPressed(int b) => pad >= 0 && b != NotSet && b switch
    {
        (int)GamepadButton.RightTrigger2 => rtNow && !rtWas,
        (int)GamepadButton.LeftTrigger2 => ltNow && !ltWas,
        _ => (bool)Raylib.IsGamepadButtonPressed(pad, (GamepadButton)b),
    };

    /// <summary>The button set for an action was pressed this frame (or, for <paramref name="held"/>, is held).</summary>
    bool Bound(PadAction a, bool held = false) => held ? InputDown(padMap[a]) : InputPressed(padMap[a]);

    static Vector2 Dead(Vector2 v)
    {
        float len = v.Length();
        if (len < StickDead) return Vector2.Zero;
        return v / len * MathF.Min(1f, (len - StickDead) / (1f - StickDead));
    }

    Vector2 LeftStick() => pad < 0 ? Vector2.Zero
        : Dead(new Vector2(Raylib.GetGamepadAxisMovement(pad, GamepadAxis.LeftX), Raylib.GetGamepadAxisMovement(pad, GamepadAxis.LeftY)));

    Vector2 RightStick() => pad < 0 ? Vector2.Zero
        : Dead(new Vector2(Raylib.GetGamepadAxisMovement(pad, GamepadAxis.RightX), Raylib.GetGamepadAxisMovement(pad, GamepadAxis.RightY)));

    // ------------------------------------------------------------------ play

    bool zoomHeld, zoomStickUsed;

    /// <summary>
    /// Right stick looks around (gentle pushes turn slowly). The zoom button steps the camera nearer
    /// or further on a tap; held, the right stick's up and down zoom smoothly instead of looking.
    /// </summary>
    void PadLook(float dt)
    {
        if (pad < 0) return;
        var r = RightStick();
        bool zoomNow = Bound(PadAction.Zoom, held: true);
        if (zoomNow && r.Y != 0)
        {
            camDist = Math.Clamp(camDist + r.Y * 3f * dt, 0.4f, 5f);   // stick down pulls back, up moves in
            zoomStickUsed = true;
            r.Y = 0;
        }
        if (zoomHeld && !zoomNow)
        {
            if (!zoomStickUsed)
            {
                // A tap: step out to the next distance, and from the furthest back in to the nearest.
                int next = Array.FindIndex(ZoomSteps, s => s > camDist + 0.05f);
                camDist = next < 0 ? ZoomSteps[0] : ZoomSteps[next];
            }
            zoomStickUsed = false;
        }
        zoomHeld = zoomNow;
        if (r.X != 0) { yawTarget += r.X * MathF.Abs(r.X) * PadLookYaw * dt; yaw = yawTarget; }
        if (r.Y != 0) SetPitch(pitchTarget - r.Y * MathF.Abs(r.Y) * PadLookPitch * dt);
        if (Bound(PadAction.LookAhead)) pitchTarget = 0f;
        if (Bound(PadAction.AutoRun)) autoRunPad = !autoRunPad;
    }

    /// <summary>The controller's in-game buttons. Returns true if one of them was used this frame.</summary>
    bool PadActions()
    {
        if (pad < 0) return false;
        if (Bound(PadAction.Attack, held: true)) PrimaryAttack();   // has its own cooldown, so holding keeps swinging
        if (Bound(PadAction.Skill)) { UseAbility(); return true; }
        if (Bound(PadAction.Use)) { UseInFront(); return true; }
        if (Bound(PadAction.Potion)) { DrinkPotion(); return true; }
        if (Bound(PadAction.Arrow)) { ShootArrow(); return true; }
        if (Bound(PadAction.Bag)) { InventoryMenu(); return true; }
        if (Bound(PadAction.FireScroll)) { CastFire(); return true; }
        if (Bound(PadAction.ThunderScroll)) { CastThunder(); return true; }
        if (Bound(PadAction.Elixir)) { DrinkElixir(); return true; }
        if (Bound(PadAction.Recall)) { ReadRecall(); return true; }
        if (Bound(PadAction.Eat)) { Eat(); return true; }
        if (Bound(PadAction.Party)) { PartyMenu(); return true; }
        if (Bound(PadAction.Stats)) { CharacterSheet(); return true; }
        return false;
    }

    /// <summary>The same for a co-op guest, who can only use what a guest can.</summary>
    void PadGuestActions()
    {
        if (pad < 0) return;
        if (Bound(PadAction.Attack, held: true)) PrimaryAttack();
        if (Bound(PadAction.Skill)) UseAbility();
        else if (Bound(PadAction.Use)) GuestUseInFront();
        else if (Bound(PadAction.Potion)) GuestSend(new NetCmd { Kind = "potion" });
        else if (Bound(PadAction.Arrow)) ShootArrow();
        else if (Bound(PadAction.Party)) PartyMenu();
        else if (Bound(PadAction.Bag) || Bound(PadAction.FireScroll) || Bound(PadAction.ThunderScroll)
                 || Bound(PadAction.Elixir) || Bound(PadAction.Recall) || Bound(PadAction.Stats) || Bound(PadAction.Eat))
            Log("Scrolls, elixirs, food and the bag are carried by the party leader.", Gray);
    }

    string PadHelp => "Controller: left stick walk, right stick look, "
        + string.Join(", ", new[] { PadAction.Attack, PadAction.Skill, PadAction.Use, PadAction.Potion, PadAction.Arrow, PadAction.Bag, PadAction.Zoom }
            .Where(a => padMap[a] != NotSet)
            .Select(a => $"{PadInputName(padMap[a]).Split(' ')[0]} {ShortName(a)}"))
        + ". Change them on the Controller page.";

    static string ShortName(PadAction a) => a switch
    {
        PadAction.Attack => "attack", PadAction.Skill => "skill", PadAction.Use => "talk/use",
        PadAction.Potion => "potion", PadAction.Arrow => "arrow", PadAction.Bag => "bag", PadAction.Zoom => "zoom", _ => a.ToString().ToLower(),
    };

    // ------------------------------------------------------------------ menus

    /// <summary>Up or down in a menu from the D-pad or the left stick: -1, 0 or +1.</summary>
    int MenuStep()
    {
        if (pad < 0) return 0;
        if (PadPressed(GamepadButton.LeftFaceUp)) return -1;
        if (PadPressed(GamepadButton.LeftFaceDown)) return 1;
        float y = LeftStick().Y;
        if (MathF.Abs(y) < 0.5f) { menuRepeat = 0f; return 0; }
        if (menuRepeat > 0f) return 0;
        menuRepeat = 0.22f;
        return y > 0 ? 1 : -1;
    }

    /// <summary>Left or right in a grid from the D-pad or the left stick: -1, 0 or +1.</summary>
    int MenuSideStep()
    {
        if (pad < 0) return 0;
        if (PadPressed(GamepadButton.LeftFaceLeft)) return -1;
        if (PadPressed(GamepadButton.LeftFaceRight)) return 1;
        float x = LeftStick().X;
        if (MathF.Abs(x) < 0.5f || MathF.Abs(LeftStick().Y) >= 0.5f || menuRepeat > 0f) return 0;
        menuRepeat = 0.22f;
        return x > 0 ? 1 : -1;
    }

    /// <summary>
    /// Controller input for an open dialog. True if it handled something. With a grid (the bag), the selection
    /// runs over the slots first, row by row, then the options below them.
    /// </summary>
    bool PadDialog(Dialog d)
    {
        if (pad < 0) return false;
        if (selFor != d) { selFor = d; dialogSel = 0; }
        int cells = d.Grid.Count, total = cells + d.Options.Count;
        int step = MenuStep(), side = cells > 0 ? MenuSideStep() : 0;
        if ((step != 0 || side != 0) && total > 0)
        {
            padActive = true;
            if (dialogSel < cells && side != 0) dialogSel = Math.Clamp(dialogSel + side, 0, cells - 1);
            else if (dialogSel < cells && step != 0)
            {
                int next = dialogSel + step * d.GridCols;
                dialogSel = next < 0 ? total - 1 : next >= cells ? (d.Options.Count > 0 ? cells : cells - 1) : next;
            }
            else if (step != 0)
            {
                int next = dialogSel + step;
                dialogSel = next >= total ? 0 : next < cells ? Math.Max(0, cells - 1) : next;
            }
        }
        dialogSel = Math.Clamp(dialogSel, 0, Math.Max(0, total - 1));
        if (PadPressed(GamepadButton.RightFaceDown))
        {
            if (dialogSel < cells)
            {
                // An empty slot does nothing; the bag stays open.
                if (d.Grid[dialogSel].Act is { } act) { dialog = null; act(); }
                return true;
            }
            dialog = null;
            if (d.Options.Count > 0) d.Options[Math.Clamp(dialogSel - cells, 0, d.Options.Count - 1)].Act?.Invoke();
            return true;
        }
        if (PadPressed(GamepadButton.RightFaceRight) || PadPressed(GamepadButton.MiddleRight)) { dialog = null; return true; }
        return false;
    }

    /// <summary>Controller input on the title, death and victory screens: choose a line and press A.</summary>
    bool PadButtons()
    {
        if (pad < 0 || lastButtons.Count == 0) return false;
        int step = MenuStep();
        if (step != 0) { padActive = true; buttonSel = (buttonSel + step + lastButtons.Count) % lastButtons.Count; }
        buttonSel = Math.Clamp(buttonSel, 0, lastButtons.Count - 1);
        if (PadPressed(GamepadButton.RightFaceDown)) { lastButtons[buttonSel].Act(); return true; }
        return false;
    }

    // ------------------------------------------------------------------ the Controller page

    bool padPage;                 // the Controller page is open
    int padPageSel;
    PadAction? listening;         // waiting for a button to set this action to
    float listenFrom;
    string padPageNote = "";
    readonly List<Rectangle> padRows = new();
    static readonly PadAction[] PadOrder = Enum.GetValues<PadAction>();
    int PadPageRows => PadOrder.Length + 3; // every action, then "Vibration", "Reset to defaults" and "Done"
    int VibrationRow => PadOrder.Length;
    int ResetRow => PadOrder.Length + 1;

    static string PadFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OgreFalls", "controller.json");

    void LoadPadMap()
    {
        try
        {
            if (!File.Exists(PadFile)) return;
            var saved = JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(PadFile));
            if (saved == null) return;
            if (saved.TryGetValue("Vibration", out int vib)) vibration = vib != 0;
            foreach (var (k, v) in saved)
                if (Enum.TryParse<PadAction>(k, out var a) && (v == NotSet || Enum.IsDefined(typeof(GamepadButton), v))) padMap[a] = v;
            // Settings saved before zoom existed may have R3 on "look straight ahead": give zoom a button anyway.
            if (!saved.ContainsKey(nameof(PadAction.Zoom)) && padMap[PadAction.LookAhead] == (int)GamepadButton.RightThumb)
            {
                padMap[PadAction.LookAhead] = NotSet;
                padMap[PadAction.Zoom] = (int)GamepadButton.RightThumb;
            }
        }
        catch { /* a damaged file just means the default buttons */ }
    }

    void SavePadMap()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PadFile)!);
            var all = padMap.ToDictionary(p => p.Key.ToString(), p => p.Value);
            all["Vibration"] = vibration ? 1 : 0;
            File.WriteAllText(PadFile, JsonSerializer.Serialize(all));
        }
        catch { padPageNote = "Couldn't save your buttons; they'll last until you close the game."; }
    }

    void OpenPadPage()
    {
        dialog = null;
        padPage = true;
        padPageSel = 0;
        listening = null;
        padPageNote = pad < 0 ? "No controller found. Connect one (or switch it on) to set its buttons." : "";
    }

    /// <summary>Gives an action a new button. If another action had that button, the two swap.</summary>
    void Assign(PadAction a, int input)
    {
        var other = padMap.FirstOrDefault(p => p.Value == input && p.Key != a);
        if (padMap.Any(p => p.Value == input && p.Key != a))
        {
            padMap[other.Key] = padMap[a];
            padPageNote = padMap[a] == NotSet
                ? $"{PadInputName(input)} now does \"{PadActionNames[a]}\"; \"{PadActionNames[other.Key]}\" has no button now."
                : $"{PadInputName(input)} now does \"{PadActionNames[a]}\"; \"{PadActionNames[other.Key]}\" moved to {PadInputName(padMap[a])}.";
        }
        else padPageNote = $"{PadInputName(input)} now does \"{PadActionNames[a]}\".";
        padMap[a] = input;
        SavePadMap();
    }

    void ActivatePadRow(int row)
    {
        if (row < PadOrder.Length)
        {
            if (pad < 0) { padPageNote = "Connect a controller first, then pick an action and press the button you want."; return; }
            listening = PadOrder[row];
            listenFrom = time + 0.25f; // so the press that chose the row isn't taken as the new button
            padPageNote = "";
        }
        else if (row == VibrationRow)
        {
            vibration = !vibration;
            SavePadMap();
            if (vibration) Rumble(0.5f, 0.3f); // a little shake so you can feel it's on
            else StopRumble();
            padPageNote = vibration ? "Vibration is on: the controller shakes when you're hit." : "Vibration is off.";
        }
        else if (row == ResetRow)
        {
            foreach (var (k, v) in DefaultPad) padMap[k] = v;
            vibration = true;
            SavePadMap();
            padPageNote = "All buttons are back to the defaults, and vibration is on.";
        }
        else padPage = false;
    }

    /// <summary>Input while the Controller page is open (controller, keyboard or mouse).</summary>
    void PadPageInput()
    {
        if (listening is PadAction a)
        {
            if (Raylib.IsKeyPressed(KeyboardKey.Escape)) { listening = null; padPageNote = "Unchanged."; return; }
            if (time < listenFrom || pad < 0) return;
            int got = -1;
            if (rtNow && !rtWas) got = (int)GamepadButton.RightTrigger2;
            else if (ltNow && !ltWas) got = (int)GamepadButton.LeftTrigger2;
            else
            {
                int b = Raylib.GetGamepadButtonPressed();
                if (b > 0 && Raylib.IsGamepadButtonPressed(pad, (GamepadButton)b)) got = b;
            }
            if (got > 0) { Assign(a, got); listening = null; }
            return;
        }

        int step = MenuStep();
        if (Raylib.IsKeyPressed(KeyboardKey.Up)) step = -1;
        if (Raylib.IsKeyPressed(KeyboardKey.Down)) step = 1;
        if (step != 0) padPageSel = (padPageSel + step + PadPageRows) % PadPageRows;

        if (Raylib.IsMouseButtonPressed(MouseButton.Left))
            for (int i = 0; i < padRows.Count; i++)
                if (Raylib.CheckCollisionPointRec(Raylib.GetMousePosition(), padRows[i])) { padPageSel = i; ActivatePadRow(i); return; }

        if (PadPressed(GamepadButton.RightFaceDown) || Raylib.IsKeyPressed(KeyboardKey.Enter)) { ActivatePadRow(padPageSel); return; }
        if (PadPressed(GamepadButton.RightFaceUp)) { ActivatePadRow(ResetRow); return; }
        if (PadPressed(GamepadButton.RightFaceRight) || PadPressed(GamepadButton.MiddleRight)
            || Raylib.IsKeyPressed(KeyboardKey.Escape) || Raylib.IsMouseButtonPressed(MouseButton.Right))
            padPage = false;
    }

    void DrawPadPage()
    {
        if (!padPage) return;
        padRows.Clear();
        const int w = 900, rowH = 25, pad0 = 20;
        int h = pad0 * 2 + 66 + PadPageRows * rowH + 56;
        int x = ScreenW / 2 - w / 2, y = Math.Max(10, ScreenH / 2 - h / 2);
        Raylib.DrawRectangle(0, 0, ScreenW, ScreenH, C(0, 0, 0, 120));
        Raylib.DrawRectangle(x - 3, y - 3, w + 6, h + 6, C(140, 90, 40));
        Raylib.DrawRectangle(x, y, w, h, C(18, 14, 22, 248));
        Text("Controller buttons", x + pad0, y + pad0, 28, GoldC);
        Text(pad >= 0 ? $"Using: {Raylib.GetGamepadName_(pad)}" : "No controller connected", x + pad0, y + pad0 + 34, 17, pad >= 0 ? Gray : Orange);
        Text("Left stick walks and right stick looks; those can't be changed.", x + w - pad0 - Raylib.MeasureText("Left stick walks and right stick looks; those can't be changed.", 15), y + pad0 + 36, 15, Gray);

        int ry = y + pad0 + 64;
        for (int i = 0; i < PadPageRows; i++)
        {
            var row = new Rectangle(x + pad0 - 8, ry - 3, w - pad0 * 2 + 16, rowH - 2);
            padRows.Add(row);
            bool sel = padActive || listening != null ? i == padPageSel : Raylib.CheckCollisionPointRec(Raylib.GetMousePosition(), row);
            if (sel) Raylib.DrawRectangleRec(row, C(255, 200, 120, 55));
            if (i < PadOrder.Length)
            {
                var a = PadOrder[i];
                Text(PadActionNames[a], x + pad0, ry, 18, White);
                bool wait = listening == a;
                string val = wait ? "Press a button...  (Esc cancels)" : PadInputName(padMap[a]);
                var col = wait ? C(255, 230, 120) : padMap[a] == DefaultPad[a] ? C(150, 200, 255) : C(140, 255, 160);
                Text(val, x + w - pad0 - Raylib.MeasureText(val, 18), ry, 18, col);
            }
            else if (i == VibrationRow)
            {
                Text("Vibration when you're hit", x + pad0, ry, 18, White);
                string val = vibration ? "On" : "Off";
                Text(val, x + w - pad0 - Raylib.MeasureText(val, 18), ry, 18, vibration ? C(140, 255, 160) : C(200, 150, 150));
            }
            else Text(i == ResetRow ? "Reset all to defaults" : "Done", x + pad0, ry, 18, i == ResetRow ? Orange : GoldC);
            ry += rowH;
        }
        if (padPageNote != "") Text(padPageNote, x + pad0, ry + 4, 16, C(255, 230, 150));
        Text(listening != null ? "Press the controller button (or trigger) you want for this."
                : "D-pad/stick or arrow keys: choose   A/Enter or click: change   Y: reset all   B/Esc: back",
            x + pad0, y + h - 26, 15, Gray);
    }
}
