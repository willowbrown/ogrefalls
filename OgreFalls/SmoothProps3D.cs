using System.Numerics;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// Smooth wells, chests and furniture, built in world units (a tile is 1 across, the foot at the
/// origin) from rounded boxes, turned shapes and lumps, and drawn with the lit shader.
/// </summary>
partial class Game
{
    static Func<Vector3, Vector3, Color> Plain(Color c) => (_, _) => c;

    /// <summary>Turns +y towards b - a and moves the origin to a.</summary>
    static Matrix4x4 FromUp(Vector3 a, Vector3 b)
    {
        var d = Vector3.Normalize(b - a);
        var axis = Vector3.Cross(Vector3.UnitY, d);
        float s = axis.Length(), c = Vector3.Dot(Vector3.UnitY, d);
        var rot = s < 1e-5f ? (c > 0 ? Matrix4x4.Identity : Matrix4x4.CreateRotationX(MathF.PI))
                            : Matrix4x4.CreateFromAxisAngle(axis / s, MathF.Atan2(s, c));
        return rot * Matrix4x4.CreateTranslation(a);
    }

    /// <summary>A closed round rod from a to e, tapering from ra to rb.</summary>
    static void Rod(SmoothBuilder b, Vector3 a, Vector3 e, float ra, float rb, int sides, Func<Vector3, Vector3, Color> colour)
    {
        float L = Vector3.Distance(a, e);
        int from = b.P.Count;
        b.Lathe(Vector3.Zero, new Vector2[] { new(0, 0), new(ra, 0), new(ra, 0), new(rb, L), new(rb, L), new(0, L) }, sides, colour);
        b.Transform(from, FromUp(a, e));
    }

    static Color Tone(Color c, int i, int salt) => Vary(c, Hashing.Rand01(i, salt, 4300));

    // ---------------------------------------------------------------- the well

    /// <summary>A round well of fitted stones with water inside, a windlass with a hanging bucket, and a tiled gable roof.</summary>
    static Mesh SmoothWell()
    {
        var b = new SmoothBuilder();
        Color stone = C(140, 134, 124), mortar = C(84, 78, 70), water = C(46, 86, 140), wood = C(112, 76, 44), dark = C(74, 48, 28);
        Color roof = C(160, 62, 46), rope = C(186, 164, 116), metal = C(92, 92, 100);

        // Mortar behind the stones, and the water.
        b.Lathe(Vector3.Zero, new Vector2[] { new(0.29f, 0), new(0.29f, 0.25f), new(0.29f, 0.25f), new(0.235f, 0.25f), new(0.235f, 0.25f), new(0.235f, 0.02f) }, 24, Plain(mortar));
        b.Lathe(new Vector3(0, 0.13f, 0), new Vector2[] { new(0.24f, 0), new(0, 0) }, 24, Plain(water));

        // Three courses of twelve stones, each course offset by half a stone.
        for (int course = 0; course < 3; course++)
            for (int i = 0; i < 12; i++)
            {
                float a = (i + (course % 2) * 0.5f) / 12f * MathF.Tau;
                int k = course * 12 + i, from = b.P.Count;
                var col = Mix(Tone(stone, k, 1), C(112, 118, 100), Hashing.Rand01(k, 2, 4301) * 0.35f);
                b.Blob(Vector3.Zero, new(0.052f, 0.046f, 0.068f), 0.16f, k * 7 + 3, (p, n) => Vary(col, ValueNoise(p * 40f, 4302 + k)), 2, 0.6f);
                b.Transform(from, Matrix4x4.CreateRotationY(-a) * Matrix4x4.CreateTranslation(MathF.Cos(a) * 0.285f, 0.045f + course * 0.088f, MathF.Sin(a) * 0.285f));
            }

        // Posts, windlass with rope wound on it, and a crank.
        foreach (float sx in new[] { -0.37f, 0.37f })
            Rod(b, new(sx, 0, 0), new(sx, 0.84f, 0), 0.032f, 0.026f, 10, Plain(wood));
        Rod(b, new(-0.4f, 0.56f, 0), new(0.4f, 0.56f, 0), 0.018f, 0.018f, 10, Plain(dark));
        Rod(b, new(-0.1f, 0.56f, 0), new(0.1f, 0.56f, 0), 0.042f, 0.042f, 14, Plain(rope));
        for (int i = 0; i < 5; i++)
        {
            float rx = -0.08f + i * 0.04f;
            Rod(b, new(rx, 0.56f, 0), new(rx + 0.012f, 0.56f, 0), 0.045f, 0.045f, 14, Plain(Shaded(rope, 0.85f)));
        }
        Rod(b, new(0.4f, 0.56f, 0), new(0.46f, 0.56f, 0), 0.012f, 0.012f, 8, Plain(metal));
        Rod(b, new(0.46f, 0.565f, 0), new(0.46f, 0.47f, 0), 0.01f, 0.01f, 8, Plain(metal));
        Rod(b, new(0.455f, 0.47f, 0), new(0.53f, 0.47f, 0), 0.015f, 0.013f, 8, Plain(wood));
        Rod(b, new(0, 0.52f, 0), new(0, 0.345f, 0), 0.006f, 0.006f, 6, Plain(rope));

        // The bucket on the end of the rope.
        var bucketAt = new Vector3(0, 0.26f, 0);
        b.Lathe(bucketAt, new Vector2[] { new(0, 0), new(0.045f, 0), new(0.045f, 0), new(0.056f, 0.085f), new(0.056f, 0.085f), new(0.049f, 0.085f), new(0.049f, 0.085f), new(0.049f, 0.07f), new(0.049f, 0.07f), new(0, 0.07f) }, 14,
            (p, n) => p.Y > bucketAt.Y + 0.069f && n.Y > 0.9f ? water : Plain(wood)(p, n));
        foreach (float hy in new[] { 0.012f, 0.062f })
        {
            float r = 0.045f + 0.011f * hy / 0.085f;
            b.Lathe(bucketAt, new Vector2[] { new(r, hy), new(r + 0.005f, hy), new(r + 0.006f, hy + 0.012f), new(r + 0.001f, hy + 0.012f) }, 14, Plain(metal));
        }
        Rod(b, new(-0.05f, 0.345f, 0), new(0, 0.37f, 0), 0.004f, 0.004f, 5, Plain(metal));
        Rod(b, new(0.05f, 0.345f, 0), new(0, 0.37f, 0), 0.004f, 0.004f, 5, Plain(metal));

        // The roof: rows of overlapping tiles on two slopes meeting at a rounded ridge.
        const float ridgeY = 0.86f, eave = 0.4f, drop = 0.21f;
        float slope = MathF.Atan2(drop, eave), len = MathF.Sqrt(eave * eave + drop * drop) + 0.03f;
        for (int side = 0; side < 2; side++)
        {
            var place = Matrix4x4.CreateRotationX(slope) * (side == 1 ? Matrix4x4.CreateRotationY(MathF.PI) : Matrix4x4.Identity) * Matrix4x4.CreateTranslation(0, ridgeY, 0);
            const int rows = 4, cols = 9;
            float rowW = len / rows;
            for (int row = 0; row < rows; row++)
                for (int col = 0; col < cols; col++)
                {
                    float x0 = -0.47f + col * (0.94f / cols) + (row % 2) * 0.03f, x1 = MathF.Min(0.47f, x0 + 0.94f / cols - 0.006f);
                    if (row % 2 == 1 && col == cols - 1) x1 = 0.47f;
                    if (row % 2 == 1 && col == 0) x0 = -0.47f;
                    float s0 = row * rowW - 0.01f, s1 = s0 + rowW + 0.02f, lift = (rows - row) * 0.009f;
                    int from = b.P.Count, k = side * 100 + row * 10 + col;
                    var tc = Mix(Tone(roof, k, 3), C(120, 50, 40), Hashing.Rand01(k, 4, 4303) * 0.4f);
                    b.RoundBox(new(x0, lift - 0.012f, s0), new(x1, lift + 0.012f, s1), 0.008f, Plain(tc), 1);
                    b.Transform(from, place);
                }
        }
        Rod(b, new(-0.49f, ridgeY + 0.04f, 0), new(0.49f, ridgeY + 0.04f, 0), 0.03f, 0.03f, 12, Plain(Shaded(roof, 0.75f)));
        return b.Upload();
    }

