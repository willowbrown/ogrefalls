using System.Numerics;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// A smooth, rounded 3D figure built from a pixel-art sprite. The sprite's outline is softened
/// by sampling it between pixels, the body swells thickest in the middle and rounds off at the
/// edges, and Surface Nets turns that into one smooth skin. The sprite's colours are painted on.
/// </summary>
sealed class SmoothFigure
{
    /// <summary>The whole figure, or everything but the legs when it has them.</summary>
    public readonly Mesh Mesh;
    /// <summary>Sprite height in pixels; the model is scaled so this matches the requested size.</summary>
    public readonly int H;
    /// <summary>
    /// Figures standing on two legs (people, skeletons, ogres) get each leg as its own mesh, so the legs
    /// can swing from the hip as they walk. HipY is the pivot height and LegLen the leg's length, in pixels.
    /// Legs long enough also bend at the knee (KneeY): LegL/LegR are then the thighs and ShinL/ShinR the shins.
    /// </summary>
    public readonly bool HasLegs, HasKnees;
    public readonly Mesh LegL, LegR, ShinL, ShinR;
    public readonly float HipY, LegLen, KneeY;

    /// <param name="back">Optional back view with the same outline (people have one): painted on the far side,
    /// so the figure shows the back of a head and a back instead of its face twice.</param>
    public unsafe SmoothFigure(Texture2D tex, Texture2D? back = null)
    {
        static Color[] Pixels(Texture2D t, out int w, out int h)
        {
            var img = Raylib.LoadImageFromTexture(t);
            w = img.Width; h = img.Height;
            var p = new Color[w * h];
            Color* cols = Raylib.LoadImageColors(img);
            for (int i = 0; i < p.Length; i++) p[i] = cols[i];
            Raylib.UnloadImageColors(cols);
            Raylib.UnloadImage(img);
            return p;
        }
        var px = Pixels(tex, out int w, out int h);
        Color[]? pxBack = null;
        if (back is Texture2D bt)
        {
            pxBack = Pixels(bt, out int bw, out int bh);
            if (bw != w || bh != h) pxBack = null;
        }
        H = h;

        bool Solid(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && px[y * w + x].A >= 128;

        // Distance (in pixels) from each solid pixel to the outline, so the centre bulges out.
        var dist = new int[w * h];
        var q = new Queue<(int, int)>();
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (!Solid(x, y)) continue;
                bool edge = !Solid(x - 1, y) || !Solid(x + 1, y) || !Solid(x, y - 1) || !Solid(x, y + 1);
                dist[y * w + x] = edge ? 1 : 0;
                if (edge) q.Enqueue((x, y));
            }
        int[] dx = { 1, -1, 0, 0 }, dy = { 0, 0, 1, -1 };
        while (q.Count > 0)
        {
            var (x, y) = q.Dequeue();
            for (int k = 0; k < 4; k++)
            {
                int nx = x + dx[k], ny = y + dy[k];
                if (Solid(nx, ny) && dist[ny * w + nx] == 0) { dist[ny * w + nx] = dist[y * w + x] + 1; q.Enqueue((nx, ny)); }
            }
        }
        // How thick (half-depth, in pixels) the body is at each pixel: thickest in the middle.
        var half = new float[w * h];
        float maxHalf = 0;
        for (int i = 0; i < w * h; i++)
            if (px[i].A >= 128) { half[i] = 0.7f + MathF.Min(dist[i] - 1, 4) * 0.6f; maxHalf = MathF.Max(maxHalf, half[i]); }

        // Sample between pixels so outlines and the body's swell come out smooth.
        float Bil(Func<int, int, float> at, float fx, float fy)
        {
            int x0 = (int)MathF.Floor(fx), y0 = (int)MathF.Floor(fy);
            float tx = fx - x0, ty = fy - y0;
            float a = at(x0, y0) + (at(x0 + 1, y0) - at(x0, y0)) * tx;
            float b = at(x0, y0 + 1) + (at(x0 + 1, y0 + 1) - at(x0, y0 + 1)) * tx;
            return a + (b - a) * ty;
        }
        float Depth(int x, int y) => Solid(x, y) ? half[y * w + x] : 0f;

        const int U = 3; // grid points per pixel
        int gw = w * U + 3, gh = h * U + 3, nzHalf = (int)MathF.Ceiling((maxHalf + 1f) * U) + 1, nz = nzHalf * 2 + 1;
        // The density field of the pixels in one part (the body or a leg); the swell comes from the whole outline.
        float[,,] Field(bool[] part)
        {
            float Alpha(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && part[y * w + x] ? 1f : 0f;
            var v = new float[gw, gh, nz];
            for (int gx = 0; gx < gw; gx++)
                for (int gy = 0; gy < gh; gy++)
                {
                    float fx = (gx - 1) / (float)U - 0.5f, fy = (gy - 1) / (float)U - 0.5f;
                    float a = Bil(Alpha, fx, fy), d = Bil(Depth, fx, fy);
                    for (int gz = 0; gz < nz; gz++)
                    {
                        float fz = MathF.Abs((gz - nzHalf) / (float)U);
                        v[gx, gy, gz] = MathF.Min(a - 0.5f, (d - fz) * 0.5f);
                    }
                }
            return v;
        }

        Color ColourAt(Vector3 g)
        {
            // +z faces the viewer (the front); the far half takes its colours from the back view.
            var src = pxBack != null && g.Z < nzHalf ? pxBack : px;
            int ix = Math.Clamp((int)((g.X - 1) / U), 0, w - 1), iy = Math.Clamp((int)((g.Y - 1) / U), 0, h - 1);
            if (Solid(ix, iy)) return src[iy * w + ix];
            for (int r = 1; r <= 2; r++)
                for (int oy = -r; oy <= r; oy++)
                    for (int ox = -r; ox <= r; ox++)
                        if (Solid(ix + ox, iy + oy)) return src[(iy + oy) * w + ix + ox];
            return C(128, 128, 128);
        }

        // Model space: x across (centred), y up from the feet, z towards the viewer. One unit = one pixel.
        Mesh Build(bool[] part)
        {
            var b = new Game.SmoothBuilder();
            b.SurfaceNets(Field(part), g => new Vector3((g.X - 1) / U - w / 2f, h - (g.Y - 1) / U, (g.Z - nzHalf) / U), ColourAt);
            return b.Upload();
        }

        var all = new bool[w * h];
        for (int i = 0; i < all.Length; i++) all[i] = px[i].A >= 128;
        if (FindLegs(all, w, h, out var left, out var right, out int hip, out int bottom))
        {
            HasLegs = true;
            HipY = h - hip;
            LegLen = bottom - hip + 1;
            // Four rows of leg or more: thigh above the knee, shin below.
            int knee = (int)LegLen >= 4 ? hip + (int)LegLen / 2 : int.MaxValue;
            HasKnees = knee != int.MaxValue;
            KneeY = h - knee;
            var body = (bool[])all.Clone();
            (bool[] thigh, bool[] shin) Leg(HashSet<int> pixels)
            {
                var t = new bool[w * h]; var s = new bool[w * h];
                foreach (int i in pixels)
                {
                    body[i] = false;
                    int y = i / w;
                    if (y >= knee)
                    {
                        s[i] = true;
                        // The shin reaches one row up into the thigh, so the knee stays closed as it bends.
                        if (y == knee && all[i - w]) s[i - w] = true;
                    }
                    else t[i] = true;
                    // Reach one row up into the body, so no gap opens at the hip when the leg swings.
                    if (y == hip && all[i - w]) t[i - w] = true;
                }
                return (t, s);
            }
            var (thighL, shinL) = Leg(left); var (thighR, shinR) = Leg(right);
            Mesh = Build(body); LegL = Build(thighL); LegR = Build(thighR);
            if (HasKnees) { ShinL = Build(shinL); ShinR = Build(shinR); }
        }
        else Mesh = Build(all);
    }

    /// <summary>
    /// Looks for two legs: below some row (the hip) the figure splits into separate pieces reaching the
    /// ground, and the nearest piece either side of the middle are a matching pair. Things held at the
    /// side (a staff down to the ground) are further out and stay with the body. Beasts drawn side-on
    /// (legs not a mirrored pair), blobs and robes without feet showing have no legs.
    /// </summary>
    static bool FindLegs(bool[] solid, int w, int h, out HashSet<int> left, out HashSet<int> right, out int hip, out int bottom)
    {
        left = right = new HashSet<int>(); hip = -1;
        int floor = -1; // the lowest row with anything in it
        for (int y = h - 1; y >= 0 && floor < 0; y--)
            for (int x = 0; x < w; x++) if (solid[y * w + x]) { floor = y; break; }
        bottom = floor;
        if (floor < 2) return false;

        for (int top = floor; top >= 1; top--)
        {
            // Pieces of the figure within rows top..floor.
            var comp = new int[w * h]; Array.Fill(comp, -1);
            var pieces = new List<HashSet<int>>();
            for (int y = top; y <= floor; y++)
                for (int x = 0; x < w; x++)
                {
                    int s = y * w + x;
                    if (!solid[s] || comp[s] >= 0) continue;
                    var set = new HashSet<int>(); var st = new Stack<int>(); st.Push(s); comp[s] = pieces.Count;
                    while (st.Count > 0)
                    {
                        int i = st.Pop(); set.Add(i);
                        int ix = i % w, iy = i / w;
                        foreach (var (nx, ny) in new[] { (ix + 1, iy), (ix - 1, iy), (ix, iy + 1), (ix, iy - 1) })
                        {
                            if (nx < 0 || nx >= w || ny < top || ny > floor) continue;
                            int n = ny * w + nx;
                            if (solid[n] && comp[n] < 0) { comp[n] = pieces.Count; st.Push(n); }
                        }
                    }
                    pieces.Add(set);
                }
            // Of the pieces standing on the ground, the nearest to the middle on each side.
            float mid = w / 2f;
            HashSet<int>? l = null, r = null; float ld = float.MaxValue, rd = float.MaxValue, lc = 0, rc = 0;
            foreach (var p in pieces)
            {
                if (!p.Any(i => i / w == floor)) continue;
                int minX = p.Min(i => i % w), maxX = p.Max(i => i % w);
                float c = (float)p.Average(i => i % w + 0.5);
                if (maxX + 1 <= mid && mid - c < ld) { l = p; ld = mid - c; lc = c; }
                else if (minX >= mid && c - mid < rd) { r = p; rd = c - mid; rc = c; }
            }
            bool pair = l != null && r != null && MathF.Abs((mid - lc) - (rc - mid)) <= 1.01f
                        && l.Count(i => i / w == top) > 0 && r.Count(i => i / w == top) > 0;
            if (!pair) break;
            left = l!; right = r!; hip = top;
        }
        return hip >= 0;
    }
}

partial class Game
{
    readonly Dictionary<string, SmoothFigure> figures = new();
    readonly Dictionary<object, float> facing = new(ReferenceEqualityComparer.Instance);
    GameMap? facingMap;

