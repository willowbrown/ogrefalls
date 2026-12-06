using System.Numerics;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// Smooth ground foliage: bushes and shrubs built from lumpy leaf clumps, baked into each ground
/// chunk and drawn with the lit shader, so they're shaded by their curves like the trees.
/// </summary>
partial class Game
{
    /// <summary>Collects smooth geometry for one chunk, starting a new mesh before it outgrows 16-bit indices.</summary>
    sealed class FoliageBuilder
    {
        readonly List<SmoothBuilder> parts = new() { new() };

        public SmoothBuilder Current
        {
            get
            {
                if (parts[^1].P.Count > 58000) parts.Add(new());
                return parts[^1];
            }
        }

        /// <summary>Raises or lowers every vertex by <paramref name="dy"/> of its position.</summary>
        public void Shift(Func<Vector3, float> dy)
        {
            foreach (var part in parts)
                for (int i = 0; i < part.P.Count; i++) part.P[i] += new Vector3(0, dy(part.P[i]), 0);
        }

        public List<Mesh> Upload() => parts.Where(p => p.P.Count > 0).Select(p => p.Upload()).ToList();
    }

    /// <summary>A per-tile seed for the smooth shapes' noise.</summary>
    static int ShapeSeed(int x, int z, int salt) => (int)(Hashing.Rand01(x, z, salt) * 1_000_000);

    /// <summary>
    /// A rounded, lumpy rock resting on <paramref name="at"/> (sunk a little into the ground),
    /// <paramref name="w"/> and <paramref name="d"/> its half-widths and <paramref name="h"/> its height.
    /// It's mottled and darker low down. <paramref name="cap"/> (moss, lichen or snow) covers the
    /// upward-facing parts in patches, more of it the higher <paramref name="capAmount"/>.
    /// <paramref name="colour"/>, if given, picks the stone colour from the height above the base (0 to 1),
    /// for banded rock.
    /// </summary>
    static void Rock(FoliageBuilder fb, Vector3 at, float w, float h, float d, int seed, Color stone,
        Color? cap = null, float capAmount = 0.4f, float lump = 0.35f, float turn = 0f, Func<float, Color>? colour = null, float square = 0.35f)
    {
        float ry = h / 1.75f;
        var c = at + new Vector3(0, h - ry, 0);
        float cs = MathF.Cos(turn), sn = MathF.Sin(turn);
        var b = fb.Current;
        int start = b.P.Count;
        b.Blob(c, new(w, ry, d), lump, seed, (p, n) =>
        {
            float up = Math.Clamp((p.Y - at.Y) / MathF.Max(0.01f, h), 0f, 1f);
            float mottle = ValueNoise(p * 30f, 3600 + seed % 97);
            if (cap is Color cc && n.Y > 1f - capAmount * 1.4f + (ValueNoise(p * 18f, 3601 + seed % 89) - 0.5f) * 0.6f)
                return Shaded(cc, 0.88f + mottle * 0.2f);
            var baseCol = colour?.Invoke(up) ?? stone;
            return Shaded(baseCol, 0.72f + up * 0.2f + mottle * 0.22f);
        }, square > 0.5f ? 2 : 1, square); // blocky shapes need more vertices to hold their corners
        if (turn != 0f)
            for (int i = start; i < b.P.Count; i++)
            {
                var o = b.P[i] - c; var n = b.N[i];
                b.P[i] = c + new Vector3(o.X * cs - o.Z * sn, o.Y, o.X * sn + o.Z * cs);
                b.N[i] = new Vector3(n.X * cs - n.Z * sn, n.Y, n.X * sn + n.Z * cs);
            }
    }

