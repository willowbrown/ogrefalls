using System.Numerics;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// Free 3D aiming. The view can look up and down as well as round, and every shot the player fires
/// (arrows, fire scrolls, Firebolt) follows a ray from the eye through the centre of the screen,
/// where the crosshair is. The ray hits the first creature body, wall, floor or roof it meets.
/// </summary>
partial class Game
{
    const float MaxPitch = 55f;          // how far you can look up or down, in degrees
    const float PitchKeySpeed = 70f;     // degrees per second while Page Up / Page Down is held
    const float ShotRange = 8.5f;        // arrows and Firebolt reach this far (in tiles, along the ray)
    const float FireScrollRange = 9.5f;

    /// <summary>The direction you face for a yaw (0 = north) and pitch (+ = up), both in degrees.</summary>
    static Vector3 LookDir(float yawDeg, float pitchDeg)
    {
        float y = yawDeg * MathF.PI / 180f, p = pitchDeg * MathF.PI / 180f;
        return new Vector3(MathF.Sin(y) * MathF.Cos(p), MathF.Sin(p), -MathF.Cos(y) * MathF.Cos(p));
    }

    /// <summary>Where the eye is and which way the centre of the screen points, right now.</summary>
    (Vector3 eye, Vector3 fwd) CurrentView() => (CameraEye(posTo, yaw, pitch), LookDir(yaw, pitch));

    void SetPitch(float deg) => pitch = pitchTarget = Math.Clamp(deg, -MaxPitch, MaxPitch);

    /// <summary>Page Up / Page Down look up and down; Home looks straight ahead again.</summary>
    void UpdatePitchKeys(float dt)
    {
        int k = (Raylib.IsKeyDown(KeyboardKey.PageUp) ? 1 : 0) - (Raylib.IsKeyDown(KeyboardKey.PageDown) ? 1 : 0);
        if (k != 0) SetPitch(pitchTarget + k * PitchKeySpeed * dt);
        if (Raylib.IsKeyPressed(KeyboardKey.Home)) pitchTarget = 0f;
    }

    /// <summary>Feet of a creature where it is drawn (flying ones hover and bob), matching DrawCreatures.</summary>
    Vector3 EnemyFoot(Enemy e)
    {
        float y = e.Has(Trait.Flying) ? 0.55f - e.Def.Size / 2 + MathF.Sin(time * 6f + e.NetId * 3f + e.Def.Size * 5f) * 0.07f : 0f;
        if (e.Def.Key == "oldgnasher") y = -0.45f - e.Sink * 2.4f + MathF.Sin(time * 1.7f) * 0.06f;   // risen out of the sea, or dived (GameGnasher.cs)
        return new Vector3(e.To.X, y, e.To.Y);
    }

    /// <summary>Half the width of a creature's body: an upright cylinder round its figure.</summary>
    float EnemyRadius(Enemy e)
    {
        var t = spr[e.Def.Key];
        return Math.Clamp(e.Def.Size * t.Width / t.Height * 0.4f, 0.15f, 0.48f);
    }

    Vector3 EnemyCentre(Enemy e) => EnemyFoot(e) + new Vector3(0, e.Def.Size / 2, 0);

    /// <summary>True if a burst at <paramref name="at"/> comes within <paramref name="reach"/> of a foe's body.</summary>
    bool BlastReaches(Enemy e, Vector3 at, float reach)
    {
        var foot = EnemyFoot(e);
        float y = Math.Clamp(at.Y, foot.Y, foot.Y + e.Def.Size);   // nearest point on its upright axis
        float side = MathF.Max(0f, Vector2.Distance(new Vector2(at.X, at.Z), new Vector2(foot.X, foot.Z)) - EnemyRadius(e));
        float up = at.Y - y;
        return side * side + up * up <= reach * reach;
    }

    /// <summary>
    /// Follows a ray from <paramref name="eye"/> along <paramref name="dir"/> for up to <paramref name="range"/>.
    /// Returns where it stops, the tile there, the foe it struck (if any) and whether it hit something solid.
    /// </summary>
    (Vector3 end, int x, int z, Enemy? hit, bool solid) CastAim(Vector3 eye, Vector3 dir, float range)
    {
        dir = Vector3.Normalize(dir);
        bool roofed = map.Style != MapStyle.Outdoor;
        var foes = map.Enemies
            .Where(e => MathF.Abs(e.X - px) + MathF.Abs(e.Z - pz) <= range * 1.5f + 2)
            .Select(e => (e, foot: EnemyFoot(e), r: EnemyRadius(e))).ToList();

        // Nearest foe body the ray passes through: an upright cylinder from its feet to the top of its head.
        Enemy? best = null;
        float bestT = float.MaxValue;
        foreach (var (e, foot, r) in foes)
        {
            float t = RayCylinder(eye, dir, foot, r, e.Def.Size);
            if (t >= 0 && t <= range && t < bestT) { bestT = t; best = e; }
        }

        // March the ray through the world (same rules as the mouse hover) until it meets something solid.
        const float Step = 0.03f;
        Vector3 q = eye;
        for (float t = Step; t <= range; t += Step)
        {
            if (t > bestT) break;
            q = eye + dir * t;
            int tx = (int)MathF.Round(q.X), tz = (int)MathF.Round(q.Z);
            bool own = tx == px && tz == pz;
            if (!map.In(tx, tz)) return (q, tx, tz, null, true);
            var tile = map.Get(tx, tz);
            float top = tile == Tile.Mountain ? 2.2f : 1f;
            bool wall = Tiles.IsBlock(tile) || tile is Tile.Door or Tile.TownTree;
            if ((wall && q.Y <= top && !own) || q.Y <= 0f || (roofed && q.Y >= 1f))
            {
                // Step back a little so the impact (and its flash) sits on the surface, not inside it.
                var end = eye + dir * MathF.Max(Step, t - Step);
                int ex = (int)MathF.Round(end.X), ez = (int)MathF.Round(end.Z);
                return (end, ex, ez, null, true);
            }
        }
        if (best != null)
        {
            var at = eye + dir * bestT;
            return (at, best.X, best.Z, best, true);
        }
        return (q, (int)MathF.Round(q.X), (int)MathF.Round(q.Z), null, false);
    }