    SmoothFigure Figure(string key)
    {
        if (!figures.TryGetValue(key, out var m))
            figures[key] = m = new SmoothFigure(spr[key], spr.TryGetValue(key + ":back", out var back) ? back : null);
        return m;
    }

    void UnloadFigures()
    {
        foreach (var f in figures.Values)
        {
            Raylib.UnloadMesh(f.Mesh);
            if (f.HasLegs) { Raylib.UnloadMesh(f.LegL); Raylib.UnloadMesh(f.LegR); }
            if (f.HasKnees) { Raylib.UnloadMesh(f.ShinL); Raylib.UnloadMesh(f.ShinR); }
        }
        figures.Clear();
    }

    /// <summary>Where each walker is in its stride: last place seen, stride phase, and how far its legs swing (0-1).</summary>
    sealed class Gait { public Vector2 Last; public float Phase, Amp; public bool Seen; }
    readonly Dictionary<object, Gait> gaits = new(ReferenceEqualityComparer.Instance);
    readonly object meGait = new(), hostGait = new();
    const float LegSwing = 0.6f;  // radians either way at full stride
    const float KneeBend = 0.95f; // radians the knee of the stepping leg bends as it comes through
    const float BodySway = 0.07f; // radians the body rocks side to side onto the standing leg

    /// <summary>Where a walker is in its stride (Phase, radians) and how much it is walking (Amp, 0-1).</summary>
    readonly record struct Step(float Phase, float Amp);