    /// <summary>
    /// A round log or stump from <paramref name="a"/> to <paramref name="b"/>: slightly knobbly bark,
    /// <paramref name="moss"/> on the upward-facing side, and pale end grain with growth rings on the cut ends.
    /// <paramref name="flare"/> widens it towards <paramref name="a"/> (a stump's roots).
    /// </summary>
    static void Log(FoliageBuilder fb, Vector3 a, Vector3 b, float r, int seed, Color bark, Color? moss = null, Color? grain = null, float flare = 0f)
    {
        var sb = fb.Current;
        const int sides = 10, segs = 6;
        var axis = Vector3.Normalize(b - a);
        var side = Vector3.Normalize(Vector3.Cross(axis, MathF.Abs(axis.Y) < 0.95f ? Vector3.UnitY : Vector3.UnitX));
        var up = Vector3.Cross(side, axis);
        Color endGrain = grain ?? C(196, 164, 116);
        int start = sb.P.Count;
        for (int i = 0; i <= segs; i++)
        {
            float t = i / (float)segs;
            var c = Vector3.Lerp(a, b, t);
            float rr = r * (1f + flare * (1f - t) * (1f - t));
            for (int s = 0; s <= sides; s++)
            {
                float ang = s * MathF.Tau / sides;
                var dir = side * MathF.Cos(ang) + up * MathF.Sin(ang);
                float knob = 1f + (ValueNoise(c * 25f + dir * 3f, 3700 + seed % 101) - 0.5f) * 0.18f;
                var p = c + dir * rr * knob;
                Color col;
                if (moss is Color mc && dir.Y > 0.35f + (ValueNoise(p * 20f, 3701 + seed % 83) - 0.5f) * 0.5f) col = Shaded(mc, 0.85f + dir.Y * 0.2f);
                else col = Shaded(bark, 0.78f + ValueNoise(new Vector3(ang * 2f, t * 14f, seed % 50), 3702) * 0.35f);
                sb.Vert(p, dir, col);
            }
        }
        for (int i = 0; i < segs; i++)
            for (int s = 0; s < sides; s++)
            {
                int i0 = start + i * (sides + 1) + s, i1 = i0 + 1, j0 = i0 + sides + 1, j1 = j0 + 1;
                sb.Triangle(i0, j0, i1); sb.Triangle(i1, j0, j1);
            }
        // Cut ends: a disc of end grain with darker growth rings and a bark rim.
        foreach (var (end, n, rr) in new[] { (a, -axis, r * (1f + flare)), (b, axis, r) })
        {
            const int rings = 3;
            int centre = sb.Vert(end, n, Shaded(endGrain, 0.8f));
            int prev = -1;
            for (int k = 1; k <= rings; k++)
            {
                int first = sb.P.Count;
                float f = k / (float)rings;
                Color col = k == rings ? Shaded(bark, 0.8f) : k % 2 == 0 ? Shaded(endGrain, 0.82f) : endGrain;
                for (int s = 0; s <= sides; s++)
                {
                    float ang = s * MathF.Tau / sides;
                    sb.Vert(end + (side * MathF.Cos(ang) + up * MathF.Sin(ang)) * rr * f * 0.98f, n, col);
                }
                for (int s = 0; s < sides; s++)
                    if (prev < 0) sb.Triangle(centre, first + s, first + s + 1);
                    else { sb.Triangle(prev + s, first + s, prev + s + 1); sb.Triangle(prev + s + 1, first + s, first + s + 1); }
                prev = first;
            }
        }
    }

    /// <summary>
    /// A ribbed, rounded stem swept along <paramref name="path"/> (which must lie in a plane containing
    /// <paramref name="planeNormal"/>'s perpendicular), ending in a dome: a cactus trunk or arm.
    /// The grooves between the ribs are darker.
    /// </summary>
    static void RibbedStem(SmoothBuilder b, IReadOnlyList<Vector3> path, Vector3 planeNormal, float r, int ribs, Color green, Color groove, int seed)
    {
        const int sides = 24;
        Color Col(float ang, Vector3 p)
        {
            float rib = MathF.Cos(ribs * ang);
            var c = rib < -0.35f ? groove : green;
            return Shaded(c, 0.86f + ValueNoise(p * 60f, 3900 + seed % 61) * 0.24f);
        }
        void Ring(Vector3 c, Vector3 t, float rr, float lift)
        {
            var n1 = planeNormal;
            var n2 = Vector3.Normalize(Vector3.Cross(t, n1));
            for (int s = 0; s <= sides; s++)
            {
                float ang = s * MathF.Tau / sides;
                var dir = n1 * MathF.Cos(ang) + n2 * MathF.Sin(ang);
                float fluted = rr * (1f + 0.1f * MathF.Cos(ribs * ang));
                var p = c + dir * fluted;
                b.Vert(p, Vector3.Normalize(dir * (1f - lift) + t * lift), Col(ang, p));
            }
        }
        int start = b.P.Count, rings = 0;
        for (int i = 0; i < path.Count; i++)
        {
            var t = Vector3.Normalize(i + 1 < path.Count ? path[i + 1] - path[i] : path[i] - path[i - 1]);
            Ring(path[i], t, r, 0f);
            rings++;
        }
        // The rounded top.
        var end = path[^1];
        var tEnd = Vector3.Normalize(path[^1] - path[^2]);
        for (int k = 1; k <= 4; k++)
        {
            float phi = k / 4f * MathF.PI / 2 * 0.92f;
            Ring(end + tEnd * r * MathF.Sin(phi), tEnd, r * MathF.Cos(phi), MathF.Sin(phi));
            rings++;
        }
        for (int i = 0; i < rings - 1; i++)
            for (int s = 0; s < sides; s++)
            {
                int i0 = start + i * (sides + 1) + s, i1 = i0 + 1, j0 = i0 + sides + 1, j1 = j0 + 1;
                b.Triangle(i0, j0, i1); b.Triangle(i1, j0, j1);
            }
        int apex = b.Vert(end + tEnd * r, tEnd, Col(0, end));
        int last = start + (rings - 1) * (sides + 1);
        for (int s = 0; s < sides; s++) b.Triangle(last + s, apex, last + s + 1);
    }