    // ---------------------------------------------------------------- the chest

    /// <summary>A plank chest with a rounded lid, gold bands and a lock on the front (the -z side).</summary>
    static Mesh SmoothChest()
    {
        var b = new SmoothBuilder();
        Color wood = C(140, 82, 38), seam = C(70, 38, 18), band = C(206, 158, 52), lockC = C(236, 196, 70), hole = C(28, 18, 10);

        // Three planks make the box.
        for (int i = 0; i < 3; i++)
            b.RoundBox(new(-0.25f, i * 0.067f, -0.17f), new(0.25f, i * 0.067f + 0.068f, 0.17f), 0.012f, Plain(Tone(wood, i, 5)), 2);

        // The lid: a squashed half-round of planks lying along x.
        var lidPlace = Matrix4x4.CreateRotationZ(-MathF.PI / 2) * Matrix4x4.CreateScale(1f, 0.75f, 1f) * Matrix4x4.CreateTranslation(0, 0.2f, 0);
        int from = b.P.Count;
        b.Lathe(Vector3.Zero, new Vector2[] { new(0, -0.25f), new(0.174f, -0.25f), new(0.174f, -0.25f), new(0.174f, 0.25f), new(0.174f, 0.25f), new(0, 0.25f) }, 36, (p, n) =>
        {
            if (MathF.Abs(n.Y) > 0.9f) return Shaded(wood, 0.8f);                 // the ends
            float a = (MathF.Atan2(p.Z, p.X) + MathF.PI) / MathF.Tau * 36f;      // 36 vertices round
            int plank = (int)MathF.Round(a) / 4;
            return MathF.Round(a) % 4 == 0 ? seam : Tone(wood, plank, 6);
        });
        b.Transform(from, lidPlace);

        // Gold bands round the box and over the lid.
        foreach (float bx in new[] { -0.19f, 0.19f })
        {
            b.RoundBox(new(bx - 0.016f, -0.002f, -0.178f), new(bx + 0.016f, 0.204f, 0.178f), 0.006f, Plain(band), 2);
            from = b.P.Count;
            b.Lathe(Vector3.Zero, new Vector2[] { new(0, bx - 0.016f), new(0.182f, bx - 0.016f), new(0.182f, bx - 0.016f), new(0.182f, bx + 0.016f), new(0.182f, bx + 0.016f), new(0, bx + 0.016f) }, 36, Plain(band));
            b.Transform(from, lidPlace);
        }
        // A band along the front where the lid closes.
        b.RoundBox(new(-0.252f, 0.188f, -0.18f), new(0.252f, 0.206f, -0.15f), 0.006f, Plain(Shaded(band, 0.85f)), 2);

        // The lock and keyhole, and iron handles on the ends.
        b.RoundBox(new(-0.042f, 0.12f, -0.19f), new(0.042f, 0.25f, -0.165f), 0.01f, Plain(lockC), 2);
        b.RoundBox(new(-0.009f, 0.155f, -0.195f), new(0.009f, 0.195f, -0.185f), 0.004f, Plain(hole), 1);
        foreach (float sx in new[] { -1f, 1f })
        {
            Rod(b, new(sx * 0.25f, 0.15f, -0.05f), new(sx * 0.272f, 0.13f, -0.04f), 0.007f, 0.007f, 6, Plain(C(70, 70, 76)));
            Rod(b, new(sx * 0.272f, 0.13f, -0.04f), new(sx * 0.272f, 0.13f, 0.04f), 0.007f, 0.007f, 6, Plain(C(70, 70, 76)));
            Rod(b, new(sx * 0.272f, 0.13f, 0.04f), new(sx * 0.25f, 0.15f, 0.05f), 0.007f, 0.007f, 6, Plain(C(70, 70, 76)));
        }
        return b.Upload();
    }

    // ---------------------------------------------------------------- pickups

    /// <summary>A round glass flask of red potion with a long neck, a lip and a cork.</summary>
    static Mesh SmoothPotion()
    {
        var b = new SmoothBuilder();
        Color glass = C(170, 205, 225), red = C(215, 30, 50), shine = C(255, 225, 230), cork = C(140, 95, 55);
        const float R = 0.12f, cy = 0.125f, liquid = 0.17f;
        var prof = new List<Vector2>();
        for (int i = 0; i <= 10; i++)
        {
            float a = -MathF.PI / 2 + i * (MathF.PI / 2 + 1.2f) / 10f;
            prof.Add(new(R * MathF.Cos(a), cy + R * MathF.Sin(a)));
        }
        prof.Add(new(0.036f, 0.25f)); prof.Add(new(0.034f, 0.3f)); prof.Add(new(0.05f, 0.305f)); prof.Add(new(0.05f, 0.322f)); prof.Add(new(0.034f, 0.325f)); prof.Add(new(0, 0.325f));
        b.Lathe(Vector3.Zero, prof, 20, (p, n) =>
        {
            if (Vector3.Dot(n, Vector3.Normalize(new Vector3(-0.5f, 0.6f, -0.6f))) > 0.85f && p.Y < 0.23f) return shine; // a highlight on the glass
            return p.Y < liquid ? red : glass;
        });
        Rod(b, new(0, 0.31f, 0), new(0, 0.37f, 0), 0.03f, 0.034f, 10, Plain(cork));
        return b.Upload();
    }