    /// <summary>
    /// Where a walker is in its stride this frame. The stride moves on with the distance walked, not the
    /// clock, so faster walkers step faster and feet don't skate; the legs ease back to straight when it stops.
    /// </summary>
    Step Stride(object who, Vector2 pos, float size)
    {
        if (!gaits.TryGetValue(who, out var g)) gaits[who] = g = new Gait();
        float dt = MathF.Max(Raylib.GetFrameTime(), 1e-4f);
        float d = g.Seen ? Vector2.Distance(pos, g.Last) : 0f;
        if (d > 1.5f) d = 0f; // teleported (doors, new map)
        g.Last = pos; g.Seen = true;
        g.Phase = (g.Phase + d / (1.5f * size) * MathF.Tau) % MathF.Tau;
        bool moving = d / dt > 0.15f;
        g.Amp += ((moving ? 1f : 0f) - g.Amp) * MathF.Min(1f, dt * (moving ? 10f : 6f));
        // Coming to a stop, finish the step towards standing rather than freezing mid-stride.
        if (!moving && g.Amp > 0.01f) g.Phase += (MathF.Round(g.Phase / MathF.PI) * MathF.PI - g.Phase) * MathF.Min(1f, dt * 8f);
        return new Step(g.Phase, g.Amp);
    }

