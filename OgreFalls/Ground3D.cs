using System.Numerics;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// 3D ground cover outdoors: tufts of grass blades that sway in the wind (on the graphics card),
/// with the odd wildflower; dirt roads edged with stones and scattered with pebbles; and town
/// cobbles raised as individual stones. Built in 8x8-tile chunks as the player comes near.
/// </summary>
partial class Game
{
    const int GroundChunk = 8;

    sealed class GroundChunkMeshes { public List<Mesh> Grass = new(), Stones = new(), Cobbles = new(), Sand = new(), Dunes = new(), Drifts = new(), Foliage = new(); }

    Material snowMat;
    bool snowMatReady;

    /// <summary>
    /// Height of a snowfield: soft rounded drifts piled between the tile centres, with faint
    /// wind-carved ridges. Fades out where the snow meets other ground.
    /// </summary>
    static float DriftHeight(GameMap m, float px, float pz)
    {
        float toOther = 9f;
        int cx = (int)MathF.Round(px), cz = (int)MathF.Round(pz);
        for (int tz = cz - 1; tz <= cz + 1; tz++)
            for (int tx = cx - 1; tx <= cx + 1; tx++)
            {
                if (m.Get(tx, tz) == Tile.Snow) continue;
                float dx = MathF.Max(0f, MathF.Abs(px - tx) - 0.5f), dz = MathF.Max(0f, MathF.Abs(pz - tz) - 0.5f);
                toOther = MathF.Min(toOther, MathF.Sqrt(dx * dx + dz * dz));
            }
        float fade = Math.Clamp(toOther / 0.3f, 0f, 1f);
        float fx = px - MathF.Round(px), fz = pz - MathF.Round(pz);
        float e = Math.Clamp((MathF.Sqrt(fx * fx + fz * fz) - 0.22f) / 0.48f, 0f, 1f);
        e = e * e * (3 - 2 * e);
        float n = ValueNoise(new Vector3(px * 0.5f, 0, pz * 0.5f), 2300);
        float drift = MathF.Max(0f, n - 0.3f) / 0.7f * 0.13f * e;
        float ridge = MathF.Sin((px * 0.9f - pz * 0.4f) * 9f + MathF.Sin(pz * 1.3f)) * 0.003f;
        return (drift + ridge + 0.012f) * fade;
    }

    static void DriftTile(TexMeshBuilder b, GameMap m, int x, int z)
    {
        const int Sub = 6;
        var sun = Vector3.Normalize(new Vector3(-0.35f, 0.85f, 0.4f));
        Vector3 P(int i, int j)
        {
            float px = x - 0.5f + i / (float)Sub, pz = z - 0.5f + j / (float)Sub;
            return new(px, DriftHeight(m, px, pz), pz);
        }
        for (int j = 0; j < Sub; j++)
            for (int i = 0; i < Sub; i++)
            {
                var a = P(i, j); var bb = P(i, j + 1); var c = P(i + 1, j + 1); var d = P(i + 1, j);
                var n = Vector3.Normalize(Vector3.Cross(c - a, bb - a) + Vector3.Cross(d - a, c - a));
                if (n.Y < 0) n = -n;
                // Snow in shade turns blue rather than grey.
                float l = Math.Clamp(1f + (Vector3.Dot(n, sun) - sun.Y) * 1.6f, 0.88f, 1.06f);
                var col = l >= 1f ? C(255, 255, 255) : C((int)(255 * (1f - (1f - l) * 1.1f)), (int)(255 * (1f - (1f - l) * 0.6f)), 255);
                foreach (var p in new[] { a, bb, c, d }) { b.P.Add(p); b.UV.Add(new(p.X, p.Z)); b.Col.Add(col); }
            }
    }

    /// <summary>
    /// Snowfields: rocks capped with snow, dark twigs and frozen shrubs poking through,
    /// clusters of blue ice crystals, a line of animal tracks, and the odd buried sapling.
    /// </summary>
    static void SnowField(List<ColBox> l, FoliageBuilder fol, GameMap m, int x, int z, BladeFn blade)
    {
        float R(int salt) => Hashing.Rand01(x, z, 2400 + salt);
        float G(float px, float pz) => DriftHeight(m, px, pz);
        void Bx(float cx, float cz, float hw, float hd, float y0, float y1, Color c) =>
            l.Add(new(new(cx - hw, y0, cz - hd), new(cx + hw, y1, cz + hd), c));
        (float, float) Edge(int salt)
        {
            float a = R(salt) * MathF.Tau, r = 0.3f + R(salt + 1) * 0.14f;
            return (x + MathF.Cos(a) * r, z + MathF.Sin(a) * r);
        }
        Color snow = C(246, 250, 255);

        // A rock with a cap of snow.
        if (R(0) < 0.25f)
        {
            var (rx, rz) = Edge(1);
            float g = G(rx, rz) - 0.03f, s = 0.06f + R(2) * 0.07f;
            Rock(fol, new(rx, g, rz), s, s * 1.3f, s * 0.8f, ShapeSeed(x, z, 2403), C(110, 112, 118), snow, 0.6f, turn: R(3) * MathF.Tau);
        }
        // Twigs and a frozen shrub poking up through the snow.
        if (R(10) < 0.35f)
        {
            float tx = x + (R(11) - 0.5f) * 0.8f, tz = z + (R(12) - 0.5f) * 0.8f, g = G(tx, tz);
            for (int b = 0; b < 5; b++)
            {
                float a = R(13 + b) * MathF.PI;
                var lean = new Vector2(R(20 + b) - 0.5f, R(25 + b) - 0.5f) * 0.1f;
                blade(new(tx, g - 0.01f, tz), a, 0.006f, 0.08f + R(30 + b) * 0.08f, lean, C(70, 52, 40), C(100, 80, 62));
            }
            // A small shrub buried in snow, a few dark leaves showing through its white cap.
            Bush(fol, new(tx, g - 0.015f, tz), 0.05f, 0.06f, Hashing.Fnv($"{x},{z}") ^ 2410, C(150, 160, 170), snow, flatten: 0.7f);
        }
        // Blue ice crystals.
        if (R(40) < 0.08f)
        {
            var (ix, iz) = Edge(41);
            float g = G(ix, iz) - 0.02f;
            for (int k = 0; k < 4; k++)
            {
                float ox = (R(42 + k) - 0.5f) * 0.1f, oz = (R(46 + k) - 0.5f) * 0.1f, h = 0.08f + R(50 + k) * 0.12f;
                Bx(ix + ox, iz + oz, 0.018f, 0.018f, g, g + h, k % 2 == 0 ? C(170, 215, 245) : C(200, 235, 255));
                Bx(ix + ox, iz + oz, 0.009f, 0.009f, g + h, g + h + 0.03f, C(235, 250, 255));
            }
        }
        // A line of animal tracks.
        if (R(60) < 0.15f)
        {
            bool alongX = R(61) < 0.5f;
            for (int k = 0; k < 6; k++)
            {
                float s = -0.42f + k * 0.17f, side = (k % 2 == 0 ? -1 : 1) * 0.03f;
                float tx = alongX ? x + s : x + side, tz = alongX ? z + side : z + s, g = G(tx, tz);
                Bx(tx, tz, 0.014f, 0.014f, g - 0.004f, g + 0.002f, C(196, 210, 232));
            }
        }
        // A small pine sapling half buried, laden with snow.
        if (R(70) < 0.06f)
        {
            var (sx, sz) = Edge(71);
            float g = G(sx, sz) - 0.02f;
            for (int k = 0; k < 3; k++)
            {
                float w = 0.08f - k * 0.022f, y0 = g + 0.04f + k * 0.07f;
                Bx(sx, sz, w, w, y0, y0 + 0.07f, C(40, 90, 55));
                Bx(sx, sz, w * 0.85f, w * 0.85f, y0 + 0.07f, y0 + 0.085f, snow);
            }
        }
    }

    /// <summary>
    /// The ash wastes around a volcano: glassy black obsidian, burnt and blackened tree trunks
    /// with embers still glowing, sulphur vents crusted yellow and puffing steam, cracks glowing
    /// with heat, and scattered cinders and pumice.
    /// </summary>
    static void AshField(List<ColBox> l, GameMap m, int x, int z, BladeFn blade)
    {
        float R(int salt) => Hashing.Rand01(x, z, 2900 + salt);
        void Bx(float cx, float cz, float hw, float hd, float y0, float y1, Color c) =>
            l.Add(new(new(cx - hw, y0, cz - hd), new(cx + hw, y1, cz + hd), c));
        (float, float) Edge(int salt)
        {
            float a = R(salt) * MathF.Tau, r = 0.3f + R(salt + 1) * 0.14f;
            return (x + MathF.Cos(a) * r, z + MathF.Sin(a) * r);
        }
        Color ember = C(255, 120, 30), glow = C(255, 200, 80);

        // Cinders and pumice everywhere.
        for (int k = 0; k < 6; k++)
        {
            float cx = x + (R(k) - 0.5f) * 0.85f, cz = z + (R(10 + k) - 0.5f) * 0.85f, s = 0.01f + R(20 + k) * 0.02f;
            Bx(cx, cz, s, s, 0f, s * 1.2f, k % 3 == 0 ? C(150, 140, 130) : C(40, 36, 36));
        }
        // Cracks glowing with heat.
        if (R(30) < 0.35f)
        {
            float cx = x + (R(31) - 0.5f) * 0.6f, cz = z + (R(32) - 0.5f) * 0.6f;
            for (int k = 0; k < 4; k++)
            {
                bool alongX = (k + (int)(R(33) * 2)) % 2 == 0;
                float len = 0.05f + R(34 + k) * 0.07f;
                Bx(cx, cz, alongX ? len : 0.006f, alongX ? 0.006f : len, 0.001f, 0.006f, k % 2 == 0 ? ember : glow);
                if (alongX) cx += len; else cz += len;
            }
        }
        // Glassy black obsidian, with a purple sheen on top.
        if (R(40) < 0.3f)
        {
            var (ox, oz) = Edge(41);
            float s = 0.05f + R(42) * 0.07f;
            Bx(ox, oz, s, s * 0.7f, 0f, s * 1.3f, C(22, 20, 26));
            Bx(ox + s * 0.2f, oz, s * 0.6f, s * 0.5f, s * 1.3f, s * 1.5f, C(70, 50, 90));
        }
        // A burnt tree: a blackened trunk, broken branches, and an ember or two.
        if (R(50) < 0.15f)
        {
            var (tx, tz) = Edge(51);
            float h = 0.35f + R(52) * 0.3f;
            Color charred = C(30, 26, 24);
            Bx(tx, tz, 0.03f, 0.03f, 0f, h, charred);
            for (int b = 0; b < 2; b++)
            {
                float a = R(53 + b) * MathF.Tau, y = h * (0.55f + b * 0.2f), len = 0.08f + R(55 + b) * 0.06f;
                float ex = tx + MathF.Cos(a) * len, ez = tz + MathF.Sin(a) * len;
                Bx((tx + ex) / 2, (tz + ez) / 2, MathF.Abs(ex - tx) / 2 + 0.01f, MathF.Abs(ez - tz) / 2 + 0.01f, y, y + 0.02f, charred);
            }
            Bx(tx + 0.03f, tz, 0.008f, 0.008f, h * 0.4f, h * 0.4f + 0.016f, ember);
            Bx(tx, tz, 0.02f, 0.02f, h, h + 0.01f, ember);
        }
        // A sulphur vent: a yellow-crusted ring of rock with a column of steam.
        if (R(60) < 0.12f)
        {
            var (vx, vz) = Edge(61);
            Bx(vx, vz, 0.07f, 0.07f, 0f, 0.025f, C(210, 190, 60));
            Bx(vx, vz, 0.04f, 0.04f, 0.025f, 0.035f, C(40, 34, 30));
            for (int k = 0; k < 5; k++)
            {
                float s = 0.03f + k * 0.015f, y = 0.04f + k * 0.06f;
                blade(new(vx + (k % 2) * 0.01f, y, vz), k * 0.7f, s, 0.05f, new Vector2(0.01f * k, 0), C(225, 225, 220), C(240, 240, 236));
            }
        }
    }

