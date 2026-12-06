using System.Numerics;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// Full screen or windowed, the player's choice (F11 or Alt+Enter, or the pause menu), remembered between runs.
/// The game always draws a 1280x720 frame; it is then scaled to fit the window or the whole monitor,
/// with black bars if the shape differs, and the mouse is mapped back into frame coordinates.
/// </summary>
partial class Game
{
    RenderTexture2D frame;
    bool fullscreen;
    Rectangle frameDest = new(0, 0, ScreenW, ScreenH);

    string DisplayModeName => fullscreen ? "Full screen" : "Windowed";

    void InitDisplay()
    {
        frame = Raylib.LoadRenderTexture(ScreenW, ScreenH);
        Raylib.SetTextureFilter(frame.Texture, TextureFilter.Bilinear);
        settings = Storage.LoadSettings();
        if (settings.Fullscreen) SetFullscreen(true, save: false);
        UpdateLetterbox();
    }

    void UnloadDisplay() => Raylib.UnloadRenderTexture(frame);

    /// <summary>Switches between a borderless full-screen window and a normal one.</summary>
    void SetFullscreen(bool on, bool save = true)
    {
        if (on != fullscreen)
        {
            Raylib.ToggleBorderlessWindowed();
            fullscreen = on;
        }
        if (save) { settings.Fullscreen = fullscreen; Storage.SaveSettings(settings); }
        UpdateLetterbox();
    }

    void ToggleFullscreen()
    {
        SetFullscreen(!fullscreen);
        Log($"Display: {DisplayModeName.ToLower()}. (F11 or Alt+Enter to switch.)", Gray);
    }

    /// <summary>F11 or Alt+Enter switch the display mode at any time. True if it switched (the key is used up).</summary>
    bool DisplayKeys()
    {
        bool alt = Raylib.IsKeyDown(KeyboardKey.LeftAlt) || Raylib.IsKeyDown(KeyboardKey.RightAlt);
        if (!Raylib.IsKeyPressed(KeyboardKey.F11) && !(alt && Raylib.IsKeyPressed(KeyboardKey.Enter))) return false;
        ToggleFullscreen();
        return true;
    }

    /// <summary>Fits the 1280x720 frame into the window and maps the mouse back into the frame.</summary>
    void UpdateLetterbox()
    {
        float sw = Raylib.GetScreenWidth(), sh = Raylib.GetScreenHeight();
        if (sw < 1 || sh < 1) return;
        float s = MathF.Min(sw / ScreenW, sh / ScreenH);
        float w = ScreenW * s, h = ScreenH * s;
        frameDest = new Rectangle(MathF.Floor((sw - w) / 2), MathF.Floor((sh - h) / 2), w, h);
        Raylib.SetMouseOffset(-(int)frameDest.X, -(int)frameDest.Y);
        Raylib.SetMouseScale(1f / s, 1f / s);
    }

    /// <summary>Shows the finished frame on screen, scaled to fit.</summary>
    void PresentFrame()
    {
        UpdateLetterbox();
        Raylib.BeginDrawing();
        Raylib.ClearBackground(C(0, 0, 0));
        Raylib.DrawTexturePro(frame.Texture, new Rectangle(0, 0, ScreenW, -ScreenH), frameDest, Vector2.Zero, 0, White);
        Raylib.EndDrawing();
    }
}