    // 3D models walk on their own legs (or fly); only the old blob figures without legs hop along.
    bool HasLegs(string key) => CharacterModelFor(key) != null || Figure(key).HasLegs;

    static float WrapAngle(float a)
    {
        while (a > MathF.PI) a -= MathF.Tau;
        while (a < -MathF.PI) a += MathF.Tau;
        return a;
    }

    /// <summary>
    /// Turns a creature smoothly: towards where it is walking while it moves, otherwise towards the
    /// player, so you see it from the side and back as it turns.
    /// </summary>
    float Facing(object who, Vector2 from, Vector2 to, Vector3 pos, bool moving, bool turnToViewer = true)
    {
        bool known = facing.TryGetValue(who, out float cur);
        float target;
        if (moving && from != to) target = MathF.Atan2(to.X - from.X, to.Y - from.Y);
        else if (!known || (turnToViewer && MathF.Max(MathF.Abs(camPos.X - pos.X), MathF.Abs(camPos.Z - pos.Z)) < 3.5f))
            target = MathF.Atan2(camPos.X - pos.X, camPos.Z - pos.Z);
        else target = cur; // far away: keep looking the way it last went
        if (!known) cur = target;
        cur += WrapAngle(target - cur) * MathF.Min(1f, Raylib.GetFrameTime() * 7f);
        facing[who] = WrapAngle(cur);
        return cur;
    }

    /// <summary>The colour to light a figure standing at <paramref name="centre"/> (and sets the light direction).</summary>
    Color FigureLight(Vector3 centre, float boost, Color? tint)
    {
        var lit = Shade(centre, 1f);
        float lr = lit.R / 255f + boost, lg = lit.G / 255f + boost * 0.86f, lb = lit.B / 255f + boost * 0.63f;
        var t = tint ?? White;
        lr *= t.R / 255f; lg *= t.G / 255f; lb *= t.B / 255f;

        // Sunlight outdoors; underground and indoors the light comes from the player's torch.
        bool outdoor = map.Style == MapStyle.Outdoor;
        Vector3 L = outdoor
            ? Vector3.Normalize(new Vector3(-0.35f, 0.85f, 0.4f))
            : Vector3.Normalize(Vector3.Normalize(new Vector3(camPos.X - centre.X, 0, camPos.Z - centre.Z) + new Vector3(0, 0.001f, 0)) + new Vector3(0, 0.7f, 0));
        SetLitLight(L, outdoor ? 0.5f : 0.4f);

        return C((int)(255 * MathF.Min(lr, 1f)), (int)(255 * MathF.Min(lg, 1f)), (int)(255 * MathF.Min(lb, 1f)));
    }