    /// <summary>
    /// The jungle floor: a thick tangle around the edges of each tile of huge elephant-ear leaves,
    /// giant ferns, scarlet and orange heliconia flowers, mossy roots and logs, the odd clump of
    /// bamboo, and fireflies glowing in the gloom. The middle stays clear enough to push through.
    /// </summary>
    static void JungleFloor(List<ColBox> l, FoliageBuilder fol, int x, int z, BladeFn blade)
    {
        float R(int salt) => Hashing.Rand01(x, z, 2700 + salt);
        void Bx(float cx, float cz, float hw, float hd, float y0, float y1, Color c) =>
            l.Add(new(new(cx - hw, y0, cz - hd), new(cx + hw, y1, cz + hd), c));
        (float, float) Edge(int salt)
        {
            float a = R(salt) * MathF.Tau, r = 0.28f + R(salt + 1) * 0.16f;
            return (x + MathF.Cos(a) * r, z + MathF.Sin(a) * r);
        }

        // Low moss and seedlings everywhere.
        for (int k = 0; k < 8; k++)
        {
            float tx = x + (R(k) - 0.5f) * 0.9f, tz = z + (R(10 + k) - 0.5f) * 0.9f;
            for (int b = 0; b < 3; b++)
            {
                float a = Hashing.Rand01(x * 3 + k, z + b, 2701) * MathF.PI;
                var lean = new Vector2(Hashing.Rand01(x + b, z * 3 + k, 2702) - 0.5f, Hashing.Rand01(x - b, z + k, 2703) - 0.5f) * 0.06f;
                blade(new(tx + (b - 1) * 0.012f, 0, tz), a, 0.012f, 0.05f + Hashing.Rand01(k, b, 2704) * 0.05f, lean, C(30, 80, 30), C(80, 150, 60));
            }
        }

        // Elephant-ear plants: a few huge leaves on stalks, arching outwards.
        for (int p = 0; p < 2; p++)
        {
            var (ex, ez) = Edge(20 + p * 2);
            int leaves = 4 + (int)(R(24 + p) * 3);
            for (int k = 0; k < leaves; k++)
            {
                float a = k * MathF.Tau / leaves + R(26 + k) * 0.5f, h = 0.18f + R(32 + k) * 0.14f;
                var dir = new Vector2(MathF.Cos(a), MathF.Sin(a));
                blade(new(ex, 0, ez), a, 0.006f, h, dir * 0.06f, C(40, 90, 36), C(50, 110, 40));
                // The broad leaf blade, drooping from the top of its stalk.
                var top = new Vector3(ex + dir.X * 0.06f, h, ez + dir.Y * 0.06f);
                blade(top, a + MathF.PI / 2, 0.06f, -0.08f, dir * 0.14f, R(40 + k) < 0.5f ? C(36, 112, 44) : C(56, 140, 52), C(30, 92, 38));
            }
        }

        // Giant ferns.
        if (R(50) < 0.7f)
        {
            var (fx, fz) = Edge(51);
            int fronds = 8;
            for (int k = 0; k < fronds; k++)
            {
                float a = k * MathF.Tau / fronds + R(52 + k) * 0.3f;
                var lean = new Vector2(MathF.Cos(a), MathF.Sin(a)) * (0.2f + R(60 + k) * 0.08f);
                blade(new(fx, 0, fz), a + MathF.PI / 2, 0.035f, 0.16f + R(70 + k) * 0.08f, lean, C(28, 78, 30), C(70, 150, 60));
            }
        }

        // Heliconia: bright bracts stacked up a stalk.
        if (R(80) < 0.45f)
        {
            var (hx, hz) = Edge(81);
            Color bract = R(82) < 0.5f ? C(220, 40, 40) : C(245, 140, 30), tip = C(250, 220, 60);
            float hh = 0.24f + R(83) * 0.1f;
            Bx(hx, hz, 0.008f, 0.008f, 0f, hh, C(50, 100, 40));
            for (int k = 0; k < 4; k++)
            {
                float y = hh - 0.03f - k * 0.045f, side = k % 2 == 0 ? 1 : -1;
                Bx(hx + side * 0.022f, hz, 0.022f, 0.01f, y, y + 0.03f, bract);
                Bx(hx + side * 0.04f, hz, 0.006f, 0.006f, y + 0.02f, y + 0.035f, tip);
            }
        }

        // A clump of bamboo, segmented and tall.
        if (R(90) < 0.14f)
        {
            var (bx, bz) = Edge(91);
            for (int k = 0; k < 5; k++)
            {
                float sx = bx + (R(92 + k) - 0.5f) * 0.12f, sz = bz + (R(97 + k) - 0.5f) * 0.12f, h = 0.7f + R(102 + k) * 0.5f;
                // Each cane leans gently away from the middle of the clump.
                var lean = new Vector2(sx - bx, sz - bz) * 1.2f + new Vector2(R(107 + k) - 0.5f, R(112 + k) - 0.5f) * 0.05f;
                BambooStalk(fol, new(sx, 0f, sz), h, lean, ShapeSeed(x, z, 2792 + k));
            }
        }
        // Or a mossy fallen log.
        else if (R(110) < 0.1f)
        {
            bool alongX = R(111) < 0.5f;
            float off = (R(112) < 0.5f ? -1 : 1) * 0.36f;
            float cx = alongX ? x : x + off, cz = alongX ? z + off : z;
            var along = alongX ? Vector3.UnitX : Vector3.UnitZ;
            var mid = new Vector3(cx, 0.05f, cz);
            Log(fol, mid - along * 0.36f, mid + along * 0.36f, 0.055f, ShapeSeed(x, z, 2811), C(90, 66, 42), C(60, 130, 50));
        }

        // Fireflies glowing in the shade (they drift with the breeze).
        if (R(120) < 0.25f)
            for (int k = 0; k < 3; k++)
            {
                float fx = x + (R(121 + k) - 0.5f) * 0.8f, fz = z + (R(124 + k) - 0.5f) * 0.8f, fy = 0.15f + R(127 + k) * 0.3f;
                blade(new(fx, fy, fz), 0f, 0.008f, 0.016f, Vector2.Zero, C(220, 255, 120), C(255, 255, 200));
                blade(new(fx, fy, fz), MathF.PI / 2, 0.008f, 0.016f, Vector2.Zero, C(220, 255, 120), C(255, 255, 200));
            }
    }

    /// <summary>
    /// Tundra: short tussocks of olive and rust grass, cotton grass with white tufts, low red
    /// dwarf shrubs, lichen-crusted stones, lingering patches of old snow, and rarely a stone cairn.
    /// </summary>
    static void TundraField(List<ColBox> l, FoliageBuilder fol, int x, int z, BladeFn blade)
    {
        float R(int salt) => Hashing.Rand01(x, z, 2500 + salt);
        void Bx(float cx, float cz, float hw, float hd, float y0, float y1, Color c) =>
            l.Add(new(new(cx - hw, y0, cz - hd), new(cx + hw, y1, cz + hd), c));
        (float, float) Edge(int salt)
        {
            float a = R(salt) * MathF.Tau, r = 0.3f + R(salt + 1) * 0.14f;
            return (x + MathF.Cos(a) * r, z + MathF.Sin(a) * r);
        }

        // Tussocks.
        for (int k = 0; k < 6; k++)
        {
            float tx = x + (R(k) - 0.5f) * 0.9f, tz = z + (R(10 + k) - 0.5f) * 0.9f;
            bool rust = R(20 + k) < 0.35f;
            for (int b = 0; b < 5; b++)
            {
                float a = Hashing.Rand01(x * 3 + k, z + b, 2501) * MathF.PI;
                var lean = new Vector2(Hashing.Rand01(x + b, z * 3 + k, 2502) - 0.5f, Hashing.Rand01(x - b, z + k, 2503) - 0.5f) * 0.07f;
                blade(new(tx + (b - 2) * 0.01f, 0, tz), a, 0.008f, 0.05f + Hashing.Rand01(k, b, 2504) * 0.06f, lean,
                    rust ? C(110, 72, 44) : C(84, 96, 56), rust ? C(170, 110, 60) : C(150, 160, 98));
            }
        }
        // Cotton grass: thin stalks with white puffs.
        if (R(30) < 0.5f)
            for (int k = 0; k < 4; k++)
            {
                float cx = x + (R(31 + k) - 0.5f) * 0.8f, cz = z + (R(36 + k) - 0.5f) * 0.8f, h = 0.12f + R(41 + k) * 0.06f;
                blade(new(cx, 0, cz), 0.5f, 0.003f, h, Vector2.Zero, C(100, 110, 70), C(100, 110, 70));
                Bx(cx, cz, 0.014f, 0.014f, h, h + 0.025f, C(248, 248, 244));
            }
        // A low dwarf shrub, red with the cold.
        if (R(50) < 0.3f)
        {
            var (sx, sz) = Edge(51);
            Bush(fol, new(sx, -0.01f, sz), 0.07f, 0.08f, Hashing.Fnv($"{x},{z}") ^ 2551, C(104, 38, 32), C(178, 82, 50), flatten: 0.6f);
        }
        // A stone crusted with lichen.
        if (R(60) < 0.2f)
        {
            var (rx, rz) = Edge(61);
            float s = 0.05f + R(62) * 0.05f;
            Rock(fol, new(rx, 0f, rz), s, s * 1.05f, s * 0.8f, ShapeSeed(x, z, 2563), C(124, 124, 120),
                R(63) < 0.5f ? C(210, 150, 60) : C(160, 180, 120), 0.3f, turn: R(64) * MathF.Tau);
        }
        // Patches of old snow that haven't melted.
        if (R(70) < 0.45f)
            for (int k = 0; k < 3; k++)
            {
                float px = x + (R(71 + k) - 0.5f) * 0.7f, pz = z + (R(75 + k) - 0.5f) * 0.7f, s = 0.06f + R(79 + k) * 0.08f;
                Bx(px, pz, s, s * 0.7f, 0.001f, 0.012f, C(240, 245, 252));
            }
        // Rarely, a cairn of piled stones marking the way.
        if (R(90) < 0.02f)
        {
            var (cx, cz) = Edge(91);
            float y = 0;
            for (int k = 0; k < 5; k++)
            {
                float s = 0.08f - k * 0.012f, h = 0.05f + R(92 + k) * 0.02f;
                Rock(fol, new(cx + (R(97 + k) - 0.5f) * 0.02f, y, cz), s, h * 1.15f, s * 0.85f, ShapeSeed(x, z, 2593 + k),
                    k % 2 == 0 ? C(130, 128, 122) : C(108, 106, 102), lump: 0.25f, turn: R(102 + k) * MathF.Tau);
                y += h * 0.9f;
            }
        }
    }