    /// <summary>Distance along the ray to an upright cylinder (feet at <paramref name="foot"/>), or -1 if it misses.</summary>
    static float RayCylinder(Vector3 o, Vector3 d, Vector3 foot, float r, float h)
    {
        float ox = o.X - foot.X, oz = o.Z - foot.Z;
        float a = d.X * d.X + d.Z * d.Z;
        float tIn = float.NegativeInfinity, tOut = float.PositiveInfinity;
        if (a < 1e-6f)
        {
            if (ox * ox + oz * oz > r * r) return -1;   // straight up or down, outside the body
        }
        else
        {
            float b = ox * d.X + oz * d.Z, c = ox * ox + oz * oz - r * r;
            float disc = b * b - a * c;
            if (disc < 0) return -1;
            float s = MathF.Sqrt(disc);
            tIn = (-b - s) / a; tOut = (-b + s) / a;
        }
        // Clip to the slab between feet and head.
        float y0 = foot.Y, y1 = foot.Y + h;
        if (MathF.Abs(d.Y) < 1e-6f)
        {
            if (o.Y < y0 || o.Y > y1) return -1;
        }
        else
        {
            float ta = (y0 - o.Y) / d.Y, tb = (y1 - o.Y) / d.Y;
            tIn = MathF.Max(tIn, MathF.Min(ta, tb));
            tOut = MathF.Min(tOut, MathF.Max(ta, tb));
        }
        if (tIn > tOut || tOut < 0) return -1;
        return MathF.Max(tIn, 0f);
    }

    /// <summary>The direction of a shot: given (a click on a foe), or else straight through the crosshair.</summary>
    (Vector3 eye, Vector3 dir) ShotRay(Vector3? aim)
    {
        var (eye, fwd) = CurrentView();
        return (eye, aim ?? fwd);
    }

    /// <summary>The direction from your eye to the middle of a foe's body.</summary>
    Vector3 AimAt(Enemy e) => Vector3.Normalize(EnemyCentre(e) - CurrentView().eye);

    /// <summary>Swings the view (round and up/down) to look along <paramref name="dir"/>.</summary>
    void LookAlong(Vector3 dir)
    {
        float yawDeg = MathF.Atan2(dir.X, -dir.Z) * 180f / MathF.PI;
        float diff = ((yawDeg - yawTarget) % 360f + 540f) % 360f - 180f;
        yawTarget += diff;
        pitchTarget = Math.Clamp(MathF.Asin(Math.Clamp(dir.Y, -1f, 1f)) * 180f / MathF.PI, -MaxPitch, MaxPitch);
    }

    /// <summary>A small crosshair at the centre of the view: shots go exactly here.</summary>
    void DrawCrosshair()
    {
        if (state != GameState.Playing || dialog != null) return;
        int cx = ScreenW / 2, cy = ScreenH / 2;
        var shade = C(0, 0, 0, 150);
        var ink = C(255, 255, 255, 210);
        for (int pass = 0; pass < 2; pass++)
        {
            int o = pass == 0 ? 1 : 0;
            var c = pass == 0 ? shade : ink;
            Raylib.DrawRectangle(cx - 9 + o, cy - 1 + o, 6, 2, c);
            Raylib.DrawRectangle(cx + 3 + o, cy - 1 + o, 6, 2, c);
            Raylib.DrawRectangle(cx - 1 + o, cy - 9 + o, 2, 6, c);
            Raylib.DrawRectangle(cx - 1 + o, cy + 3 + o, 2, 6, c);
        }
        Raylib.DrawRectangle(cx - 1, cy - 1, 2, 2, ink);
    }

    /// <summary>Screen row (in the low-res view) where the horizon sits for the current pitch.</summary>
    float HorizonRow()
    {
        float f = RtH / 2f / MathF.Tan(35f * MathF.PI / 180f);   // FovY is 70 degrees
        float s = Math.Clamp(camFwd.Y, -0.95f, 0.95f);   // sine of the camera's pitch
        return RtH / 2f + s / MathF.Sqrt(1f - s * s) * f;
    }
}