    /// <summary>Draws a creature's smooth figure with its feet at <paramref name="foot"/>, <paramref name="size"/> tall.</summary>
    /// <param name="step">Where it is in its stride (<see cref="Stride"/>), for figures with legs.</param>
    /// <param name="attackAge">Seconds since it last struck (3D models play their attack); negative for none.</param>
    /// <param name="seed">Keeps neighbours' idle animations out of step.</param>
    void DrawVoxel(string key, Vector3 foot, float size, float angle, float boost, Color? tint, float squash = 1f, Step step = default,
        float attackAge = -1f, float seed = 0f)
    {
        if (CharacterModelFor(key) is { } model)
        {
            var mc = foot + new Vector3(0, size / 2, 0);
            DrawCharacterModel(model, foot, size, angle, FigureLight(mc, boost, tint), squash, step, attackAge, seed);
            return;
        }
        var m = Figure(key);
        float s = size / m.H;
        // Model space: +z is the way it faces, so turning a leg by a positive angle about x swings its foot back.
        // The left leg (-x) is forward while sin(phase) > 0 and is the one stepping through while cos(phase) > 0.
        float swing = m.HasLegs ? MathF.Sin(step.Phase) * step.Amp * LegSwing : 0f;
        float c = MathF.Cos(step.Phase) * step.Amp;
        // The stepping leg bends at the knee as it passes under the body (its foot lifts clear),
        // and the body rocks over onto the other, standing leg.
        float bendL = MathF.Max(0f, c) * KneeBend, bendR = MathF.Max(0f, -c) * KneeBend;
        float roll = m.HasLegs ? -c * BodySway : 0f;
        // A swung leg reaches less far down, so the body dips to keep both feet on the ground.
        if (m.HasLegs) foot.Y -= m.LegLen * (1f - MathF.Cos(swing)) * s * squash;
        var centre = foot + new Vector3(0, size / 2, 0);
        var col = FigureLight(centre, boost, tint);

        var mtx = Raymath.MatrixMultiply(Raymath.MatrixMultiply(Raymath.MatrixMultiply(
            Raymath.MatrixScale(s, s * squash, s), Raymath.MatrixRotateZ(roll)), Raymath.MatrixRotateY(angle)), Raymath.MatrixTranslate(foot.X, foot.Y, foot.Z));
        DrawLit(m.Mesh, mtx, col);
        if (m.HasLegs)
        {
            // Turns about a level in the model (the hip or the knee), forward and back.
            static Matrix4x4 Joint(float y, float a) => Raymath.MatrixMultiply(Raymath.MatrixMultiply(
                Raymath.MatrixTranslate(0, -y, 0), Raymath.MatrixRotateX(a)), Raymath.MatrixTranslate(0, y, 0));
            // Each leg swings from the hip, the two in opposite directions; the shin then bends at the knee.
            var hipL = Raymath.MatrixMultiply(Joint(m.HipY, -swing), mtx);
            var hipR = Raymath.MatrixMultiply(Joint(m.HipY, swing), mtx);
            DrawLit(m.LegL, hipL, col);
            DrawLit(m.LegR, hipR, col);
            if (m.HasKnees)
            {
                DrawLit(m.ShinL, Raymath.MatrixMultiply(Joint(m.KneeY, bendL), hipL), col);
                DrawLit(m.ShinR, Raymath.MatrixMultiply(Joint(m.KneeY, bendR), hipR), col);
            }
        }
    }