    Material desertMat;
    bool desertMatReady;

    /// <summary>
    /// Height of the desert floor: dunes that swell up between the tile centres (where people
    /// stand, the ground stays level), with wind ripples over everything. Fades out where the
    /// desert meets other ground so the edges line up.
    /// </summary>
    static float DuneHeight(GameMap m, float px, float pz)
    {
        float toOther = 9f;
        int cx = (int)MathF.Round(px), cz = (int)MathF.Round(pz);
        for (int tz = cz - 1; tz <= cz + 1; tz++)
            for (int tx = cx - 1; tx <= cx + 1; tx++)
            {
                if (m.Get(tx, tz) == Tile.Desert) continue;
                float dx = MathF.Max(0f, MathF.Abs(px - tx) - 0.5f), dz = MathF.Max(0f, MathF.Abs(pz - tz) - 0.5f);
                toOther = MathF.Min(toOther, MathF.Sqrt(dx * dx + dz * dz));
            }
        float fade = Math.Clamp(toOther / 0.3f, 0f, 1f);
        // Distance from the nearest tile centre: the ground stays level where people stand and swells between.
        float fx = px - MathF.Round(px), fz = pz - MathF.Round(pz);
        float e = Math.Clamp((MathF.Sqrt(fx * fx + fz * fz) - 0.2f) / 0.5f, 0f, 1f);
        e = e * e * (3 - 2 * e);
        float n = 0.65f * ValueNoise(new Vector3(px * 0.45f, 0, pz * 0.45f), 2100) + 0.35f * ValueNoise(new Vector3(px * 1.3f, 0, pz * 1.3f), 2105);
        float dune = MathF.Max(0f, n - 0.36f) / 0.64f * 0.26f * e;
        float ripple = MathF.Sin((px * 0.5f + pz * 0.85f) * 14f + MathF.Sin(px * 1.7f) * 1.2f) * 0.01f;
        return (dune + ripple) * fade;
    }

    static void DuneTile(TexMeshBuilder b, GameMap m, int x, int z)
    {
        const int Sub = 6;
        var sun = Vector3.Normalize(new Vector3(-0.35f, 0.85f, 0.4f));
        Vector3 P(int i, int j)
        {
            float px = x - 0.5f + i / (float)Sub, pz = z - 0.5f + j / (float)Sub;
            return new(px, DuneHeight(m, px, pz), pz);
        }
        for (int j = 0; j < Sub; j++)
            for (int i = 0; i < Sub; i++)
            {
                var a = P(i, j); var bb = P(i, j + 1); var c = P(i + 1, j + 1); var d = P(i + 1, j);
                var n = Vector3.Normalize(Vector3.Cross(c - a, bb - a) + Vector3.Cross(d - a, c - a));
                if (n.Y < 0) n = -n;
                float l = Math.Clamp(1f + (Vector3.Dot(n, sun) - sun.Y) * 4.5f, 0.62f, 1.3f);
                var col = C((int)(255 * l), (int)(248 * l), (int)(236 * l));
                foreach (var p in new[] { a, bb, c, d }) { b.P.Add(p); b.UV.Add(new(p.X, p.Z)); b.Col.Add(col); }
            }
    }

    /// <summary>
    /// The desert: cacti (some in flower), sandstone boulders, the rare layered mesa pillar,
    /// sun-bleached skulls and ribs, dry tumbleweed and sparse yellow grass, and now and then
    /// the broken columns of some forgotten ruin. Tall things keep to the edges of the tile.
    /// </summary>
    static void Desert(List<ColBox> l, FoliageBuilder fol, GameMap m, int x, int z, BladeFn blade)
    {
        float R(int salt) => Hashing.Rand01(x, z, 2200 + salt);
        float G(float px, float pz) => DuneHeight(m, px, pz);
        void Bx(float cx, float cz, float hw, float hd, float y0, float y1, Color c) =>
            l.Add(new(new(cx - hw, y0, cz - hd), new(cx + hw, y1, cz + hd), c));
        (float, float) Edge(int salt)
        {
            float a = R(salt) * MathF.Tau, r = 0.3f + R(salt + 1) * 0.14f;
            return (x + MathF.Cos(a) * r, z + MathF.Sin(a) * r);
        }
        Color stoneA = C(196, 120, 72), stoneB = C(170, 98, 60), stoneC = C(214, 150, 96), bone = C(236, 228, 208);

        // A saguaro cactus with ribbed arms, sometimes flowering.
        if (R(0) < 0.28f)
        {
            var (cx, cz) = Edge(1);
            float g = G(cx, cz) - 0.03f, h = 0.32f + R(2) * 0.26f;
            Cactus(fol, new(cx, g, cz), h, 1 + (int)(R(3) * 2), R(8) * MathF.Tau, ShapeSeed(x, z, 2209), R(12) < 0.3f);
        }

        // Sandstone boulders, banded in reds and ochres.
        if (R(20) < 0.22f)
        {
            var (bx, bz) = Edge(21);
            float g = G(bx, bz) - 0.02f, s = 0.06f + R(22) * 0.07f;
            Rock(fol, new(bx, g, bz), s, s * 1.3f, s * 0.8f, ShapeSeed(x, z, 2623), stoneA, lump: 0.3f, turn: R(23) * MathF.Tau,
                colour: up => up < 0.45f ? stoneB : up < 0.8f ? stoneA : stoneC);
        }
        // Very occasionally a tall mesa pillar of stacked rock.
        else if (R(30) < 0.035f)
        {
            var (mx, mz) = Edge(31);
            float g = G(mx, mz) - 0.03f, w = 0.12f + R(32) * 0.05f, y = g;
            Color[] bands = { stoneB, stoneA, stoneC, stoneA, stoneB };
            for (int k = 0; k < 5; k++)
            {
                float hh = 0.14f + R(33 + k) * 0.06f, ww = w * (1f - k * 0.06f) + (k % 2) * 0.012f;
                // Each layer a worn slab of rock, overlapping the one below.
                Rock(fol, new(mx, y - hh * 0.05f, mz), ww * 1.15f, hh * 1.1f, ww, ShapeSeed(x, z, 2633 + k), bands[k], lump: 0.1f, turn: R(38 + k) * 0.5f, square: 0.95f);
                y += hh;
            }
            Rock(fol, new(mx, y - 0.03f, mz), w * 0.85f, 0.06f, w * 0.75f, ShapeSeed(x, z, 2639), bands[4], C(150, 140, 90), 0.8f, 0.2f, square: 0.8f); // scrubby top
        }

        // A sun-bleached skull with horns, and a few ribs.
        if (R(40) < 0.07f)
        {
            float sx = x + (R(41) - 0.5f) * 0.6f, sz = z + (R(42) - 0.5f) * 0.6f, g = G(sx, sz);
            Bx(sx, sz, 0.04f, 0.035f, g, g + 0.05f, bone);
            Bx(sx, sz + 0.035f, 0.025f, 0.02f, g, g + 0.035f, bone);               // snout
            Bx(sx - 0.02f, sz + 0.02f, 0.008f, 0.004f, g + 0.022f, g + 0.034f, C(40, 30, 25)); // eye
            Bx(sx + 0.02f, sz + 0.02f, 0.008f, 0.004f, g + 0.022f, g + 0.034f, C(40, 30, 25));
            Bx(sx - 0.07f, sz - 0.01f, 0.03f, 0.008f, g + 0.04f, g + 0.052f, bone);  // horns
            Bx(sx + 0.07f, sz - 0.01f, 0.03f, 0.008f, g + 0.04f, g + 0.052f, bone);
            Bx(sx - 0.1f, sz - 0.01f, 0.008f, 0.008f, g + 0.052f, g + 0.08f, bone);
            Bx(sx + 0.1f, sz - 0.01f, 0.008f, 0.008f, g + 0.052f, g + 0.08f, bone);
            for (int k = 0; k < 4; k++)
            {
                float rz = sz - 0.12f - k * 0.04f;
                Bx(sx + 0.1f, rz, 0.06f, 0.006f, g, g + 0.012f, bone);
                Bx(sx + 0.16f, rz, 0.006f, 0.006f, g, g + 0.04f, bone);
            }
        }

        // Dry tumbleweed.
        if (R(50) < 0.25f)
        {
            float tx = x + (R(51) - 0.5f) * 0.8f, tz = z + (R(52) - 0.5f) * 0.8f, g = G(tx, tz), s = 0.04f + R(53) * 0.03f;
            Bx(tx, tz, s, s, g, g + s * 1.6f, C(150, 120, 70));
            Bx(tx, tz, s * 1.2f, s * 0.7f, g + s * 0.3f, g + s * 1.3f, C(170, 140, 82));
            Bx(tx, tz, s * 0.7f, s * 1.2f, g + s * 0.3f, g + s * 1.3f, C(130, 104, 62));
        }

        // A few tufts of tough yellow grass.
        for (int k = 0; k < 2; k++)
        {
            if (R(60 + k) > 0.45f) continue;
            float tx = x + (R(62 + k) - 0.5f) * 0.85f, tz = z + (R(64 + k) - 0.5f) * 0.85f, g = G(tx, tz);
            for (int b = 0; b < 4; b++)
            {
                float a = Hashing.Rand01(x * 5 + k, z + b, 2201) * MathF.PI;
                var lean = new Vector2(Hashing.Rand01(x + b, z * 5 + k, 2202) - 0.5f, Hashing.Rand01(x - b, z + k, 2203) - 0.5f) * 0.08f;
                blade(new(tx + (b - 2) * 0.01f, g - 0.005f, tz), a, 0.008f, 0.06f + Hashing.Rand01(k, b, 2204) * 0.06f, lean, C(160, 140, 70), C(220, 200, 120));
            }
        }

        // Rarely, the broken columns of an ancient ruin.
        if (R(70) < 0.025f)
        {
            Color col = C(222, 198, 152), colDark = C(190, 168, 128);
            for (int k = 0; k < 2; k++)
            {
                var (rx, rz) = Edge(71 + k * 2);
                float g = G(rx, rz) - 0.03f, h = 0.2f + R(75 + k) * 0.4f;
                Bx(rx, rz, 0.08f, 0.08f, g, g + 0.05f, colDark);           // plinth
                Bx(rx, rz, 0.055f, 0.055f, g + 0.05f, g + h, col);         // shaft
                Bx(rx, rz, 0.06f, 0.015f, g + 0.05f, g + h, colDark);      // fluting
            }
            float fx = x + (R(78) - 0.5f) * 0.5f, fz = z + (R(79) - 0.5f) * 0.5f, fg = G(fx, fz);
            Bx(fx, fz, 0.17f, 0.055f, fg - 0.02f, fg + 0.07f, col);         // a fallen drum of column
        }
    }