    /// <summary>A few stacks of gold coins and a couple lying loose, each with a raised rim.</summary>
    static Mesh SmoothGold()
    {
        var b = new SmoothBuilder();
        Color gold = C(240, 196, 50), edge = C(190, 130, 25), face = C(255, 228, 120);
        var coin = new Vector2[] { new(0, 0), new(0.068f, 0), new(0.072f, 0.004f), new(0.072f, 0.011f), new(0.068f, 0.015f), new(0.06f, 0.015f), new(0.057f, 0.012f), new(0, 0.012f) };
        Func<Vector3, Vector3, Color> col = (p, n) => MathF.Abs(n.Y) < 0.6f ? edge : n.Y > 0 && new Vector2(p.X, p.Z).Length() < 0.055f ? face : gold;
        var stacks = new (float x, float z, int h)[] { (-0.075f, -0.06f, 5), (0.06f, -0.045f, 3), (-0.03f, 0.075f, 2) };
        int k = 0;
        foreach (var (sx, sz, h) in stacks)
            for (int i = 0; i < h; i++)
            {
                int from = b.P.Count;
                b.Lathe(Vector3.Zero, coin, 20, col);
                float jx = (Hashing.Rand01(k, 1, 4400) - 0.5f) * 0.012f, jz = (Hashing.Rand01(k, 2, 4400) - 0.5f) * 0.012f;
                b.Transform(from, Matrix4x4.CreateTranslation(sx + jx, i * 0.0152f, sz + jz));
                k++;
            }
        // Two loose coins, one tipped up against a stack.
        int f2 = b.P.Count;
        b.Lathe(Vector3.Zero, coin, 20, col);
        b.Transform(f2, Matrix4x4.CreateTranslation(0.105f, 0, 0.08f));
        f2 = b.P.Count;
        b.Lathe(Vector3.Zero, coin, 20, col);
        b.Transform(f2, Matrix4x4.CreateRotationX(0.45f) * Matrix4x4.CreateTranslation(0.06f, 0.035f, 0.01f));
        return b.Upload();
    }