    /// <summary>All the people and monsters, as solid models.</summary>
    void DrawCreatures()
    {
        if (facingMap != map) { facing.Clear(); gaits.Clear(); facingMap = map; }
        int R = ViewRadius;
        bool Near(float x, float z) => MathF.Abs(x - px) <= R && MathF.Abs(z - pz) <= R;
        // Real time: everyone's To is where they stand now and From where they were a frame ago,
        // so a walker faces the way it is going. Townsfolk still glide from square to square (npcAnim).
        float nt = Ease(npcAnim);
        float Breathe(int seed) => 1f + 0.025f * MathF.Sin(time * 3f + seed * 1.7f);
        float Bob(Vector2 from, Vector2 to, int seed) => from != to ? MathF.Abs(MathF.Sin(time * 11f + seed)) * 0.035f : 0f;
        // Figures with legs walk on them (the body dips with each step in DrawVoxel); the rest hop along.
        float Lift(string key, Vector2 from, Vector2 to, int seed) => HasLegs(key) ? 0f : Bob(from, to, seed);

        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableBackfaceCulling();
        foreach (var n in map.Npcs)
        {
            var p2 = Vector2.Lerp(n.From, n.To, nt);
            if (!Near(p2.X, p2.Y)) continue;
            bool legs = HasLegs(n.Sprite);
            var foot = new Vector3(p2.X, !legs && npcAnim < 1f && n.From != n.To ? MathF.Sin(nt * MathF.PI) * 0.05f : 0f, p2.Y);
            DrawVoxel(n.Sprite, foot, 0.84f, Facing(n, n.From, n.To, foot, npcAnim < 1f), 0f, null, Breathe(n.X * 7 + n.Z),
                legs ? Stride(n, p2, 0.84f) : default, seed: n.X * 7 + n.Z);
        }

        // You, seen from behind. The figure lunges forward a little when you swing.
        if (state != GameState.Title && camDist > 0.5f && !(IsGuest && meFallen))
        {
            float since = time - swingTime;
            float lunge = since < 0.25f ? MathF.Sin(since / 0.25f * MathF.PI) * 0.16f : 0f;
            string key = SpriteFor(playerClass);
            var foot = new Vector3(posTo.X, Lift(key, posFrom, posTo, 0) + JumpY, posTo.Y) + camFlat * lunge;
            DrawVoxel(key, foot, 0.84f, MathF.Atan2(camFlat.X, camFlat.Z), 0f,
                hurtFlash > 0 ? C(255, 110, 100) : null, Breathe(1), Stride(meGait, posTo, 0.84f), since);
        }

        for (int i = 0; i < party.Count; i++)
        {
            var c = party[i];
            if (IsGuest && c.Remote) continue; // that's me, drawn above
            var foot = new Vector3(c.To.X, Lift(c.Sprite, c.From, c.To, i * 3 + 1) + (c.Remote ? HopHeight(time - c.NetJumpAt) : 0f), c.To.Y);
            float angle = c.Remote ? c.NetYaw : Facing(c, c.From, c.To, foot, true, turnToViewer: false);
            DrawVoxel(c.Sprite, foot, 0.84f, angle, 0f, c.Hurt > 0 ? C(255, 90, 80) : null, Breathe(i * 5 + 3), Stride(c, c.To, 0.84f), time - c.AttackAt, i * 3 + 1);
        }
        // Co-op guest: the party leader (the host) is drawn as a figure too.
        if (IsGuest && joined)
        {
            var foot = new Vector3(hostTo.X, Lift(hostSprite, hostFrom, hostTo, 7) + HopHeight(time - hostJumpAt), hostTo.Y);
            DrawVoxel(hostSprite, foot, 0.84f, hostYawRad, 0f, null, Breathe(97), Stride(hostGait, hostTo, 0.84f), seed: 97);
        }
        foreach (var e in map.Enemies)
        {
            if (!Near(e.To.X, e.To.Y)) continue;
            var foot = EnemyFoot(e);
            bool flying = e.Has(Trait.Flying);
            bool sea = e.Def.Key == "oldgnasher";   // GameGnasher.cs: he rises out of the water
            if (sea && (e.Sink > 0.95f || !e.Awake)) continue;
            if (!flying && !sea) foot.Y = Lift(e.Def.Key, e.From, e.To, e.NetId + e.X);
            bool boss = e.Has(Trait.Boss);
            DrawVoxel(e.Def.Key, foot, e.Def.Size, Facing(e, e.From, e.To, foot, true),
                boss && map.Style != MapStyle.Outdoor ? 0.35f : 0f, e.Hurt > 0 ? C(255, 90, 80) : time < e.FrozenUntil ? C(150, 205, 255) : null, Breathe(e.NetId * 13 + e.Def.Key.Length),
                flying ? default : Stride(e, e.To, e.Def.Size), time - e.AttackAt, e.NetId + e.X * 3);
        }
        Rlgl.SetTexture(0);
        Rlgl.DrawRenderBatchActive();
        Rlgl.EnableBackfaceCulling();
    }
}