    Material sandMat;
    bool sandMatReady;

    static bool Wet(Tile t) => Tiles.IsWater(t) || t is Tile.Bridge or Tile.Dock;

    /// <summary>
    /// Height of the beach at a point: little wind ripples, and a slope down under the water along
    /// the shore. Both fade out where sand meets grass, road or anything else, so the edges line up.
    /// </summary>
    static float SandHeight(GameMap m, float px, float pz)
    {
        float toDeck = 9f, toLand = 9f;
        int cx = (int)MathF.Round(px), cz = (int)MathF.Round(pz);
        for (int tz = cz - 1; tz <= cz + 1; tz++)
            for (int tx = cx - 1; tx <= cx + 1; tx++)
            {
                var t = m.Get(tx, tz);
                if (t == Tile.Sand || Tiles.IsWater(t)) continue; // open water is handled by the rounded coastline
                float dx = MathF.Max(0f, MathF.Abs(px - tx) - 0.5f), dz = MathF.Max(0f, MathF.Abs(pz - tz) - 0.5f);
                float d = MathF.Sqrt(dx * dx + dz * dz);
                if (Wet(t)) toDeck = MathF.Min(toDeck, d); else toLand = MathF.Min(toLand, d);
            }
        float fade = Math.Clamp(toLand / 0.25f, 0f, 1f);
        float deckShore = 1f - Math.Clamp(toDeck / 0.38f, 0f, 1f);
        float waterShore = 1f - Math.Clamp((LandAt(m, px, pz) - 0.5f) / 0.45f, 0f, 1f);
        float shore = MathF.Max(deckShore, waterShore);
        float ripple = MathF.Sin((px * 0.8f + pz * 0.6f) * 12.5f + MathF.Sin(pz * 2.1f) * 1.5f) * 0.012f;
        return (ripple * (1f - shore) - 0.15f * deckShore * deckShore) * fade + CoastHeight(m, px, pz);
    }

    /// <summary>
    /// How much of a point is land rather than open water, from 1 (well inland) to 0 (out on the
    /// water). The tile grid is blurred over a 4x4 neighbourhood (a cubic B-spline), so the
    /// half-way line sweeps round corners in wide curves instead of following the tile edges.
    /// Each tile still keeps a little patch round its centre, so one-tile islands, ponds and
    /// narrow spits of land don't blur away.
    /// </summary>
    static float LandAt(GameMap m, float px, float pz)
    {
        float fx = MathF.Floor(px), fz = MathF.Floor(pz);
        int x0 = (int)fx, z0 = (int)fz;
        Span<float> wx = stackalloc float[4], wz = stackalloc float[4];
        static void Weights(float f, Span<float> w)
        {
            float f2 = f * f, f3 = f2 * f;
            w[0] = (1f - f) * (1f - f) * (1f - f) / 6f;
            w[1] = (3f * f3 - 6f * f2 + 4f) / 6f;
            w[2] = (-3f * f3 + 3f * f2 + 3f * f + 1f) / 6f;
            w[3] = f3 / 6f;
        }
        Weights(px - fx, wx); Weights(pz - fz, wz);
        float blur = 0f, landCore = 0f, waterCore = 0f;
        for (int j = 0; j < 4; j++)
            for (int i = 0; i < 4; i++)
            {
                int tx = x0 - 1 + i, tz = z0 - 1 + j;
                bool wet = Tiles.IsWater(m.Get(tx, tz));
                if (!wet) blur += wx[i] * wz[j];
                // The patch round each tile centre: whole within 0.15, gone by 0.55.
                float dx = px - tx, dz = pz - tz;
                float d2 = dx * dx + dz * dz;
                if (d2 >= 0.3025f) continue;
                float k = Math.Clamp((0.55f - MathF.Sqrt(d2)) / 0.4f, 0f, 1f);
                k = k * k * (3f - 2f * k);
                if (wet) waterCore = MathF.Max(waterCore, k); else landCore = MathF.Max(landCore, k);
            }
        return MathF.Min(MathF.Max(blur, landCore), 1f - waterCore);
    }

    /// <summary>
    /// Height of the ground near open water: level inland, curving smoothly down under the waves
    /// along a rounded shoreline. 0 everywhere away from the water.
    /// </summary>
    static float CoastHeight(GameMap m, float px, float pz)
    {
        float l = LandAt(m, px, pz);
        if (l >= 1f) return 0f;
        float t = Math.Clamp((l - 0.12f) / 0.76f, 0f, 1f);
        return -0.3f * (1f - t * t * (3f - 2f * t));
    }

    /// <summary>The coast drop under a point of ground cover, on tiles whose ground follows the rounded coastline.</summary>
    static float CoastShift(GameMap m, Vector3 p)
    {
        var t = m.Get((int)MathF.Round(p.X), (int)MathF.Round(p.Z));
        if (Tiles.IsWater(t) || Wet(t) || t is Tile.Sand or Tile.Desert or Tile.Snow or Tile.Lava) return 0f;
        return CoastHeight(m, p.X, p.Z);
    }

    /// <summary>The beach surface of one sand tile, finely cut so the ripples and the slope show.</summary>
    static void SandTile(TexMeshBuilder b, GameMap m, int x, int z)
    {
        const int Sub = 6;
        var sun = Vector3.Normalize(new Vector3(-0.35f, 0.85f, 0.4f));
        Vector3 P(int i, int j)
        {
            float px = x - 0.5f + i / (float)Sub, pz = z - 0.5f + j / (float)Sub;
            return new(px, SandHeight(m, px, pz), pz);
        }
        for (int j = 0; j < Sub; j++)
            for (int i = 0; i < Sub; i++)
            {
                var a = P(i, j); var bb = P(i, j + 1); var c = P(i + 1, j + 1); var d = P(i + 1, j);
                var n = Vector3.Normalize(Vector3.Cross(c - a, bb - a) + Vector3.Cross(d - a, c - a));
                if (n.Y < 0) n = -n;
                // Steep the slope lighting so the ripples read; wet sand near the water is darker.
                float l = Math.Clamp(1f + (Vector3.Dot(n, sun) - sun.Y) * 9f, 0.68f, 1.28f);
                float wet = Math.Clamp(-((a.Y + c.Y) / 2f) / 0.15f, 0f, 1f);
                l *= 1f - wet * 0.35f;
                var col = C((int)(255 * l), (int)(250 * l), (int)(240 * l));
                foreach (var p in new[] { a, bb, c, d }) { b.P.Add(p); b.UV.Add(new(p.X, p.Z)); b.Col.Add(col); }
            }
    }

    readonly Dictionary<GameMap, Dictionary<(int, int), GroundChunkMeshes>> ground = new(ReferenceEqualityComparer.Instance);
    Shader grassShader;
    Material grassMat, cobbleMat;
    int gTime, gCam, gFogColor, gFogNear, gFogFar;

    // Blades bend with the wind; the higher up the blade, the further it sways.
    const string GrassVs = @"#version 330
in vec3 vertexPosition;
in vec2 vertexTexCoord;
in vec4 vertexColor;
uniform mat4 mvp;
uniform float time;
out vec2 fragTexCoord;
out vec4 fragColor;
out vec3 fragPos;
void main()
{
    vec3 p = vertexPosition;
    float k = p.y / 0.18;
    float gust = sin(time * 1.9 + p.x * 0.6 + p.z * 0.45) + 0.5 * sin(time * 3.7 + p.x * 1.7);
    p.x += gust * 0.025 * k;
    p.z += gust * 0.012 * k;
    fragTexCoord = vertexTexCoord;
    fragColor = vertexColor;
    fragPos = p;
    gl_Position = mvp * vec4(p, 1.0);
}";

    void LoadGround3D()
    {
        grassShader = Raylib.LoadShaderFromMemory(GrassVs, FogFs);
        gTime = Raylib.GetShaderLocation(grassShader, "time");
        gCam = Raylib.GetShaderLocation(grassShader, "camPos");
        gFogColor = Raylib.GetShaderLocation(grassShader, "fogColor");
        gFogNear = Raylib.GetShaderLocation(grassShader, "fogNear");
        gFogFar = Raylib.GetShaderLocation(grassShader, "fogFar");
        Raylib.SetShaderValue(grassShader, Raylib.GetShaderLocation(grassShader, "torchOn"), 0f, ShaderUniformDataType.Float);
        grassMat = Raylib.LoadMaterialDefault();
        grassMat.Shader = grassShader;
        unsafe
        {
            cobbleMat = Raylib.LoadMaterialDefault();
            cobbleMat.Shader = fogMesh;
            cobbleMat.Maps[(int)MaterialMapIndex.Albedo].Texture = tex["cobble"];
        }
    }