    /// <summary>A parchment scroll held open between two rolls, with the fire mark on both sides.</summary>
    static Mesh SmoothScroll()
    {
        var b = new SmoothBuilder();
        Color roll = C(205, 175, 125), paper = C(236, 218, 170), knob = C(110, 70, 40);
        Color orange = C(240, 120, 30), yellow = C(255, 210, 80), red = C(200, 40, 20);

        // The sheet bows gently between the rolls.
        const int nx = 10, ny = 8;
        for (int side = 0; side < 2; side++)
        {
            int s0 = b.P.Count;
            float dir = side == 0 ? 1 : -1;
            for (int j = 0; j <= ny; j++)
                for (int i = 0; i <= nx; i++)
                {
                    float x = -0.16f + 0.32f * i / nx, y = 0.05f + 0.26f * j / ny;
                    float z = 0.012f * MathF.Sin(MathF.PI * j / ny) + dir * 0.002f;
                    float slope = 0.012f * MathF.PI / 0.26f * MathF.Cos(MathF.PI * j / ny); // dz/dy of the bow
                    b.Vert(new(x, y, z), Vector3.Normalize(new Vector3(0, -slope, 1)) * dir, paper);
                }
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    int a = s0 + j * (nx + 1) + i, c = a + nx + 1;
                    b.Triangle(a, a + 1, c); b.Triangle(a + 1, c + 1, c);
                }
        }
        // The fire mark: layered flame shapes pressed onto each face.
        foreach (float dz in new[] { 0.014f, -0.01f })
        {
            b.Blob(new(0, 0.175f, dz), new(0.06f, 0.075f, 0.004f), 0.3f, 51, Plain(orange), 2);
            b.Blob(new(0, 0.168f, dz * 1.25f), new(0.038f, 0.05f, 0.004f), 0.3f, 52, Plain(yellow), 2);
            b.Blob(new(0, 0.16f, dz * 1.5f), new(0.018f, 0.026f, 0.004f), 0.2f, 53, Plain(red), 1);
        }
        // The two rolls with turned wooden knobs on the ends.
        foreach (float ry in new[] { 0.045f, 0.315f })
        {
            Rod(b, new(-0.17f, ry, 0.004f), new(0.17f, ry, 0.004f), 0.024f, 0.024f, 14, Plain(roll));
            foreach (float ex in new[] { -1f, 1f })
            {
                Rod(b, new(ex * 0.17f, ry, 0.004f), new(ex * 0.2f, ry, 0.004f), 0.01f, 0.01f, 8, Plain(knob));
                b.Blob(new(ex * 0.205f, ry, 0.004f), new(0.016f, 0.016f, 0.016f), 0f, 0, Plain(knob), 1);
            }
        }
        return b.Upload();
    }

    // ---------------------------------------------------------------- room fittings

    static void Tankard(SmoothBuilder b, Vector3 at)
    {
        Color pewter = C(150, 150, 160), foam = C(232, 222, 192);
        b.Lathe(at, new Vector2[] { new(0, 0), new(0.038f, 0), new(0.038f, 0), new(0.034f, 0.09f), new(0.038f, 0.095f), new(0.038f, 0.095f), new(0.032f, 0.095f), new(0.032f, 0.085f), new(0.032f, 0.085f), new(0, 0.085f) }, 14,
            (p, n) => n.Y > 0.9f && p.Y > at.Y + 0.05f ? foam : pewter);
        Rod(b, at + new Vector3(0.034f, 0.075f, 0), at + new Vector3(0.068f, 0.065f, 0), 0.008f, 0.008f, 6, Plain(pewter));
        Rod(b, at + new Vector3(0.068f, 0.07f, 0), at + new Vector3(0.068f, 0.02f, 0), 0.008f, 0.008f, 6, Plain(pewter));
        Rod(b, at + new Vector3(0.068f, 0.025f, 0), at + new Vector3(0.034f, 0.015f, 0), 0.008f, 0.008f, 6, Plain(pewter));
    }

    /// <summary>A rough, squared stone block centred on <paramref name="c"/> with half-sizes <paramref name="r"/>.</summary>
    static void Stone(SmoothBuilder b, Vector3 c, Vector3 r, int k, Color stone) =>
        b.Blob(c, r, 0.12f, k * 13 + 5, (p, n) => Vary(Tone(stone, k, 8), ValueNoise(p * 40f, 4310 + k % 50)), 2, 0.7f);

    /// <summary>Ceiling beams, a wall rail and skirting board along every wall, two wall lanterns and a rug.</summary>
    static void SmoothRoomFrame(SmoothBuilder b, GameMap m, int seed)
    {
        int w = m.W, h = m.H;
        float rx0 = 0.5f, rx1 = w - 1.5f, rz0 = 0.5f, rz1 = h - 1.5f;

        // Ceiling beams across the room and one long beam down the middle, each a slightly different brown.
        int k = 0;
        for (float x = 1.5f; x < rx1; x += 2f)
            b.RoundBox(new(x - 0.05f, 0.9f, rz0), new(x + 0.05f, 1.01f, rz1), 0.018f, Plain(Tone(WoodDark, k++, 11)), 2);
        b.RoundBox(new(rx0, 0.88f, h / 2f - 0.06f), new(rx1, 0.97f, h / 2f + 0.06f), 0.018f, Plain(Tone(WoodDark, k++, 11)), 2);

        // The rail and skirting run unbroken along each straight stretch of wall.
        bool Wall(int x, int z) => m.Get(x, z) == Tile.Plaster;
        void Run(float x0, float x1, float z0, float z1)
        {
            b.RoundBox(new(x0, 0.29f, z0), new(x1, 0.335f, z1), 0.012f, Plain(WoodDark), 2);
            b.RoundBox(new(x0, -0.01f, z0), new(x1, 0.055f, z1), 0.008f, Plain(Shaded(WoodDark, 0.9f)), 2);
        }
        for (int d = 0; d < 4; d++)
        {
            int dx = Dirs.DX[d], dz = Dirs.DZ[d];
            if (dz != 0)
                for (int z = 1; z < h - 1; z++)
                    for (int x = 1; x < w - 1; x++)
                    {
                        if (!Wall(x, z + dz) || m.Get(x, z) == Tile.Plaster || (x > 1 && Wall(x - 1, z + dz) && !Wall(x - 1, z))) continue;
                        int e = x;
                        while (e + 1 < w - 1 && Wall(e + 1, z + dz) && !Wall(e + 1, z)) e++;
                        float wz = z + dz * 0.5f;
                        Run(x - 0.5f, e + 0.5f, MathF.Min(wz, wz - dz * 0.03f), MathF.Max(wz, wz - dz * 0.03f));
                        x = e;
                    }
            else
                for (int x = 1; x < w - 1; x++)
                    for (int z = 1; z < h - 1; z++)
                    {
                        if (!Wall(x + dx, z) || m.Get(x, z) == Tile.Plaster || (z > 1 && Wall(x + dx, z - 1) && !Wall(x, z - 1))) continue;
                        int e = z;
                        while (e + 1 < h - 1 && Wall(x + dx, e + 1) && !Wall(x, e + 1)) e++;
                        float wx = x + dx * 0.5f;
                        Run(MathF.Min(wx, wx - dx * 0.03f), MathF.Max(wx, wx - dx * 0.03f), z - 0.5f, e + 0.5f);
                        z = e;
                    }
        }

        // An iron lantern on a bracket on each side wall, halfway down the room.
        Color iron = C(60, 60, 66), glow = C(255, 220, 130);
        float lz = h / 2f;
        foreach (var (wx, outX) in new[] { (rx0, 1f), (rx1, -1f) })
        {
            float cx = wx + outX * 0.12f;
            b.RoundBox(new(wx - 0.004f, 0.56f, lz - 0.03f), new(wx + 0.004f, 0.69f, lz + 0.03f), 0.003f, Plain(iron), 1); // wall plate
            Rod(b, new(wx, 0.665f, lz), new(cx + outX * 0.015f, 0.665f, lz), 0.008f, 0.008f, 6, Plain(iron));
            Rod(b, new(wx, 0.59f, lz), new(wx + outX * 0.09f, 0.665f, lz), 0.006f, 0.006f, 6, Plain(iron));
            Rod(b, new(cx, 0.665f, lz), new(cx, 0.625f, lz), 0.004f, 0.004f, 5, Plain(iron));
            var at = new Vector3(cx, 0, lz);
            b.Lathe(at, new Vector2[] { new(0, 0.49f), new(0.04f, 0.49f), new(0.04f, 0.505f), new(0.04f, 0.505f), new(0, 0.505f) }, 12, Plain(iron));     // base
            b.Lathe(at, new Vector2[] { new(0, 0.505f), new(0.032f, 0.505f), new(0.034f, 0.555f), new(0.032f, 0.6f), new(0, 0.6f) }, 12, Plain(glow));  // glass
            b.Lathe(at, new Vector2[] { new(0, 0.598f), new(0.046f, 0.598f), new(0.046f, 0.598f), new(0.012f, 0.625f), new(0, 0.63f) }, 12, Plain(iron)); // cap
            for (int i = 0; i < 4; i++)
            {
                float a = i * MathF.PI / 2 + MathF.PI / 4;
                var o = new Vector3(MathF.Cos(a) * 0.035f, 0, MathF.Sin(a) * 0.035f);
                Rod(b, at + o + new Vector3(0, 0.5f, 0), at + o + new Vector3(0, 0.6f, 0), 0.004f, 0.004f, 5, Plain(iron));
            }
        }

        // A woven rug with a fringe at each end and a diamond in the middle.
        Color[] rugs = { C(140, 40, 40), C(40, 70, 120), C(60, 100, 60), C(120, 80, 40) };
        Color rug = rugs[(seed & 0x7fffffff) % rugs.Length], trim = C(220, 190, 110);
        float mx = (w - 1) / 2f, mz = (h - 1) / 2f + 0.3f;
        b.RoundBox(new(mx - 1.2f, 0.001f, mz - 0.9f), new(mx + 1.2f, 0.011f, mz + 0.9f), 0.005f, Plain(trim), 2);
        b.RoundBox(new(mx - 1.1f, 0.003f, mz - 0.8f), new(mx + 1.1f, 0.014f, mz + 0.8f), 0.005f, Plain(rug), 2);
        foreach (var (rr, col, y) in new[] { (0.62f, trim, 0.016f), (0.46f, rug, 0.018f), (0.12f, trim, 0.02f) })
        {
            int from = b.P.Count;
            b.Lathe(Vector3.Zero, new Vector2[] { new(rr, y), new(0, y) }, 4, Plain(col));
            b.Transform(from, Matrix4x4.CreateScale(1.5f, 1f, 1f) * Matrix4x4.CreateTranslation(mx, 0, mz));
        }
        foreach (float ex in new[] { -1f, 1f })
            for (float fz = mz - 0.85f; fz <= mz + 0.86f; fz += 0.06f)
                Rod(b, new(mx + ex * 1.2f, 0.005f, fz), new(mx + ex * 1.27f, 0.004f, fz), 0.006f, 0.005f, 4, Plain(trim));
    }

    /// <summary>The shop counter, wall shelves of wares, and the fireplace with its fire, in world coordinates.</summary>
    static void SmoothFittings(SmoothBuilder b, GameMap m, BuildingKind kind, int w, float rz0, int seed, ref Vector3? fire)
    {
        float keeperX = w / 2;
        if (kind is BuildingKind.Inn or BuildingKind.Weapons or BuildingKind.Armor or BuildingKind.Magic or BuildingKind.General)
        {
            // A counter of upright planks under a thick rounded top, between the keeper and the customers.
            b.RoundBox(new(keeperX - 1.42f, 0, 1.5f), new(keeperX + 1.42f, 0.045f, 1.74f), 0.012f, Plain(Shaded(WoodDark, 0.8f)), 2);
            const int planks = 20;
            for (int i = 0; i < planks; i++)
            {
                float x0 = keeperX - 1.4f + i * 2.8f / planks;
                b.RoundBox(new(x0, 0.03f, 1.52f), new(x0 + 2.8f / planks, 0.33f, 1.72f), 0.01f, Plain(Tone(WoodDark, i, 9)), 2);
            }
            b.RoundBox(new(keeperX - 1.46f, 0.32f, 1.48f), new(keeperX + 1.46f, 0.37f, 1.77f), 0.018f, Plain(Wood), 2);
            if (kind == BuildingKind.Inn)
                foreach (float tx in new[] { keeperX - 1f, keeperX + 0.7f })
                    Tankard(b, new(tx + 0.04f, 0.37f, 1.62f));
        }
        if (kind is BuildingKind.Weapons or BuildingKind.Armor or BuildingKind.Magic or BuildingKind.General)
        {
            // Shelves of wares on the back wall either side of the keeper.
            Color[] wares = kind switch
            {
                BuildingKind.Magic => new[] { C(200, 40, 60), C(60, 120, 220), C(80, 200, 90), C(190, 90, 220) },
                BuildingKind.General => new[] { C(200, 170, 110), C(150, 110, 70), C(220, 220, 210), C(110, 140, 80) },
                _ => new[] { Steel, C(150, 155, 165), Brass, C(120, 80, 50) },
            };
            foreach (float sx in new[] { keeperX - 1.6f, keeperX + 0.6f })
            {
                b.RoundBox(new(sx, 0.58f, rz0), new(sx + 1f, 0.61f, rz0 + 0.18f), 0.008f, Plain(Wood), 2);
                foreach (float bx in new[] { sx + 0.1f, sx + 0.9f })
                {
                    b.RoundBox(new(bx - 0.015f, 0.47f, rz0), new(bx + 0.015f, 0.58f, rz0 + 0.04f), 0.006f, Plain(WoodDark), 1);
                    Rod(b, new(bx, 0.48f, rz0 + 0.02f), new(bx, 0.575f, rz0 + 0.15f), 0.012f, 0.012f, 6, Plain(WoodDark)); // brace
                }
                for (int k = 0; k < 5; k++)
                {
                    float ix = sx + 0.08f + k * 0.18f + 0.035f;
                    var col = wares[(k + (int)sx) % wares.Length];
                    if (kind is BuildingKind.Weapons or BuildingKind.Armor)
                    {
                        if (k % 2 == 1)
                        {
                            // A round shield leaning on the wall, with a brass boss.
                            int from = b.P.Count;
                            b.Lathe(Vector3.Zero, new Vector2[] { new(0, 0), new(0.06f, 0), new(0.058f, 0.006f), new(0.035f, 0.016f), new(0, 0.02f) }, 18, Plain(col));
                            b.Blob(new(0, 0.02f, 0), new(0.014f, 0.01f, 0.014f), 0, 0, Plain(Brass), 1);
                            b.Transform(from, Matrix4x4.CreateRotationX(MathF.PI / 2 - 0.2f) * Matrix4x4.CreateTranslation(ix, 0.675f, rz0 + 0.02f));
                        }
                        else
                            for (int s = 0; s < 3; s++) // a little stack of ingots
                            {
                                float y0 = 0.61f + s * 0.022f, off = (s % 2) * 0.012f;
                                b.RoundBox(new(ix - 0.032f + off, y0, rz0 + 0.05f + off), new(ix + 0.032f + off, y0 + 0.022f, rz0 + 0.12f - off), 0.007f, Plain(Tone(col, s + k, 10)), 1);
                            }
                    }
                    else if (kind == BuildingKind.Magic)
                    {
                        // Round-bellied potion bottles with corks.
                        float tall = k % 2 == 1 ? 1.35f : 1f;
                        var at = new Vector3(ix, 0.61f, rz0 + 0.09f);
                        var glass = col;
                        int from = b.P.Count;
                        b.Lathe(Vector3.Zero, new Vector2[] { new(0, 0), new(0.022f, 0.002f), new(0.034f, 0.025f), new(0.03f, 0.05f), new(0.012f, 0.064f), new(0.011f, 0.085f), new(0.014f, 0.087f), new(0.014f, 0.092f), new(0, 0.092f) }, 14,
                            (p, n) => n.Y > 0.6f && p.Y > 0.08f ? C(170, 200, 215) : glass);
                        b.Transform(from, Matrix4x4.CreateScale(1f, tall, 1f) * Matrix4x4.CreateTranslation(at));
                        Rod(b, at + new Vector3(0, 0.09f * tall, 0), at + new Vector3(0, 0.09f * tall + 0.02f, 0), 0.01f, 0.009f, 8, Plain(C(140, 95, 55)));
                    }
                    else if (k % 2 == 0)
                        // A tied sack of grain.
                        b.Blob(new(ix, 0.655f, rz0 + 0.09f), new(0.045f, 0.05f, 0.042f), 0.25f, k + 31, Plain(col), 2, 0.2f);
                    else
                    {
                        // A glazed jar with a lid.
                        var at = new Vector3(ix, 0.61f, rz0 + 0.09f);
                        b.Lathe(at, new Vector2[] { new(0, 0), new(0.028f, 0), new(0.04f, 0.035f), new(0.032f, 0.07f), new(0.022f, 0.078f), new(0.026f, 0.088f), new(0.026f, 0.088f), new(0, 0.094f) }, 16, Plain(col));
                    }
                }
            }
        }
        if (kind is BuildingKind.Inn or BuildingKind.House)
        {
            // A fireplace of fitted stones in the back wall, a wooden mantel, and a log fire.
            float fx = kind == BuildingKind.Inn ? 3f : w / 2f - 1f + (seed & 1) * 2f, z0 = rz0;
            Color stone = C(134, 128, 120), stoneDark = C(92, 87, 82), soot = C(20, 16, 14), bark = C(96, 60, 32), endGrain = C(176, 136, 88);
            b.RoundBox(new(fx - 0.56f, 0, z0), new(fx + 0.56f, 0.035f, z0 + 0.33f), 0.012f, Plain(stoneDark), 2);   // hearth
            b.RoundBox(new(fx - 0.31f, 0, z0), new(fx + 0.31f, 0.46f, z0 + 0.03f), 0.01f, Plain(soot), 1);          // sooty back
            int k = 0;
            foreach (float side in new[] { -1f, 1f })
                for (int i = 0; i < 4; i++)
                {
                    float wide = i % 2 == 0 ? 0.09f : 0.075f;
                    Stone(b, new(fx + side * (0.375f + (i % 2 == 0 ? 0 : 0.012f)), 0.035f + 0.054f + i * 0.108f, z0 + 0.1f), new(wide, 0.052f, 0.1f), k++, stone);
                }
            Stone(b, new(fx, 0.5f, z0 + 0.1f), new(0.33f, 0.05f, 0.105f), k++, stone);          // lintel
            for (int i = 0; i < 3; i++)
                Stone(b, new(fx - 0.3f + i * 0.3f, 0.615f, z0 + 0.1f), new(0.145f, 0.055f, 0.1f), k++, stone);
            for (int row = 0; row < 2; row++)                                                   // chimney breast
                for (int i = 0; i < 3 - row % 2; i++)
                {
                    float cx = fx - 0.26f + (row % 2) * 0.13f + i * 0.26f;
                    Stone(b, new(cx, 0.83f + row * 0.11f, z0 + 0.06f), new(0.125f, 0.052f, 0.065f), k++, stone);
                }
            b.RoundBox(new(fx - 0.52f, 0.7f, z0), new(fx + 0.52f, 0.755f, z0 + 0.25f), 0.014f, Plain(Wood), 2);     // mantel
            foreach (float cx in new[] { fx - 0.4f, fx + 0.4f })
                b.RoundBox(new(cx - 0.03f, 0.63f, z0 + 0.15f), new(cx + 0.03f, 0.705f, z0 + 0.24f), 0.01f, Plain(WoodDark), 1);

            // Two crossed logs on a bed of embers, and flames licking up between them.
            b.RoundBox(new(fx - 0.22f, 0.03f, z0 + 0.06f), new(fx + 0.22f, 0.05f, z0 + 0.22f), 0.01f, Plain(C(255, 110, 30)), 1);
            Func<Vector3, Vector3, Color> log = (p, n) => MathF.Abs(n.Y) > 0.8f ? endGrain : bark;
            Rod(b, new(fx - 0.22f, 0.075f, z0 + 0.1f), new(fx + 0.21f, 0.075f, z0 + 0.15f), 0.034f, 0.03f, 10, log);
            Rod(b, new(fx - 0.17f, 0.12f, z0 + 0.18f), new(fx + 0.19f, 0.105f, z0 + 0.08f), 0.03f, 0.027f, 10, log);
            b.Blob(new(fx, 0.2f, z0 + 0.13f), new(0.14f, 0.14f, 0.055f), 0.4f, 41, Plain(C(255, 120, 30)), 2);
            b.Blob(new(fx + 0.015f, 0.22f, z0 + 0.14f), new(0.09f, 0.13f, 0.05f), 0.35f, 42, Plain(C(255, 200, 70)), 2);
            b.Blob(new(fx, 0.2f, z0 + 0.15f), new(0.04f, 0.09f, 0.035f), 0.25f, 43, Plain(C(255, 245, 190)), 1);

            // A brass candlestick on the mantel.
            var cs = new Vector3(fx - 0.34f, 0.755f, z0 + 0.09f);
            b.Lathe(cs, new Vector2[] { new(0, 0), new(0.035f, 0), new(0.035f, 0.01f), new(0.01f, 0.03f), new(0.008f, 0.07f), new(0.022f, 0.08f), new(0.022f, 0.088f), new(0, 0.088f) }, 12, Plain(Brass));
            b.Lathe(cs + new Vector3(0, 0.085f, 0), new Vector2[] { new(0, 0), new(0.011f, 0), new(0.011f, 0), new(0.01f, 0.07f), new(0.01f, 0.07f), new(0, 0.074f) }, 8, Plain(C(240, 236, 220)));
            b.Blob(cs + new Vector3(0, 0.178f, 0), new(0.008f, 0.018f, 0.008f), 0, 0, Plain(Flame), 1);
            fire = new Vector3(fx, 0.25f, z0 + 0.25f);
        }
    }

    // ---------------------------------------------------------------- furniture
    // Each piece is built around its tile's centre on the floor, its back against the -z edge.

    static Mesh SmoothBed()
    {
        var b = new SmoothBuilder();
        Color sheet = C(232, 226, 210), blanket = C(160, 45, 40), pillow = C(248, 246, 240);
        b.RoundBox(new(-0.33f, 0.04f, -0.5f), new(0.33f, 0.6f, -0.455f), 0.018f, Plain(WoodDark), 2);   // headboard
        b.RoundBox(new(-0.33f, 0.04f, 0.445f), new(0.33f, 0.38f, 0.49f), 0.018f, Plain(WoodDark), 2);  // footboard
        foreach (float sx in new[] { -0.35f, 0.35f })
        {
            // Turned corner posts with round knobs.
            b.Lathe(new(sx, 0, -0.477f), new Vector2[] { new(0, 0), new(0.032f, 0), new(0.032f, 0.05f), new(0.026f, 0.08f), new(0.026f, 0.6f), new(0.034f, 0.63f), new(0.026f, 0.66f), new(0.036f, 0.7f), new(0, 0.74f) }, 12, Plain(Wood));
            b.Lathe(new(sx, 0, 0.467f), new Vector2[] { new(0, 0), new(0.032f, 0), new(0.032f, 0.05f), new(0.026f, 0.08f), new(0.026f, 0.38f), new(0.034f, 0.41f), new(0.026f, 0.44f), new(0.036f, 0.48f), new(0, 0.52f) }, 12, Plain(Wood));
            b.RoundBox(new(sx * 0.94f - 0.025f, 0.1f, -0.46f), new(sx * 0.94f + 0.025f, 0.22f, 0.46f), 0.014f, Plain(WoodDark), 2); // side rails
        }
        b.RoundBox(new(-0.3f, 0.17f, -0.45f), new(0.3f, 0.31f, 0.44f), 0.05f, Plain(sheet), 3);       // mattress
        b.RoundBox(new(-0.318f, 0.19f, -0.07f), new(0.318f, 0.335f, 0.452f), 0.05f, Plain(blanket), 3); // blanket over the sides
        Rod(b, new(-0.315f, 0.325f, -0.07f), new(0.315f, 0.325f, -0.07f), 0.022f, 0.022f, 12, Plain(sheet)); // turned-down sheet
        b.Blob(new(0, 0.345f, -0.34f), new(0.2f, 0.048f, 0.085f), 0.12f, 11, Plain(pillow), 2, 0.45f);
        return b.Upload();
    }

    static Mesh SmoothTable()
    {
        var b = new SmoothBuilder();
        Color pewter = C(150, 150, 160), foam = C(232, 222, 192), crockery = C(235, 232, 225), wax = C(240, 236, 220);
        b.RoundBox(new(-0.32f, 0.42f, -0.32f), new(0.32f, 0.47f, 0.32f), 0.016f, Plain(Wood), 2);
        b.RoundBox(new(-0.28f, 0.36f, -0.28f), new(0.28f, 0.425f, 0.28f), 0.01f, Plain(WoodDark), 2);
        var leg = new Vector2[] { new(0, 0), new(0.028f, 0), new(0.028f, 0.03f), new(0.022f, 0.07f), new(0.032f, 0.12f), new(0.021f, 0.19f), new(0.021f, 0.3f), new(0.03f, 0.34f), new(0.03f, 0.42f), new(0, 0.42f) };
        foreach (float lx in new[] { -0.25f, 0.25f })
            foreach (float lz in new[] { -0.25f, 0.25f })
                b.Lathe(new(lx, 0, lz), leg, 10, Plain(WoodDark));

        // A tankard of ale with a handle.
        b.Lathe(new(0.1f, 0.47f, -0.08f), new Vector2[] { new(0, 0), new(0.038f, 0), new(0.038f, 0), new(0.034f, 0.09f), new(0.038f, 0.095f), new(0.038f, 0.095f), new(0.032f, 0.095f), new(0.032f, 0.085f), new(0.032f, 0.085f), new(0, 0.085f) }, 14,
            (p, n) => n.Y > 0.9f && p.Y > 0.5f ? foam : pewter);
        Rod(b, new(0.134f, 0.545f, -0.08f), new(0.168f, 0.535f, -0.08f), 0.008f, 0.008f, 6, Plain(pewter));
        Rod(b, new(0.168f, 0.54f, -0.08f), new(0.168f, 0.49f, -0.08f), 0.008f, 0.008f, 6, Plain(pewter));
        Rod(b, new(0.168f, 0.495f, -0.08f), new(0.134f, 0.485f, -0.08f), 0.008f, 0.008f, 6, Plain(pewter));

        // A plate with a loaf on it.
        b.Lathe(new(-0.12f, 0.47f, 0.11f), new Vector2[] { new(0, 0.003f), new(0.07f, 0.003f), new(0.095f, 0.014f), new(0.098f, 0.016f), new(0.09f, 0.016f), new(0.068f, 0.008f), new(0, 0.008f) }, 18, Plain(crockery));
        b.Blob(new(-0.12f, 0.5f, 0.11f), new(0.058f, 0.032f, 0.04f), 0.22f, 5, (p, n) => n.Y > 0.5f ? C(178, 120, 58) : C(212, 164, 96), 2);

        // A candle in a brass dish.
        var ca = new Vector3(0.115f, 0.47f, 0.135f);
        b.Lathe(ca, new Vector2[] { new(0, 0.002f), new(0.036f, 0.002f), new(0.038f, 0.012f), new(0.032f, 0.012f), new(0, 0.008f) }, 14, Plain(Brass));
        b.Lathe(ca, new Vector2[] { new(0, 0.01f), new(0.013f, 0.01f), new(0.013f, 0.01f), new(0.012f, 0.12f), new(0.012f, 0.12f), new(0, 0.125f) }, 10, Plain(wax));
        b.Blob(ca + new Vector3(0, 0.148f, 0), new(0.009f, 0.022f, 0.009f), 0f, 0, Plain(Flame), 1);

        // Two stools with round seats and splayed legs.
        foreach (float sx in new[] { -0.45f, 0.45f })
        {
            b.Lathe(new(sx, 0.25f, 0), new Vector2[] { new(0, 0), new(0.095f, 0), new(0.104f, 0.02f), new(0.098f, 0.038f), new(0, 0.04f) }, 16, Plain(Wood));
            for (int i = 0; i < 3; i++)
            {
                float a = i * MathF.Tau / 3 + 0.4f;
                Rod(b, new(sx + MathF.Cos(a) * 0.09f, 0, MathF.Sin(a) * 0.09f), new(sx + MathF.Cos(a) * 0.055f, 0.26f, MathF.Sin(a) * 0.055f), 0.014f, 0.012f, 8, Plain(WoodDark));
            }
        }
        return b.Upload();
    }

    /// <summary>A bulging barrel of staves, iron hoops and a lid.</summary>
    static Mesh SmoothBarrel()
    {
        var b = new SmoothBuilder();
        Color stave = C(130, 85, 45), seamC = C(82, 52, 28), hoop = C(70, 70, 76), lid = C(150, 105, 60);
        const float H = 0.54f;
        float R(float y) => 0.19f + 0.04f * MathF.Sin(MathF.PI * y / H);
        var prof = new List<Vector2> { new(0, 0), new(R(0), 0), new(R(0), 0) };
        for (int i = 1; i <= 10; i++) prof.Add(new(R(H * i / 10f), H * i / 10f));
        prof.Add(new(R(H), H)); prof.Add(new(R(H) - 0.014f, H)); prof.Add(new(R(H) - 0.014f, H - 0.015f)); prof.Add(new(R(H) - 0.014f, H - 0.015f)); prof.Add(new(0, H - 0.015f));
        b.Lathe(Vector3.Zero, prof, 36, (p, n) =>
        {
            if (p.Y > H - 0.016f && MathF.Sqrt(p.X * p.X + p.Z * p.Z) < R(H) - 0.013f) return lid;
            if (n.Y < -0.9f) return seamC;
            float a = (MathF.Atan2(p.Z, p.X) + MathF.PI) / MathF.Tau * 36f;
            int k = (int)MathF.Round(a);
            return k % 3 == 0 ? seamC : Tone(stave, k / 3, 7);
        });
        foreach (float hy in new[] { 0.03f, 0.13f, 0.38f, 0.48f })
        {
            float r0 = R(hy), r1 = R(hy + 0.03f);
            b.Lathe(Vector3.Zero, new Vector2[] { new(r0 - 0.002f, hy), new(r0 + 0.006f, hy), new(r1 + 0.006f, hy + 0.03f), new(r1 - 0.002f, hy + 0.03f) }, 36, Plain(hoop));
        }
        return b.Upload();
    }

    static Mesh SmoothWeaponRack()
    {
        var b = new SmoothBuilder();
        Color grip = C(90, 55, 30);
        foreach (float sx in new[] { -0.39f, 0.39f })
            b.RoundBox(new(sx - 0.03f, 0, -0.5f), new(sx + 0.03f, 0.86f, -0.42f), 0.016f, Plain(WoodDark), 2);
        b.RoundBox(new(-0.43f, 0.8f, -0.5f), new(0.43f, 0.865f, -0.4f), 0.016f, Plain(WoodDark), 2);
        b.RoundBox(new(-0.42f, 0.55f, -0.5f), new(0.42f, 0.6f, -0.35f), 0.014f, Plain(Wood), 2);
        b.RoundBox(new(-0.43f, 0, -0.5f), new(0.43f, 0.1f, -0.25f), 0.02f, Plain(Wood), 2);

        // Two swords standing point down.
        foreach (float sx in new[] { -0.25f, -0.06f })
        {
            int from = b.P.Count;
            b.Lathe(Vector3.Zero, new Vector2[] { new(0, 0.1f), new(0.024f, 0.17f), new(0.022f, 0.62f), new(0, 0.62f) }, 4, Plain(Steel));
            b.Transform(from, Matrix4x4.CreateScale(1f, 1f, 0.28f) * Matrix4x4.CreateTranslation(sx, 0, -0.34f));
            b.RoundBox(new(sx - 0.065f, 0.615f, -0.358f), new(sx + 0.065f, 0.645f, -0.322f), 0.009f, Plain(Brass), 2);
            Rod(b, new(sx, 0.645f, -0.34f), new(sx, 0.76f, -0.34f), 0.013f, 0.012f, 8, Plain(grip));
            b.Blob(new(sx, 0.775f, -0.34f), new(0.022f, 0.022f, 0.022f), 0f, 0, Plain(Brass), 1);
        }
        // An axe and a spear.
        Rod(b, new(0.155f, 0.1f, -0.345f), new(0.155f, 0.8f, -0.345f), 0.014f, 0.013f, 8, Plain(Wood));
        b.Blob(new(0.215f, 0.69f, -0.345f), new(0.062f, 0.07f, 0.012f), 0.05f, 9, Plain(Steel), 2, 0.4f);
        b.RoundBox(new(0.135f, 0.66f, -0.36f), new(0.18f, 0.72f, -0.33f), 0.01f, Plain(C(150, 155, 165)), 1);
        Rod(b, new(0.32f, 0.1f, -0.35f), new(0.32f, 0.86f, -0.35f), 0.011f, 0.01f, 8, Plain(Wood));
        int sp = b.P.Count;
        b.Lathe(Vector3.Zero, new Vector2[] { new(0, 0), new(0.032f, 0.045f), new(0, 0.14f) }, 4, Plain(Steel));
        b.Transform(sp, Matrix4x4.CreateScale(1f, 1f, 0.35f) * Matrix4x4.CreateTranslation(0.32f, 0.845f, -0.35f));
        Rod(b, new(0.32f, 0.82f, -0.35f), new(0.32f, 0.86f, -0.35f), 0.015f, 0.013f, 8, Plain(Steel));
        return b.Upload();
    }

    static Mesh SmoothArmorStand()
    {
        var b = new SmoothBuilder();
        Color plate = C(170, 175, 185), plateDark = C(120, 125, 135), mail = C(130, 135, 145), leather = C(110, 70, 40), bright = C(215, 220, 230);
        b.Lathe(Vector3.Zero, new Vector2[] { new(0, 0), new(0.2f, 0), new(0.2f, 0.03f), new(0.17f, 0.045f), new(0, 0.045f) }, 20, Plain(Wood));
        Rod(b, new(0, 0.04f, 0), new(0, 0.72f, 0), 0.022f, 0.02f, 10, Plain(WoodDark));

        // Mail skirt and belt, flattened front to back like a body.
        int from = b.P.Count;
        b.Lathe(Vector3.Zero, new Vector2[] { new(0.13f, 0.4f), new(0.15f, 0.31f), new(0.168f, 0.215f), new(0.168f, 0.215f), new(0.13f, 0.215f) }, 20, Plain(mail));
        b.Lathe(Vector3.Zero, new Vector2[] { new(0.168f, 0.35f), new(0.178f, 0.352f), new(0.178f, 0.39f), new(0.168f, 0.392f) }, 20, Plain(leather));
        b.Transform(from, Matrix4x4.CreateScale(1f, 1f, 0.6f));
        b.RoundBox(new(-0.022f, 0.352f, 0.1f), new(0.022f, 0.39f, 0.115f), 0.005f, Plain(Brass), 1);

        // Breastplate with a raised ridge, pauldrons and mail sleeves.
        b.Blob(new(0, 0.52f, 0.005f), new(0.165f, 0.15f, 0.1f), 0.03f, 13, (p, n) => n.Z > 0.75f ? Mix(plate, bright, 0.35f) : plate, 3, 0.35f);
        Rod(b, new(0, 0.405f, 0.096f), new(0, 0.63f, 0.092f), 0.011f, 0.009f, 8, Plain(bright));
        b.Lathe(new(0, 0.64f, 0), new Vector2[] { new(0.06f, 0), new(0.07f, 0.01f), new(0.064f, 0.035f), new(0.05f, 0.035f) }, 16, Plain(plateDark));
        foreach (float sx in new[] { -1f, 1f })
        {
            Rod(b, new(sx * 0.2f, 0.62f, 0), new(sx * 0.215f, 0.37f, 0.012f), 0.048f, 0.04f, 12, Plain(mail));
            b.Blob(new(sx * 0.195f, 0.635f, 0), new(0.085f, 0.06f, 0.098f), 0.04f, 17, Plain(plateDark), 2, 0.2f);
        }

        // A helmet with a visor slit and a red plume.
        b.Lathe(new(0, 0.69f, 0), new Vector2[] { new(0, 0.005f), new(0.098f, 0.005f), new(0.098f, 0.005f), new(0.104f, 0.08f), new(0.096f, 0.13f), new(0.062f, 0.168f), new(0, 0.18f) }, 20, Plain(plate));
        b.RoundBox(new(-0.066f, 0.765f, 0.09f), new(0.066f, 0.781f, 0.112f), 0.005f, Plain(C(15, 15, 18)), 1);
        b.Blob(new(0, 0.875f, -0.01f), new(0.018f, 0.04f, 0.1f), 0.15f, 19, Plain(C(190, 40, 40)), 2);
        return b.Upload();
    }

    static Mesh SmoothBookshelf()
    {
        var b = new SmoothBuilder();
        b.RoundBox(new(-0.44f, 0, -0.5f), new(-0.4f, 0.95f, -0.25f), 0.012f, Plain(WoodDark), 2);
        b.RoundBox(new(0.4f, 0, -0.5f), new(0.44f, 0.95f, -0.25f), 0.012f, Plain(WoodDark), 2);
        b.RoundBox(new(-0.46f, 0.91f, -0.51f), new(0.46f, 0.96f, -0.24f), 0.014f, Plain(WoodDark), 2);
        b.RoundBox(new(-0.42f, 0, -0.5f), new(0.42f, 0.93f, -0.47f), 0.008f, Plain(Wood), 2);
        Color[] covers = { C(140, 40, 40), C(40, 70, 130), C(50, 110, 60), C(150, 120, 50), C(90, 50, 110), C(120, 80, 50), C(30, 30, 35) };
        var rng = new Random(77);
        foreach (float sy in new[] { 0f, 0.23f, 0.46f, 0.69f })
        {
            b.RoundBox(new(-0.41f, sy, -0.5f), new(0.41f, sy + 0.03f, -0.25f), 0.008f, Plain(Wood), 2);
            float x = -0.39f;
            while (x < 0.36f)
            {
                float bw = 0.03f + rng.NextSingle() * 0.035f, bh = 0.12f + rng.NextSingle() * 0.07f;
                if (rng.Next(9) == 0) { x += 0.05f; continue; } // a gap
                var cover = covers[rng.Next(covers.Length)];
                float front = -0.28f - rng.NextSingle() * 0.03f;
                b.RoundBox(new(x, sy + 0.03f, -0.46f), new(MathF.Min(x + bw, 0.39f), sy + 0.03f + bh, front), 0.006f,
                    (p, n) => n.X * n.X > 0.8f || n.Z > 0.8f ? cover : C(226, 214, 186), 1); // pale page edges on top
                x += bw + 0.004f;
            }
        }
        return b.Upload();
    }

    static Mesh SmoothAltar()
    {
        var b = new SmoothBuilder();
        Color stone = C(170, 165, 155), cloth = C(235, 230, 215), wax = C(240, 235, 220);
        b.RoundBox(new(-0.35f, 0, -0.48f), new(0.35f, 0.07f, -0.08f), 0.02f, Plain(Shaded(stone, 0.85f)), 2);
        b.RoundBox(new(-0.31f, 0.05f, -0.46f), new(0.31f, 0.42f, -0.1f), 0.03f, Plain(stone), 2);
        b.RoundBox(new(-0.34f, 0.41f, -0.47f), new(0.34f, 0.45f, -0.09f), 0.012f, Plain(cloth), 2);
        b.RoundBox(new(-0.27f, 0.27f, -0.1f), new(0.27f, 0.45f, -0.084f), 0.007f, Plain(cloth), 2);    // cloth hanging down the front
        b.RoundBox(new(-0.05f, 0.2f, -0.09f), new(0.05f, 0.452f, -0.078f), 0.005f, Plain(Brass), 2);   // gold runner

        // A chalice and four candles.
        b.Lathe(new(0, 0.45f, -0.28f), new Vector2[] { new(0, 0), new(0.04f, 0), new(0.04f, 0.008f), new(0.012f, 0.022f), new(0.009f, 0.06f), new(0.02f, 0.07f), new(0.04f, 0.085f), new(0.042f, 0.112f), new(0.036f, 0.112f), new(0, 0.1f) }, 16, Plain(Brass));
        float[] xs = { -0.26f, -0.15f, 0.15f, 0.26f };
        float[] hs = { 0.12f, 0.2f, 0.18f, 0.1f };
        for (int i = 0; i < xs.Length; i++)
        {
            var at = new Vector3(xs[i], 0.45f, -0.235f);
            b.Lathe(at, new Vector2[] { new(0, 0), new(0.019f, 0), new(0.019f, 0), new(0.016f, hs[i]), new(0.016f, hs[i]), new(0, hs[i] + 0.006f) }, 10, Plain(wax));
            b.Blob(at + new Vector3(0, hs[i] + 0.028f, 0), new(0.01f, 0.022f, 0.01f), 0f, 0, Plain(Flame), 1);
        }
        return b.Upload();
    }
}