    /// <summary>
    /// A saguaro: a tall ribbed trunk with a domed top and arms that reach out and curve upwards,
    /// sometimes with a pink flower on top.
    /// </summary>
    static void Cactus(FoliageBuilder fb, Vector3 at, float h, int arms, float armAngle, int seed, bool flower)
    {
        var b = fb.Current;
        var rng = new Random(seed);
        Color green = C(76, 136, 72), groove = C(46, 94, 50);
        const float r = 0.04f;
        var trunk = new List<Vector3>();
        for (int i = 0; i <= 4; i++) trunk.Add(at + new Vector3(0, -0.02f + (h - r) * i / 4f, 0));
        RibbedStem(b, trunk, Vector3.UnitX, r, 8, green, groove, seed);
        for (int a = 0; a < arms; a++)
        {
            float ang = armAngle + a * MathF.PI + (rng.NextSingle() - 0.5f) * 0.6f;
            var outward = new Vector3(MathF.Cos(ang), 0, MathF.Sin(ang));
            var across = new Vector3(-outward.Z, 0, outward.X);
            float y0 = h * (0.35f + rng.NextSingle() * 0.25f), reach = 0.07f + rng.NextSingle() * 0.04f, rise = 0.1f + rng.NextSingle() * 0.1f;
            var arm = new List<Vector3>();
            // Out from the trunk, round an elbow, then straight up.
            for (int i = 0; i <= 6; i++)
            {
                float t = i / 6f * MathF.PI / 2;
                arm.Add(at + new Vector3(0, y0, 0) + outward * (reach * MathF.Sin(t)) + Vector3.UnitY * (reach * (1f - MathF.Cos(t))));
            }
            var elbowTop = arm[^1];
            arm.Add(elbowTop + Vector3.UnitY * rise * 0.5f);
            arm.Add(elbowTop + Vector3.UnitY * rise);
            RibbedStem(b, arm, across, r * 0.72f, 7, green, groove, seed + a + 1);
        }
        if (flower)
            for (int k = 0; k < 3; k++)
            {
                float fa = k * MathF.Tau / 3 + rng.NextSingle();
                b.Blob(at + new Vector3(MathF.Cos(fa) * 0.018f, h + 0.005f, MathF.Sin(fa) * 0.018f), new(0.016f, 0.012f, 0.016f), 0.2f, seed + 10 + k,
                    (_, n) => n.Y > 0.6f ? C(250, 220, 120) : C(240, 120, 170), 1);
            }
    }

    /// <summary>
    /// A stalk of bamboo: a tapering, gently leaning cane of pale green sections with swollen
    /// darker joints, and narrow leaves drooping from the upper joints.
    /// </summary>
    static void BambooStalk(FoliageBuilder fb, Vector3 at, float h, Vector2 lean, int seed)
    {
        var b = fb.Current;
        var rng = new Random(seed);
        Color cane = C(120, 166, 66), caneDark = C(92, 136, 52), node = C(78, 112, 46), leaf = C(70, 140, 50), leafDark = C(46, 104, 40);
        Vector3 At(float y) { float t = y / h; return at + new Vector3(lean.X * t * t, y, lean.Y * t * t); }
        const float seg = 0.12f;
        int n = Math.Max(2, (int)(h / seg));
        for (int i = 0; i < n; i++)
        {
            float y0 = i * seg, y1 = MathF.Min(h, y0 + seg);
            float r0 = 0.017f * (1f - y0 / h * 0.35f), r1 = 0.017f * (1f - y1 / h * 0.35f);
            b.Tube(At(y0 - (i == 0 ? 0.02f : 0f)), At(y1), r0, r1, 8, (ring, u) => ring == 0 ? caneDark : cane);
            if (i < n - 1) b.Tube(At(y1 - 0.006f), At(y1 + 0.006f), r1 * 1.2f, r1 * 1.2f, 8, (_, _) => node);
            // Leaves from the upper joints.
            if (y1 > h * 0.55f && i < n - 1 || i == n - 1)
                for (int k = 0; k < 2; k++)
                {
                    float a = rng.NextSingle() * MathF.Tau;
                    var dir = new Vector3(MathF.Cos(a), 0, MathF.Sin(a));
                    var side = new Vector3(-dir.Z, 0, dir.X);
                    var root = At(y1);
                    float len = 0.1f + rng.NextSingle() * 0.06f;
                    const int m = 5;
                    int[] l = new int[m + 1], rgt = new int[m + 1];
                    for (int j = 0; j <= m; j++)
                    {
                        float t = j / (float)m;
                        var c = root + dir * (t * len) + new Vector3(0, 0.03f * t - 0.07f * t * t, 0);
                        float w = 0.014f * MathF.Sin(MathF.PI * MathF.Min(1f, t * 1.15f + 0.08f));
                        var up = Vector3.Normalize(Vector3.UnitY - dir * (0.03f - 0.14f * t));
                        var col = Mix(leafDark, leaf, t);
                        l[j] = b.Vert(c - side * w, up, col);
                        rgt[j] = b.Vert(c + side * w, up, col);
                    }
                    for (int j = 0; j < m; j++) { b.Triangle(l[j], rgt[j], l[j + 1]); b.Triangle(rgt[j], rgt[j + 1], l[j + 1]); }
                }
        }
    }