    void UnloadGround3D()
    {
        foreach (var chunks in ground.Values) foreach (var c in chunks.Values) FreeChunk(c);
        ground.Clear();
        Raylib.UnloadShader(grassShader);
    }

    static void FreeChunk(GroundChunkMeshes c)
    {
        foreach (var m in c.Grass.Concat(c.Stones).Concat(c.Cobbles).Concat(c.Sand).Concat(c.Dunes).Concat(c.Drifts).Concat(c.Foliage)) Raylib.UnloadMesh(m);
    }

    void SetGrassUniforms(Vector3 fogColor, float near, float far)
    {
        Raylib.SetShaderValue(grassShader, gTime, time, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(grassShader, gCam, camPos, ShaderUniformDataType.Vec3);
        Raylib.SetShaderValue(grassShader, gFogColor, fogColor, ShaderUniformDataType.Vec3);
        Raylib.SetShaderValue(grassShader, gFogNear, near, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(grassShader, gFogFar, far, ShaderUniformDataType.Float);
    }

    static bool IsGrassy(Tile t) => t is Tile.Grass or Tile.Forest or Tile.TownTree;
    static bool IsRoadLike(Tile t) => t is Tile.Road or Tile.Bridge or Tile.Dock or Tile.Cobble or Tile.TownGate
        or Tile.TownSite or Tile.CaveSite or Tile.DungeonSite;

    GroundChunkMeshes BuildGroundChunk(GameMap m, int cx, int cz)
    {
        var grass = new TexMeshBuilder();
        var stones = new List<ColBox>();
        var cobbles = new TexMeshBuilder();
        var sand = new TexMeshBuilder();
        var dunes = new TexMeshBuilder();
        var drifts = new TexMeshBuilder();
        var foliage = new FoliageBuilder();
        Color[] flowerCols = { C(250, 230, 90), C(245, 245, 245), C(230, 120, 200), C(150, 170, 255) };

        void Blade(Vector3 basePos, float angle, float w, float h, Vector2 lean, Color baseCol, Color tipCol)
        {
            var side = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle)) * w;
            var tip = basePos + new Vector3(lean.X, h, lean.Y);
            grass.P.Add(basePos - side); grass.P.Add(basePos + side); grass.P.Add(tip); grass.P.Add(tip);
            for (int i = 0; i < 4; i++) grass.UV.Add(Vector2.Zero);
            grass.Col.Add(baseCol); grass.Col.Add(baseCol); grass.Col.Add(tipCol); grass.Col.Add(tipCol);
        }

        for (int z = cz * GroundChunk; z < (cz + 1) * GroundChunk && z < m.H; z++)
            for (int x = cx * GroundChunk; x < (cx + 1) * GroundChunk && x < m.W; x++)
            {
                var t = m.T[x, z];
                float R(int salt) => Hashing.Rand01(x, z, 1800 + salt);

                if (IsGrassy(t))
                {
                    // Tufts of three to five blades, darker at the root, lighter at the tip.
                    int tufts = 6 + (int)(R(0) * 4);
                    for (int k = 0; k < tufts; k++)
                    {
                        float tx = x + (Hashing.Rand01(x * 9 + k, z, 1801) - 0.5f) * 0.92f, tz = z + (Hashing.Rand01(x, z * 9 + k, 1802) - 0.5f) * 0.92f;
                        int blades = 3 + (int)(Hashing.Rand01(x + k, z - k, 1803) * 3);
                        float shade = 0.8f + Hashing.Rand01(x - k, z + k, 1804) * 0.35f;
                        Color root = C((int)(52 * shade), (int)(98 * shade), (int)(38 * shade));
                        Color tip = C((int)(118 * shade), (int)(178 * shade), (int)(72 * shade));
                        for (int b = 0; b < blades; b++)
                        {
                            float a = Hashing.Rand01(x * 3 + k, z * 3 + b, 1805) * MathF.PI;
                            float h = 0.07f + Hashing.Rand01(x + b, z + k * 3, 1806) * 0.11f;
                            var lean = new Vector2(Hashing.Rand01(x + k, z + b, 1807) - 0.5f, Hashing.Rand01(x + b, z + k, 1808) - 0.5f) * 0.07f;
                            var basePos = new Vector3(tx + (b - blades / 2f) * 0.012f, 0f, tz + (b % 2) * 0.012f);
                            Blade(basePos, a, 0.011f + Hashing.Rand01(k, b, 1809) * 0.006f, h, lean, root, tip);
                        }
                        // Now and then a flower on a tall stalk.
                        if (Hashing.Rand01(x * 5 + k, z * 5, 1810) < 0.12f)
                        {
                            var fc = flowerCols[(int)(Hashing.Rand01(x, z + k, 1811) * flowerCols.Length) % flowerCols.Length];
                            float fh = 0.13f + Hashing.Rand01(x - k, z, 1812) * 0.06f;
                            Blade(new(tx, 0, tz), 0.4f, 0.004f, fh, Vector2.Zero, root, root);
                            for (int p = 0; p < 4; p++)
                            {
                                float pa = p * MathF.PI / 2;
                                Blade(new(tx, fh, tz), pa, 0.014f, 0.006f, new(MathF.Cos(pa) * 0.02f, MathF.Sin(pa) * 0.02f), fc, fc);
                            }
                        }
                    }
                }

                if (t == Tile.Road)
                {
                    // Stones along each edge that meets grass, and pebbles in the dirt.
                    for (int d = 0; d < 4; d++)
                    {
                        var nt = m.Get(x + Dirs.DX[d], z + Dirs.DZ[d]);
                        if (IsRoadLike(nt) || Tiles.IsWater(nt)) continue;
                        var c = new Vector2(x + Dirs.DX[d] * 0.45f, z + Dirs.DZ[d] * 0.45f);
                        var along = new Vector2(-Dirs.DZ[d], Dirs.DX[d]);
                        for (int k = 0; k < 5; k++)
                        {
                            float s = -0.45f + k * 0.2f + (Hashing.Rand01(x + k, z + d, 1820) - 0.5f) * 0.06f;
                            float w = 0.05f + Hashing.Rand01(x, z + k + d, 1821) * 0.04f, h = 0.02f + Hashing.Rand01(x + d, z + k, 1822) * 0.035f;
                            var p = c + along * s;
                            var col = Hashing.Rand01(x + k, z - d, 1823) < 0.5f ? C(128, 120, 108) : C(150, 142, 128);
                            stones.Add(new(new(p.X - w, 0f, p.Y - w), new(p.X + w, h, p.Y + w), col));
                        }
                    }
                    for (int k = 0; k < 5; k++)
                    {
                        float px = x + (Hashing.Rand01(x * 7 + k, z, 1824) - 0.5f) * 0.8f, pz = z + (Hashing.Rand01(x, z * 7 + k, 1825) - 0.5f) * 0.8f;
                        float s = 0.012f + Hashing.Rand01(x - k, z, 1826) * 0.018f;
                        stones.Add(new(new(px - s, 0f, pz - s), new(px + s, s * 1.2f, pz + s), k % 2 == 0 ? C(120, 112, 100) : C(165, 150, 128)));
                    }
                    // A ridge of earth down the middle where the wheels don't run.
                    bool ns = IsRoadLike(m.Get(x, z - 1)) || IsRoadLike(m.Get(x, z + 1));
                    bool ew = IsRoadLike(m.Get(x - 1, z)) || IsRoadLike(m.Get(x + 1, z));
                    Color hump = C(130, 104, 70);
                    if (ns) stones.Add(new(new(x - 0.06f, 0f, z - 0.5f), new(x + 0.06f, 0.012f, z + 0.5f), hump));
                    if (ew) stones.Add(new(new(x - 0.5f, 0f, z - 0.06f), new(x + 0.5f, 0.012f, z + 0.06f), hump));
                }

                if (t == Tile.Grass && m.Edge != Tile.TownWall) Plains(stones, foliage, x, z, Blade);

                if (t == Tile.Swamp) Swamp(stones, foliage, x, z, Blade);

                if (t == Tile.Snow)
                {
                    DriftTile(drifts, m, x, z);
                    SnowField(stones, foliage, m, x, z, Blade);
                }
                if (t == Tile.Tundra) TundraField(stones, foliage, x, z, Blade);
                if (t == Tile.Jungle) JungleFloor(stones, foliage, x, z, Blade);
                if (t == Tile.Ash) AshField(stones, m, x, z, Blade);

                if (t == Tile.Desert)
                {
                    DuneTile(dunes, m, x, z);
                    Desert(stones, foliage, m, x, z, Blade);
                }

                if (t == Tile.Forest && m.Style == MapStyle.Outdoor) ForestFloor(stones, foliage, x, z, (p, a, lean, c0, c1, h) => Blade(p, a, 0.03f, h, lean, c0, c1));

                if (t is Tile.Bridge or Tile.Dock) Deck(stones, m, x, z, t == Tile.Bridge);

                if (t == Tile.Sand)
                {
                    SandTile(sand, m, x, z);
                    bool shoreline = false;
                    for (int d = 0; d < 4; d++) if (Wet(m.Get(x + Dirs.DX[d], z + Dirs.DZ[d]))) shoreline = true;
                    Vector3 On(float px, float pz) => new(px, SandHeight(m, px, pz), pz);
                    // Shells and pebbles.
                    for (int k = 0; k < 6; k++)
                    {
                        if (R(40 + k) > 0.7f) continue;
                        var p = On(x + (R(50 + k) - 0.5f) * 0.85f, z + (R(60 + k) - 0.5f) * 0.85f);
                        float s = 0.012f + R(70 + k) * 0.014f;
                        Color col = R(80 + k) < 0.4f ? C(245, 235, 225) : R(80 + k) < 0.65f ? C(235, 175, 165) : C(130, 122, 110);
                        stones.Add(new(new(p.X - s, p.Y - 0.005f, p.Z - s * 0.7f), new(p.X + s, p.Y + s * 0.7f, p.Z + s * 0.7f), col));
                    }
                    // A starfish now and then near the water.
                    if (shoreline && R(90) < 0.12f)
                    {
                        var p = On(x + (R(91) - 0.5f) * 0.5f, z + (R(92) - 0.5f) * 0.5f);
                        var orange = C(235, 120, 50);
                        stones.Add(new(new(p.X - 0.05f, p.Y - 0.004f, p.Z - 0.012f), new(p.X + 0.05f, p.Y + 0.01f, p.Z + 0.012f), orange));
                        stones.Add(new(new(p.X - 0.012f, p.Y - 0.004f, p.Z - 0.05f), new(p.X + 0.012f, p.Y + 0.01f, p.Z + 0.05f), orange));
                    }
                    // Seaweed washed up at the water's edge.
                    if (shoreline && R(93) < 0.35f)
                        for (int k = 0; k < 3; k++)
                        {
                            var p = On(x + (R(94 + k) - 0.5f) * 0.7f, z + (R(97 + k) - 0.5f) * 0.7f);
                            stones.Add(new(new(p.X - 0.07f, p.Y - 0.004f, p.Z - 0.015f), new(p.X + 0.07f, p.Y + 0.008f, p.Z + 0.015f), C(50, 90, 50)));
                        }
                    // A bleached log of driftwood.
                    if (R(100) < 0.08f)
                    {
                        var p = On(x + (R(101) - 0.5f) * 0.3f, z + (R(102) - 0.5f) * 0.3f);
                        bool alongX = R(103) < 0.5f;
                        float len = 0.25f + R(104) * 0.15f;
                        var along = alongX ? Vector3.UnitX : Vector3.UnitZ;
                        var mid = p + new Vector3(0, 0.02f, 0);
                        Log(foliage, mid - along * len, mid + along * len, 0.035f, ShapeSeed(x, z, 1904), C(176, 160, 134), grain: C(206, 194, 170));
                    }
                    // Tough dune grass on the dry, landward sand.
                    if (!shoreline && R(110) < 0.6f)
                        for (int k = 0; k < 3; k++)
                        {
                            float tx = x + (R(111 + k) - 0.5f) * 0.8f, tz = z + (R(115 + k) - 0.5f) * 0.8f;
                            var basePos = On(tx, tz);
                            for (int b = 0; b < 5; b++)
                            {
                                float a = Hashing.Rand01(x * 3 + k, z * 3 + b, 1890) * MathF.PI;
                                float h = 0.1f + Hashing.Rand01(x + b, z + k, 1891) * 0.12f;
                                var lean = new Vector2(Hashing.Rand01(x + k, z + b, 1892) - 0.5f, Hashing.Rand01(x + b, z + k, 1893) - 0.5f) * 0.12f;
                                Blade(basePos + new Vector3((b - 2) * 0.01f, -0.005f, 0), a, 0.008f, h, lean, C(120, 130, 70), C(200, 195, 120));
                            }
                        }
                }

                if (t is Tile.Cobble or Tile.TownGate)
                {
                    // Each cobble in the texture, raised as its own rounded-off stone.
                    const float P = 1f / 32f;
                    for (int row = 0; row < 4; row++)
                    {
                        int ox = (row % 2) * 4;
                        for (int k = -1; k <= 4; k++)
                        {
                            int px0 = Math.Max(0, k * 8 + 1 - ox), px1 = Math.Min(32, k * 8 + 7 - ox);
                            if (px1 - px0 < 3) continue;
                            float h = 0.012f + Hashing.Rand01(x * 4 + k, z * 4 + row, 1830) * 0.016f;
                            int py0 = row * 8 + 1, py1 = row * 8 + 7;
                            Block(cobbles, new(x - 0.5f + px0 * P, 0, z - 0.5f + py0 * P), Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY,
                                (px1 - px0) * P, (py1 - py0) * P, h, new(px0 * P, py0 * P), new(px1 * P, py1 * P), 1f);
                        }
                    }
                }
            }

        // Near open water the ground curves down to a rounded shore (GameRender.cs), so the grass,
        // stones and plants on it settle down with it.
        if (HasTerrain(m) && m.Style == MapStyle.Outdoor)
        {
            for (int i = 0; i < grass.P.Count; i++) grass.P[i] += new Vector3(0, CoastShift(m, grass.P[i]), 0);
            for (int i = 0; i < cobbles.P.Count; i++) cobbles.P[i] += new Vector3(0, CoastShift(m, cobbles.P[i]), 0);
            for (int i = 0; i < stones.Count; i++)
            {
                var s = stones[i];
                var dy = new Vector3(0, CoastShift(m, (s.Min + s.Max) / 2f), 0);
                if (dy.Y != 0f) stones[i] = s with { Min = s.Min + dy, Max = s.Max + dy };
            }
            foliage.Shift(p => CoastShift(m, p));
        }

        return new GroundChunkMeshes
        {
            Grass = UploadTexMeshes(grass), Stones = MeshesFromBoxes(stones), Cobbles = UploadTexMeshes(cobbles), Sand = UploadTexMeshes(sand),
            Dunes = UploadTexMeshes(dunes), Drifts = UploadTexMeshes(drifts), Foliage = foliage.Upload(),
        };
    }

    delegate void BladeFn(Vector3 basePos, float angle, float w, float h, Vector2 lean, Color baseCol, Color tipCol);

    /// <summary>
    /// The open plains: drifts of tall meadow grass with seed heads, patches of one kind of
    /// wildflower, lichen-spotted boulders, low shrubs, molehills and the rare standing stone.
    /// Meadows and flower patches follow slow noise, so they spread over several tiles.
    /// Anything taller than the grass keeps to the edges of the tile.
    /// </summary>
    static void Plains(List<ColBox> l, FoliageBuilder fol, int x, int z, BladeFn blade)
    {
        float R(int salt) => Hashing.Rand01(x, z, 1950 + salt);
        void Bx(float cx, float cz, float hw, float hd, float y0, float y1, Color c) =>
            l.Add(new(new(cx - hw, y0, cz - hd), new(cx + hw, y1, cz + hd), c));
        (float, float) Edge(int salt)
        {
            float a = R(salt) * MathF.Tau, r = 0.3f + R(salt + 1) * 0.14f;
            return (x + MathF.Cos(a) * r, z + MathF.Sin(a) * r);
        }
        var field = new Vector3(x * 0.22f, 0, z * 0.22f);

        // Tall meadow grass, swaying, with pale seed heads.
        if (ValueNoise(field, 1960) > 0.55f)
            for (int k = 0; k < 7; k++)
            {
                float tx = x + (R(k) - 0.5f) * 0.9f, tz = z + (R(10 + k) - 0.5f) * 0.9f;
                float shade = 0.85f + R(20 + k) * 0.3f;
                for (int b = 0; b < 5; b++)
                {
                    float h = 0.18f + Hashing.Rand01(x * 7 + k, z + b, 1961) * 0.14f;
                    var lean = new Vector2(Hashing.Rand01(x + b, z * 7 + k, 1962) - 0.5f, Hashing.Rand01(x - b, z + k, 1963) - 0.5f) * 0.12f;
                    float a = Hashing.Rand01(x + k, z - b, 1964) * MathF.PI;
                    var basePos = new Vector3(tx + (b - 2) * 0.01f, 0, tz + (b % 2) * 0.01f);
                    blade(basePos, a, 0.009f, h, lean, C((int)(70 * shade), (int)(110 * shade), (int)(45 * shade)), C((int)(170 * shade), (int)(180 * shade), (int)(95 * shade)));
                    if (b == 0) // a seed head at the top of the tallest stem
                        blade(basePos + new Vector3(lean.X, h, lean.Y), a, 0.012f, 0.04f, lean * 0.2f, C(200, 180, 120), C(225, 210, 160));
                }
            }

        // Patches of wildflowers, all of one kind.
        if (ValueNoise(field + new Vector3(31, 0, 17), 1965) > 0.6f)
        {
            Color[] kinds = { C(250, 220, 60), C(240, 240, 245), C(200, 60, 160), C(110, 140, 240), C(235, 90, 60) };
            var fc = kinds[(int)(ValueNoise(field * 0.5f, 1966) * kinds.Length * 0.999f)];
            for (int k = 0; k < 10; k++)
            {
                float fx = x + (R(30 + k) - 0.5f) * 0.9f, fz = z + (R(45 + k) - 0.5f) * 0.9f, fh = 0.1f + R(60 + k) * 0.08f;
                blade(new(fx, 0, fz), 0.3f, 0.004f, fh, Vector2.Zero, C(60, 110, 45), C(60, 110, 45));
                for (int p = 0; p < 5; p++)
                {
                    float pa = p * MathF.Tau / 5;
                    blade(new(fx, fh, fz), pa, 0.012f, 0.005f, new(MathF.Cos(pa) * 0.022f, MathF.Sin(pa) * 0.022f), fc, fc);
                }
                Bx(fx, fz, 0.006f, 0.006f, fh, fh + 0.008f, C(250, 200, 60));
            }
        }

        // A boulder or a little cluster of them, spotted with lichen.
        if (R(80) < 0.07f)
        {
            var (bx, bz) = Edge(81);
            int n = 1 + (int)(R(82) * 3);
            for (int k = 0; k < n; k++)
            {
                float s = 0.05f + R(83 + k) * 0.07f, ox = (R(86 + k) - 0.5f) * 0.12f, oz = (R(89 + k) - 0.5f) * 0.12f;
                Rock(fol, new(bx + ox, 0f, bz + oz), s, s * 1.3f, s * 0.85f, ShapeSeed(x, z, 2033 + k),
                    k % 2 == 0 ? C(128, 124, 116) : C(110, 106, 100), C(180, 182, 112), 0.1f, turn: R(84 + k) * MathF.Tau); // spotted with lichen
            }
        }
        // A low shrub.
        else if (R(92) < 0.09f)
        {
            var (sx, sz) = Edge(93);
            float s = 0.06f + R(94) * 0.04f, h = 0.1f + R(95) * 0.08f;
            Bush(fol, new(sx, 0f, sz), s * 1.1f, h, Hashing.Fnv($"{x},{z}") ^ 1993, C(42, 86, 38), C(108, 160, 70));
        }
        // A molehill.
        else if (R(96) < 0.05f)
        {
            float mx = x + (R(97) - 0.5f) * 0.6f, mz = z + (R(98) - 0.5f) * 0.6f;
            Rock(fol, new(mx, -0.005f, mz), 0.065f, 0.05f, 0.06f, ShapeSeed(x, z, 2047), C(110, 80, 50), lump: 0.5f);
        }
        // Very rarely, an ancient standing stone.
        else if (R(99) < 0.012f)
        {
            var (sx, sz) = Edge(100);
            bool wide = R(101) < 0.5f;
            // Weathered smooth, with a band of moss around its middle.
            Rock(fol, new(sx, -0.03f, sz), wide ? 0.11f : 0.065f, 0.64f, wide ? 0.065f : 0.11f, ShapeSeed(x, z, 2051), C(125, 122, 118),
                lump: 0.12f, square: 0.75f, colour: up => up is > 0.48f and < 0.58f ? C(110, 140, 80) : C(125, 122, 118));
        }
    }