    /// <summary>A mushroom: a pale stem and a domed cap, red with white spots or plain brown.</summary>
    static void Mushroom(FoliageBuilder fb, Vector3 at, float h, float cap, bool red, int seed)
    {
        var b = fb.Current;
        Color stem = C(232, 226, 210), gills = C(214, 196, 168), top = red ? C(200, 40, 35) : C(150, 105, 60);
        b.Tube(at - new Vector3(0, 0.01f, 0), at + new Vector3(0, h, 0), cap * 0.32f, cap * 0.26f, 6, (_, _) => stem);
        b.Blob(at + new Vector3(0, h, 0), new(cap, cap * 0.62f, cap), 0.12f, seed, (p, n) =>
        {
            if (n.Y < -0.1f) return gills;
            if (red && ValueNoise(p * 160f, 3800 + seed % 71) > 0.72f) return C(248, 246, 240);
            return Shaded(top, 0.8f + MathF.Max(0f, n.Y) * 0.3f);
        }, 1);
    }

    /// <summary>
    /// A bush standing at <paramref name="at"/>: a main clump on top with smaller ones around it,
    /// dark underneath and lighter where the leaves face the sky. <paramref name="radius"/> is
    /// roughly its half-width and <paramref name="height"/> its height. Berries, if given, are
    /// dotted over the outside.
    /// </summary>
    static void Bush(FoliageBuilder fb, Vector3 at, float radius, float height, int seed, Color dark, Color light, Color? berry = null, float flatten = 0.85f)
    {
        var b = fb.Current;
        var rng = new Random(seed);
        int clumps = 4 + rng.Next(3);
        var placed = new List<(Vector3 c, float r)>();
        for (int i = 0; i < clumps; i++)
        {
            float r = radius * (i == 0 ? 0.75f : 0.45f + rng.NextSingle() * 0.25f);
            float a = i * MathF.Tau / Math.Max(1, clumps - 1) + rng.NextSingle() * 0.7f;
            float d = i == 0 ? 0f : radius * (0.4f + rng.NextSingle() * 0.3f);
            float ry = r * flatten;
            // The main clump crowns the bush; the others sit lower around it, sunk a little into the ground.
            float y = i == 0 ? MathF.Max(ry * 0.7f, height - ry) : ry * 0.55f + rng.NextSingle() * MathF.Max(0f, height - ry * 1.6f) * 0.6f;
            var c = at + new Vector3(MathF.Cos(a) * d, y, MathF.Sin(a) * d);
            placed.Add((c, r));
            int s = seed * 7 + i;
            b.Blob(c, new(r, ry, r), 0.55f, s, (p, n) =>
            {
                float t = Math.Clamp(n.Y * 0.45f + 0.4f + (p.Y - at.Y) / MathF.Max(0.01f, height) * 0.35f, 0f, 1f);
                float spot = ValueNoise(p * 40f, 3500 + s);
                return Shaded(Mix(dark, light, t), 0.82f + spot * 0.32f);
            }, 1);
        }
        if (berry is Color bc)
            for (int k = 0; k < 7; k++)
            {
                var (c, r) = placed[rng.Next(placed.Count)];
                float a = rng.NextSingle() * MathF.Tau, up = 0.1f + rng.NextSingle() * 0.7f;
                var dir = Vector3.Normalize(new Vector3(MathF.Cos(a), up, MathF.Sin(a)));
                var p = c + new Vector3(dir.X * r, dir.Y * r * flatten, dir.Z * r) * 0.97f;
                float br = 0.011f + rng.NextSingle() * 0.005f;
                b.Blob(p, new(br, br, br), 0.1f, seed + 50 + k, (_, n) => Shaded(bc, 0.8f + MathF.Max(0f, n.Y) * 0.35f), 0);
            }
    }
}