    /// <summary>
    /// A bog: murky pools with lily pads, clumps of reeds and cattails, knobbly roots, the odd dead
    /// tree hung with moss, a half-sunk log, and now and then a will-o'-wisp drifting over the water.
    /// Tall things keep to the edges of the tile.
    /// </summary>
    static void Swamp(List<ColBox> l, FoliageBuilder fol, int x, int z, BladeFn blade)
    {
        float R(int salt) => Hashing.Rand01(x, z, 2000 + salt);
        void Bx(float cx, float cz, float hw, float hd, float y0, float y1, Color c) =>
            l.Add(new(new(cx - hw, y0, cz - hd), new(cx + hw, y1, cz + hd), c));
        (float, float) Edge(int salt)
        {
            float a = R(salt) * MathF.Tau, r = 0.3f + R(salt + 1) * 0.14f;
            return (x + MathF.Cos(a) * r, z + MathF.Sin(a) * r);
        }

        // Murky pools, each made of a few overlapping slabs so the edges look ragged.
        Color murk = C(38, 56, 50), murkLight = C(56, 76, 64);
        int pools = 1 + (int)(R(0) * 2);
        for (int p = 0; p < pools; p++)
        {
            float pxc = x + (R(1 + p) - 0.5f) * 0.6f, pzc = z + (R(4 + p) - 0.5f) * 0.6f, s = 0.12f + R(7 + p) * 0.12f;
            for (int k = 0; k < 3; k++)
                Bx(pxc + (R(10 + k + p * 3) - 0.5f) * s, pzc + (R(20 + k + p * 3) - 0.5f) * s, s * (0.6f + R(30 + k) * 0.4f), s * (0.5f + R(33 + k) * 0.4f),
                    0.001f, 0.004f + k * 0.0005f, k == 0 ? murkLight : murk);
            // Lily pads, one with a pink flower.
            for (int k = 0; k < 3; k++)
            {
                if (R(40 + k + p * 3) < 0.4f) continue;
                float lx = pxc + (R(50 + k) - 0.5f) * s, lz = pzc + (R(55 + k) - 0.5f) * s, ls = 0.025f + R(60 + k) * 0.015f;
                Bx(lx, lz, ls, ls, 0.005f, 0.008f, C(70, 130, 60));
                if (k == 0 && R(65 + p) < 0.4f) Bx(lx, lz, 0.012f, 0.012f, 0.008f, 0.02f, C(240, 150, 190));
            }
        }

        // Reeds and cattails in clumps.
        for (int c = 0; c < 2 + (int)(R(70) * 2); c++)
        {
            var (rx, rz) = Edge(71 + c * 2);
            for (int b = 0; b < 7; b++)
            {
                float h = 0.22f + Hashing.Rand01(x * 5 + c, z + b, 2001) * 0.2f;
                float a = Hashing.Rand01(x + b, z * 5 + c, 2002) * MathF.PI;
                var lean = new Vector2(Hashing.Rand01(x - b, z + c, 2003) - 0.5f, Hashing.Rand01(x + c, z - b, 2004) - 0.5f) * 0.06f;
                var basePos = new Vector3(rx + (b - 3) * 0.012f, 0, rz + (b % 3 - 1) * 0.012f);
                blade(basePos, a, 0.007f, h, lean, C(60, 80, 40), C(130, 150, 80));
                if (b % 3 == 0) // a cattail head
                    blade(basePos + new Vector3(lean.X, h, lean.Y), a, 0.014f, 0.06f, lean * 0.1f, C(95, 62, 36), C(110, 72, 40));
            }
        }

        // Knobbly roots poking out of the mud.
        for (int k = 0; k < 2; k++)
        {
            if (R(80 + k) < 0.5f) continue;
            var (kx, kz) = Edge(82 + k * 2);
            Bx(kx, kz, 0.05f, 0.015f, 0f, 0.035f, C(78, 60, 42));
            Bx(kx + 0.03f, kz, 0.015f, 0.04f, 0f, 0.05f, C(70, 54, 38));
        }

        // A dead tree, bare and grey, with moss hanging from its branches.
        if (R(90) < 0.16f)
        {
            var (tx, tz) = Edge(91);
            float h = 0.55f + R(92) * 0.4f;
            Color dead = C(105, 98, 86), moss = C(90, 115, 70);
            Bx(tx, tz, 0.035f, 0.035f, 0f, h, dead);
            Bx(tx, tz, 0.06f, 0.06f, 0f, 0.06f, dead);
            for (int b = 0; b < 3; b++)
            {
                float a = R(93 + b) * MathF.Tau, y = h * (0.5f + b * 0.17f), len = 0.12f + R(96 + b) * 0.1f;
                float ex = tx + MathF.Cos(a) * len, ez = tz + MathF.Sin(a) * len;
                Bx((tx + ex) / 2, (tz + ez) / 2, MathF.Abs(ex - tx) / 2 + 0.012f, MathF.Abs(ez - tz) / 2 + 0.012f, y, y + 0.025f, dead);
                Bx(ex, ez, 0.012f, 0.012f, y, y + 0.08f, dead); // the branch tip turns upward
                // Strands of moss hanging down.
                for (int s = 0; s < 3; s++)
                {
                    float f = 0.3f + s * 0.3f, mx = tx + (ex - tx) * f, mz = tz + (ez - tz) * f, ml = 0.08f + R(100 + b * 3 + s) * 0.1f;
                    Bx(mx, mz, 0.006f, 0.006f, y - ml, y, moss);
                }
            }
        }
        // Or a log half sunk in the mud.
        else if (R(110) < 0.12f)
        {
            bool alongX = R(111) < 0.5f;
            float off = (R(112) < 0.5f ? -1 : 1) * 0.34f;
            float cx = alongX ? x : x + off, cz = alongX ? z + off : z;
            var along = alongX ? Vector3.UnitX : Vector3.UnitZ;
            var mid = new Vector3(cx, 0.015f, cz);
            Log(fol, mid - along * 0.32f, mid + along * 0.32f, 0.05f, ShapeSeed(x, z, 2111), C(80, 62, 44), C(90, 120, 66), C(150, 124, 90));
        }

        // A will-o'-wisp: a pale glowing light floating over the bog (it drifts with the wind).
        if (R(120) < 0.06f)
        {
            float wx = x + (R(121) - 0.5f) * 0.6f, wz = z + (R(122) - 0.5f) * 0.6f, wy = 0.35f + R(123) * 0.15f;
            for (int k = 0; k < 4; k++)
            {
                float a = k * MathF.PI / 4;
                blade(new(wx, wy, wz), a, 0.022f, 0.045f, Vector2.Zero, C(160, 255, 220), C(230, 255, 245));
            }
        }
    }

    /// <summary>
    /// The forest floor: roots spreading from the trunk, leaf litter, and undergrowth kept to the
    /// edges of the tile so the middle stays clear to walk through. Bushes (some with berries),
    /// ferns, mossy rocks, mushrooms, the odd stump or fallen log.
    /// </summary>
    static void ForestFloor(List<ColBox> l, FoliageBuilder fol, int x, int z, Action<Vector3, float, Vector2, Color, Color, float> fern)
    {
        float R(int salt) => Hashing.Rand01(x, z, 1900 + salt);
        void Bx(float cx, float cz, float hw, float hd, float y0, float y1, Color c) =>
            l.Add(new(new(cx - hw, y0, cz - hd), new(cx + hw, y1, cz + hd), c));
        // A spot near the edge of the tile, in quadrant q.
        (float, float) Edge(int q, int salt)
        {
            float a = (q + 0.2f + R(salt) * 0.6f) * MathF.PI / 2, r = 0.3f + R(salt + 1) * 0.14f;
            return (x + MathF.Cos(a) * r, z + MathF.Sin(a) * r);
        }

        // Roots spreading from the trunk (matching where Trees.cs plants it).
        float tx = x + (Hashing.Rand01(x, z, 10) - 0.5f) * 0.12f, tz = z + (Hashing.Rand01(x, z, 20) - 0.5f) * 0.12f;
        Color bark = C(92, 64, 38);
        for (int k = 0; k < 4; k++)
        {
            float a = k * MathF.PI / 2 + R(k) * 0.6f, len = 0.1f + R(k + 4) * 0.08f;
            float ex = tx + MathF.Cos(a) * len, ez = tz + MathF.Sin(a) * len;
            fol.Current.Tube(new(tx, 0.035f, tz), new(ex, -0.006f, ez), 0.024f, 0.008f, 6, (_, _) => Shaded(bark, 0.85f + R(k + 8) * 0.2f));
        }

        // Leaf litter in browns and ambers.
        Color[] leaves = { C(120, 80, 40), C(150, 100, 45), C(170, 120, 50), C(100, 70, 40) };
        for (int k = 0; k < 7; k++)
        {
            float lx = x + (R(10 + k) - 0.5f) * 0.9f, lz = z + (R(20 + k) - 0.5f) * 0.9f, s = 0.03f + R(30 + k) * 0.05f;
            Bx(lx, lz, s, s * 0.7f, 0.001f, 0.006f, leaves[k % leaves.Length]);
        }

        int quad = (int)(R(40) * 4);
        // A bush or two, some with berries.
        for (int b = 0; b < 1 + (int)(R(41) * 2); b++)
        {
            var (bx, bz) = Edge((quad + b * 2) % 4, 42 + b * 3);
            float s = 0.09f + R(50 + b) * 0.06f, h = 0.16f + R(52 + b) * 0.14f;
            Bush(fol, new(bx, 0f, bz), s * 1.15f, h, Hashing.Fnv($"{x},{z},{b}") ^ 1942,
                C(32, 74, 34), C(90, 146, 62), R(55 + b) < 0.35f ? C(200, 30, 40) : null);
        }

        // Ferns: a rosette of long arching fronds.
        if (R(80) < 0.6f)
        {
            var (fx, fz) = Edge((quad + 1) % 4, 81);
            int fronds = 6 + (int)(R(82) * 3);
            for (int k = 0; k < fronds; k++)
            {
                float a = k * MathF.Tau / fronds + R(83 + k) * 0.4f;
                var lean = new Vector2(MathF.Cos(a), MathF.Sin(a)) * (0.13f + R(90 + k) * 0.06f);
                fern(new(fx, 0f, fz), a + MathF.PI / 2, lean, C(35, 80, 35), C(80, 150, 60), 0.12f + R(95 + k) * 0.06f);
            }
        }

        // A mossy rock.
        if (R(100) < 0.3f)
        {
            var (rx, rz) = Edge((quad + 3) % 4, 101);
            float s = 0.06f + R(102) * 0.06f;
            Rock(fol, new(rx, 0f, rz), s, s * 1.25f, s * 0.8f, ShapeSeed(x, z, 1903), C(118, 114, 106), C(70, 120, 55), 0.55f, turn: R(103) * MathF.Tau);
        }

        // Mushrooms by the trunk: red caps with white spots, or plain brown ones.
        if (R(110) < 0.3f)
        {
            bool red = R(111) < 0.5f;
            for (int k = 0; k < 3; k++)
            {
                float a = R(112 + k) * MathF.Tau, r = 0.12f + R(116 + k) * 0.06f;
                float mx = tx + MathF.Cos(a) * r, mz = tz + MathF.Sin(a) * r, h = 0.03f + R(120 + k) * 0.03f, cap = 0.022f + R(124 + k) * 0.014f;
                Mushroom(fol, new(mx, 0f, mz), h, cap, red, ShapeSeed(x, z, 1913 + k));
            }
        }

        // An old stump, or a fallen log along one edge with moss on top.
        if (R(130) < 0.08f)
        {
            var (sx, sz) = Edge((quad + 2) % 4, 131);
            Log(fol, new(sx, -0.01f, sz), new(sx, 0.1f + R(135) * 0.05f, sz), 0.065f, ShapeSeed(x, z, 1931), bark, C(70, 120, 55), C(200, 170, 120), flare: 0.5f);
        }
        else if (R(132) < 0.08f)
        {
            bool alongX = R(133) < 0.5f;
            float off = (R(134) < 0.5f ? -1 : 1) * 0.36f;
            float cx = alongX ? x : x + off, cz = alongX ? z + off : z;
            var along = alongX ? Vector3.UnitX : Vector3.UnitZ;
            var mid = new Vector3(cx, 0.05f, cz);
            Log(fol, mid - along * 0.36f, mid + along * 0.36f, 0.055f, ShapeSeed(x, z, 1936), C(100, 72, 44), C(70, 120, 55));
        }
    }

    /// <summary>
    /// A wooden deck over the water: planks laid across the way you walk with gaps between them,
    /// beams underneath, pilings down into the water, and either railings (bridges) or mooring
    /// posts and a coil of rope (docks).
    /// </summary>
    static void Deck(List<ColBox> l, GameMap m, int x, int z, bool bridge)
    {
        bool Land(int dx, int dz) => !Tiles.IsWater(m.Get(x + dx, z + dz));
        // Walk along whichever axis leads to land or more deck; planks run across it.
        bool ns = Land(0, -1) || Land(0, 1), ew = Land(-1, 0) || Land(1, 0);
        bool alongZ = ns && !ew ? true
            : ew && !ns ? false
            : Land(0, -1) && Land(0, 1) || !(Land(-1, 0) && Land(1, 0)); // a straight run wins; otherwise north-south
        // Local frame: a = along the walk, s = across it.
        Vector3 W(float a, float y, float s) => alongZ ? new(x + s, y, z + a) : new(x + a, y, z + s);
        void Box(float a0, float a1, float y0, float y1, float s0, float s1, Color c)
        {
            var p = W(a0, y0, s0); var q = W(a1, y1, s1);
            l.Add(new(Vector3.Min(p, q), Vector3.Max(p, q), c));
        }
        float H(int salt) => Hashing.Rand01(x, z, 1850 + salt);
        Color beam = C(80, 54, 32), post = C(72, 48, 28), rail = C(110, 74, 44), iron = C(60, 60, 66), rope = C(190, 165, 115);

        // Planks: six across the walkway, each its own shade and a touch uneven.
        for (int k = 0; k < 6; k++)
        {
            float a0 = -0.5f + k * (1f / 6f) + 0.008f, a1 = a0 + 1f / 6f - 0.016f;
            float f = 0.82f + H(k) * 0.3f;
            var col = C((int)(150 * f), (int)(106 * f), (int)(64 * f));
            float top = 0.035f + H(k + 10) * 0.012f;
            Box(a0, a1, -0.005f, top, -0.48f, 0.48f, col);
            // Nail heads.
            Box(a0 + 0.06f, a0 + 0.08f, top, top + 0.004f, -0.4f, -0.38f, iron);
            Box(a0 + 0.06f, a0 + 0.08f, top, top + 0.004f, 0.38f, 0.4f, iron);
        }
        // Beams under the planks along the walk, and pilings into the water.
        foreach (float s in new[] { -0.44f, 0.44f })
        {
            Box(-0.5f, 0.5f, -0.13f, -0.005f, s - 0.04f, s + 0.04f, beam);
            foreach (float a in new[] { -0.42f, 0.42f })
                Box(a - 0.05f, a + 0.05f, -0.6f, bridge ? 0.02f : 0.12f, s - 0.05f, s + 0.05f, post);
        }
        if (bridge)
        {
            // Railings on both sides: posts, a top rail and a middle rail.
            foreach (float s in new[] { -0.47f, 0.47f })
            {
                foreach (float a in new[] { -0.42f, 0.08f })
                    Box(a - 0.03f, a + 0.03f, 0.04f, 0.42f, s - 0.03f, s + 0.03f, post);
                Box(-0.5f, 0.5f, 0.37f, 0.42f, s - 0.025f, s + 0.025f, rail);
                Box(-0.5f, 0.5f, 0.2f, 0.23f, s - 0.015f, s + 0.015f, rail);
            }
        }
        else
        {
            // Mooring posts where the dock meets open water, and now and then a coil of rope.
            foreach (float s in new[] { -0.4f, 0.4f })
            {
                Box(-0.06f, 0.06f, 0.04f, 0.2f, s - 0.06f, s + 0.06f, post);
                Box(-0.075f, 0.075f, 0.2f, 0.23f, s - 0.075f, s + 0.075f, beam);
            }
            if (H(30) < 0.6f)
                for (int k = 0; k < 8; k++)
                {
                    float ang = k * MathF.PI / 4, r = 0.07f;
                    float ca = 0.22f + MathF.Cos(ang) * r, cs = -0.15f + MathF.Sin(ang) * r;
                    Box(ca - 0.022f, ca + 0.022f, 0.04f, 0.07f, cs - 0.022f, cs + 0.022f, rope);
                }
        }
    }

    void DrawGround3D()
    {
        if (map.Style != MapStyle.Outdoor) return;
        if (!ground.TryGetValue(map, out var chunks))
        {
            // Keep only the current outdoor maps' ground; a new world or another town replaces old ones.
            if (ground.Count > 6)
                foreach (var old in ground.Keys.Where(k => k != map && k != world).ToList())
                {
                    foreach (var c in ground[old].Values) FreeChunk(c);
                    ground.Remove(old);
                }
            ground[map] = chunks = new();
        }
        int R = ViewRadius + 1;
        int c0x = Math.Max(0, (px - R) / GroundChunk), c1x = Math.Min((map.W - 1) / GroundChunk, (px + R) / GroundChunk);
        int c0z = Math.Max(0, (pz - R) / GroundChunk), c1z = Math.Min((map.H - 1) / GroundChunk, (pz + R) / GroundChunk);

        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableBackfaceCulling();
        var lit = Shade(camPos, 1f);
        unsafe
        {
            grassMat.Maps[(int)MaterialMapIndex.Albedo].Color = lit;
            treeMat.Maps[(int)MaterialMapIndex.Albedo].Color = lit;
            cobbleMat.Maps[(int)MaterialMapIndex.Albedo].Color = lit;
            if (!sandMatReady)
            {
                sandMat = Raylib.LoadMaterialDefault();
                sandMat.Shader = fogMesh;
                sandMat.Maps[(int)MaterialMapIndex.Albedo].Texture = tex["sand"];
                sandMatReady = true;
            }
            sandMat.Maps[(int)MaterialMapIndex.Albedo].Color = lit;
            if (!desertMatReady)
            {
                desertMat = Raylib.LoadMaterialDefault();
                desertMat.Shader = fogMesh;
                desertMat.Maps[(int)MaterialMapIndex.Albedo].Texture = tex["desert"];
                desertMatReady = true;
            }
            desertMat.Maps[(int)MaterialMapIndex.Albedo].Color = lit;
            if (!snowMatReady)
            {
                snowMat = Raylib.LoadMaterialDefault();
                snowMat.Shader = fogMesh;
                snowMat.Maps[(int)MaterialMapIndex.Albedo].Texture = tex["snow"];
                snowMatReady = true;
            }
            snowMat.Maps[(int)MaterialMapIndex.Albedo].Color = lit;
        }
        SetLitLight(Vector3.Normalize(new Vector3(-0.35f, 0.85f, 0.4f)), 0.5f); // for the smooth bushes
        for (int cz = c0z; cz <= c1z; cz++)
            for (int cx = c0x; cx <= c1x; cx++)
            {
                if (!chunks.TryGetValue((cx, cz), out var ch)) chunks[(cx, cz)] = ch = BuildGroundChunk(map, cx, cz);
                foreach (var mesh in ch.Grass) Raylib.DrawMesh(mesh, grassMat, Matrix4x4.Identity);
                foreach (var mesh in ch.Stones) Raylib.DrawMesh(mesh, treeMat, Matrix4x4.Identity);
                foreach (var mesh in ch.Cobbles) Raylib.DrawMesh(mesh, cobbleMat, Matrix4x4.Identity);
                foreach (var mesh in ch.Sand) Raylib.DrawMesh(mesh, sandMat, Matrix4x4.Identity);
                foreach (var mesh in ch.Dunes) Raylib.DrawMesh(mesh, desertMat, Matrix4x4.Identity);
                foreach (var mesh in ch.Drifts) Raylib.DrawMesh(mesh, snowMat, Matrix4x4.Identity);
                foreach (var mesh in ch.Foliage) DrawLit(mesh, Matrix4x4.Identity, lit);
            }
        Rlgl.EnableBackfaceCulling();
    }
}
