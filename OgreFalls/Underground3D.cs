using System.Numerics;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// Real 3D detail underground. Caves get lumpy rock walls, stalactites, stalagmites, rubble,
/// glowing crystals and mushrooms. Dungeons get carved skirting and cornices, corner pillars,
/// door frames, burning wall torches that light the room, hanging chains and scattered bones.
/// Both get proper stairs: a stairwell going down and a flight of steps going up.
/// Built once per level; the glowing parts are a separate mesh drawn unlit.
/// </summary>
partial class Game
{
    sealed class LevelDetail
    {
        public List<Mesh> Lit = new(), Glow = new();
        public List<Vector3> Torches = new();
    }

    readonly Dictionary<GameMap, LevelDetail> levelDetail = new(ReferenceEqualityComparer.Instance);

    void LoadUnderground3D() { }

    void UnloadUnderground3D()
    {
        foreach (var d in levelDetail.Values) foreach (var m in d.Lit.Concat(d.Glow)) Raylib.UnloadMesh(m);
        levelDetail.Clear();
    }

    LevelDetail BuildLevelDetail(GameMap m)
    {
        var lit = new List<ColBox>();
        var glow = new List<ColBox>();
        var torches = new List<Vector3>();
        bool cave = m.Style == MapStyle.Cave;
        Color rock = C(112, 98, 84), rockDark = C(80, 70, 60), rockLight = C(138, 124, 108);
        if (IcyCave(m)) { rock = C(140, 180, 215); rockDark = C(100, 140, 180); rockLight = C(200, 228, 248); }   // icicles, not stalactites
        Color stone = C(120, 112, 104), stoneDark = C(84, 78, 72), stoneLight = C(146, 138, 128);
        Color bone = C(225, 218, 196), iron = C(60, 60, 66);

        float R(int x, int z, int salt) => Hashing.Rand01(x, z, 1400 + salt);
        bool Wall(int x, int z) => m.Get(x, z) is Tile.CaveWall or Tile.DungeonWall;
        bool Floor(Tile t) => t is Tile.CaveFloor or Tile.DungeonFloor or Tile.TrapHidden or Tile.TrapShown;

        // A box in face coordinates: s along the wall, d out from it into the open tile.
        void F(List<ColBox> l, Vector2 c, Vector2 t, Vector2 n, float s0, float s1, float y0, float y1, float d0, float d1, Color col)
        {
            var a = c + t * s0 + n * d0;
            var b = c + t * s1 + n * d1;
            l.Add(new(new(MathF.Min(a.X, b.X), y0, MathF.Min(a.Y, b.Y)), new(MathF.Max(a.X, b.X), y1, MathF.Max(a.Y, b.Y)), col));
        }
        void Bx(List<ColBox> l, float x0, float x1, float y0, float y1, float z0, float z1, Color col) => l.Add(new(new(x0, y0, z0), new(x1, y1, z1), col));
        // In caves the rock surfaces are roughened (CaveRock3D.cs): move the boxes added since `from`
        // by however much the rock moved at `anchor`, so they stay stuck to it.
        void Stick(List<ColBox> l, int from, Vector3 anchor)
        {
            if (!cave) return;
            var off = CaveDisplace(m, anchor) - anchor;
            for (int i = from; i < l.Count; i++) l[i] = l[i] with { Min = l[i].Min + off, Max = l[i].Max + off };
        }

        for (int z = 0; z < m.H; z++)
            for (int x = 0; x < m.W; x++)
            {
                var tile = m.T[x, z];
                if (Tiles.IsBlock(tile) || Tiles.IsWater(tile)) continue;

                // ---- wall faces (never on secret walls, which turn into floor when found)
                for (int d = 0; d < 4; d++)
                {
                    int wx = x + Dirs.DX[d], wz = z + Dirs.DZ[d];
                    if (!Wall(wx, wz)) continue;
                    var c = new Vector2(x + Dirs.DX[d] * 0.5f, z + Dirs.DZ[d] * 0.5f);
                    var t = new Vector2(-Dirs.DZ[d], Dirs.DX[d]);
                    var n = new Vector2(-Dirs.DX[d], -Dirs.DZ[d]);
                    int salt = d * 37;
                    if (cave)
                    {
                        // Boulders fallen against the foot of the wall.
                        int lumps = (int)(R(wx, wz, salt) * 2.6f);
                        for (int k = 0; k < lumps; k++)
                        {
                            float s = -0.36f + R(wx + k, wz, salt + 1) * 0.72f, w = 0.12f + R(wx, wz + k, salt + 2) * 0.16f;
                            float h = 0.08f + R(wx - k, wz, salt + 4) * 0.17f, depth = 0.08f + R(wx, wz - k, salt + 5) * 0.12f;
                            var col = k % 3 == 0 ? rockDark : k % 3 == 1 ? rock : rockLight;
                            int from = lit.Count;
                            F(lit, c, t, n, s - w / 2, s + w / 2, -0.05f, h, -0.15f, depth, col);
                            F(lit, c, t, n, s - w / 3, s + w / 3, h, h + 0.04f, -0.15f, depth * 0.7f, col);
                            F(lit, c, t, n, s - w / 3, s + w / 3, -0.05f, h * 0.7f, depth, depth + 0.04f, col);
                            Stick(lit, from, new(c.X + t.X * s, 0f, c.Y + t.Y * s));
                        }
                        // Glowing crystals growing out of the foot of the wall, now and then.
                        if (R(wx, wz, salt + 6) < 0.06f)
                        {
                            Color cr = R(wx, wz, salt + 7) < 0.5f ? C(120, 200, 255) : C(200, 130, 255);
                            for (int k = 0; k < 4; k++)
                            {
                                float s = -0.2f + k * 0.12f + R(wx + k, wz, salt + 8) * 0.06f, h = 0.12f + R(wx, wz + k, salt + 9) * 0.2f;
                                int from = glow.Count;
                                F(glow, c, t, n, s - 0.025f, s + 0.025f, -0.05f, h, -0.15f, 0.05f + k % 2 * 0.04f, cr);
                                F(glow, c, t, n, s - 0.012f, s + 0.012f, h, h + 0.05f, 0.01f, 0.04f, C(235, 245, 255));
                                Stick(glow, from, new(c.X + t.X * s, 0f, c.Y + t.Y * s));
                            }
                        }
                    }
                    else
                    {
                        // Carved skirting and cornice along the base and top of the walls.
                        F(lit, c, t, n, -0.5f, 0.5f, 0f, 0.09f, 0f, 0.05f, stoneDark);
                        F(lit, c, t, n, -0.5f, 0.5f, 0.92f, 1f, 0f, 0.07f, stoneLight);
                        F(lit, c, t, n, -0.5f, 0.5f, 0.88f, 0.92f, 0f, 0.04f, stoneDark);
                        // Burning torches in iron brackets.
                        if (R(wx, wz, salt + 10) < 0.07f)
                        {
                            F(lit, c, t, n, -0.02f, 0.02f, 0.56f, 0.6f, 0f, 0.14f, iron);
                            F(lit, c, t, n, -0.04f, 0.04f, 0.5f, 0.56f, 0.08f, 0.16f, iron);
                            F(lit, c, t, n, -0.022f, 0.022f, 0.5f, 0.68f, 0.1f, 0.14f, C(100, 64, 34));
                            F(glow, c, t, n, -0.035f, 0.035f, 0.68f, 0.78f, 0.085f, 0.155f, C(255, 160, 40));
                            F(glow, c, t, n, -0.02f, 0.02f, 0.75f, 0.84f, 0.1f, 0.14f, C(255, 230, 140));
                            var tp = c + n * 0.12f;
                            torches.Add(new Vector3(tp.X, 0.75f, tp.Y));
                        }
                        // Chains with a shackle hanging from the wall.
                        else if (R(wx, wz, salt + 11) < 0.04f)
                            foreach (float s in new[] { -0.15f, 0.15f })
                            {
                                for (int k = 0; k < 6; k++)
                                {
                                    float y = 0.9f - k * 0.06f;
                                    if (k % 2 == 0) F(lit, c, t, n, s - 0.015f, s + 0.015f, y - 0.05f, y, 0.01f, 0.03f, iron);
                                    else F(lit, c, t, n, s - 0.025f, s + 0.025f, y - 0.05f, y, 0.015f, 0.025f, iron);
                                }
                                F(lit, c, t, n, s - 0.05f, s + 0.05f, 0.5f, 0.54f, 0.005f, 0.04f, iron);
                            }
                    }
                }

                // ---- corner pillars in dungeon rooms (two walls meeting at a right angle)
                if (!cave)
                    for (int d = 0; d < 4; d++)
                    {
                        int e = (d + 1) % 4;
                        if (!Wall(x + Dirs.DX[d], z + Dirs.DZ[d]) || !Wall(x + Dirs.DX[e], z + Dirs.DZ[e])) continue;
                        if (Wall(x - Dirs.DX[d], z - Dirs.DZ[d]) || Wall(x - Dirs.DX[e], z - Dirs.DZ[e])) continue; // corridors stay clear
                        float cx = x + (Dirs.DX[d] + Dirs.DX[e]) * 0.5f, cz = z + (Dirs.DZ[d] + Dirs.DZ[e]) * 0.5f;
                        float sx = -(Dirs.DX[d] + Dirs.DX[e]), sz = -(Dirs.DZ[d] + Dirs.DZ[e]);
                        float Mn(float a, float b) => MathF.Min(a, b);
                        float Mx(float a, float b) => MathF.Max(a, b);
                        void P(float r, float y0, float y1, Color col) =>
                            Bx(lit, Mn(cx, cx + sx * r), Mx(cx, cx + sx * r), y0, y1, Mn(cz, cz + sz * r), Mx(cz, cz + sz * r), col);
                        P(0.2f, 0f, 1f, stone);
                        P(0.26f, 0f, 0.1f, stoneDark);
                        P(0.26f, 0.86f, 0.94f, stoneLight);
                    }

                // ---- door frames
                if (tile is Tile.Door or Tile.DoorOpen)
                {
                    bool northSouth = Tiles.IsBlock(m.Get(x - 1, z)) && Tiles.IsBlock(m.Get(x + 1, z));
                    if (northSouth)
                    {
                        Bx(lit, x - 0.5f, x - 0.45f, 0f, 1f, z - 0.14f, z + 0.14f, stoneLight);
                        Bx(lit, x + 0.45f, x + 0.5f, 0f, 1f, z - 0.14f, z + 0.14f, stoneLight);
                        Bx(lit, x - 0.5f, x + 0.5f, 0.88f, 1f, z - 0.14f, z + 0.14f, stoneLight);
                    }
                    else
                    {
                        Bx(lit, x - 0.14f, x + 0.14f, 0f, 1f, z - 0.5f, z - 0.45f, stoneLight);
                        Bx(lit, x - 0.14f, x + 0.14f, 0f, 1f, z + 0.45f, z + 0.5f, stoneLight);
                        Bx(lit, x - 0.14f, x + 0.14f, 0.88f, 1f, z - 0.5f, z + 0.5f, stoneLight);
                    }
                }

                // ---- stairs
                if (tile == Tile.StairsDown) Stairwell(lit, x, z, cave ? rock : stone, cave ? rockDark : stoneDark);
                if (tile == Tile.StairsUp) StairsUp(lit, m, x, z, cave ? rock : stone, cave ? rockDark : stoneDark);

                if (!Floor(tile)) continue;
                bool nearWall = false;
                int wallDir = 0;
                for (int d = 0; d < 4; d++) if (Wall(x + Dirs.DX[d], z + Dirs.DZ[d])) { nearWall = true; wallDir = d; }
                float ox = Dirs.DX[wallDir] * 0.34f, oz = Dirs.DZ[wallDir] * 0.34f;

                if (cave)
                {
                    // Stalactites hanging from the roof (kept high enough to walk under).
                    if (R(x, z, 20) < 0.16f)
                    {
                        float sx = x + (R(x, z, 21) - 0.5f) * 0.6f, sz = z + (R(x, z, 22) - 0.5f) * 0.6f, len = 0.12f + R(x, z, 23) * 0.15f;
                        int from = lit.Count;
                        for (int k = 0; k < 3; k++)
                        {
                            float w = 0.07f - k * 0.02f, y1 = k == 0 ? 1.2f : 1f - len * k / 3f, y0 = 1f - len * (k + 1) / 3f;
                            Bx(lit, sx - w, sx + w, y0, y1, sz - w, sz + w, k == 2 ? rockLight : rock);
                        }
                        // Hang from the real roof, but never low enough to bump into.
                        var roofAt = new Vector3(sx, 1f, sz);
                        var off = CaveDisplace(m, roofAt) - roofAt;
                        off.Y = MathF.Max(off.Y, 0.72f - (1f - len));
                        for (int i = from; i < lit.Count; i++) lit[i] = lit[i] with { Min = lit[i].Min + off, Max = lit[i].Max + off };
                    }
                    // Stalagmites by the walls.
                    if (nearWall && R(x, z, 24) < 0.22f)
                    {
                        float sx = x + ox + (R(x, z, 25) - 0.5f) * 0.3f * Dirs.DZ[wallDir], sz = z + oz + (R(x, z, 25) - 0.5f) * 0.3f * Dirs.DX[wallDir];
                        float h = 0.14f + R(x, z, 26) * 0.24f;
                        int from = lit.Count;
                        for (int k = 0; k < 3; k++)
                        {
                            float w = 0.08f - k * 0.022f;
                            Bx(lit, sx - w, sx + w, k == 0 ? -0.05f : h * k / 3f, h * (k + 1) / 3f, sz - w, sz + w, k == 2 ? rockLight : rock);
                        }
                        Stick(lit, from, new(sx, 0f, sz));
                    }
                    // Rubble.
                    if (R(x, z, 27) < 0.3f)
                        for (int k = 0; k < 3; k++)
                        {
                            float rx = x + (R(x + k, z, 28) - 0.5f) * 0.8f, rz = z + (R(x, z + k, 29) - 0.5f) * 0.8f, s = 0.02f + R(x - k, z, 30) * 0.03f;
                            int from = lit.Count;
                            Bx(lit, rx - s, rx + s, -0.03f, s * 1.3f, rz - s, rz + s, k == 0 ? rockDark : rock);
                            Stick(lit, from, new(rx, 0f, rz));
                        }
                    // Glowing mushrooms.
                    if (nearWall && R(x, z, 31) < 0.07f)
                        for (int k = 0; k < 3; k++)
                        {
                            float mx = x + ox + (R(x + k, z, 32) - 0.5f) * 0.3f, mz = z + oz + (R(x, z + k, 33) - 0.5f) * 0.3f, h = 0.05f + k * 0.03f;
                            int fromL = lit.Count, fromG = glow.Count;
                            Bx(lit, mx - 0.01f, mx + 0.01f, -0.03f, h, mz - 0.01f, mz + 0.01f, C(200, 200, 180));
                            Bx(glow, mx - 0.04f, mx + 0.04f, h, h + 0.025f, mz - 0.04f, mz + 0.04f, C(80, 230, 200));
                            Stick(lit, fromL, new(mx, 0f, mz));
                            Stick(glow, fromG, new(mx, 0f, mz));
                        }
                }
                else if (nearWall && R(x, z, 40) < 0.07f)
                {
                    // A few old bones and a skull against the wall.
                    float bx = x + ox * 0.9f, bz = z + oz * 0.9f;
                    Bx(lit, bx - 0.045f, bx + 0.045f, 0f, 0.075f, bz - 0.04f, bz + 0.04f, bone);
                    Bx(lit, bx - 0.03f, bx - 0.01f, 0.035f, 0.055f, bz - 0.041f, bz + 0.041f, C(30, 26, 22));
                    Bx(lit, bx + 0.01f, bx + 0.03f, 0.035f, 0.055f, bz - 0.041f, bz + 0.041f, C(30, 26, 22));
                    Bx(lit, bx + 0.06f, bx + 0.26f, 0f, 0.025f, bz + 0.02f, bz + 0.045f, bone);
                    Bx(lit, bx - 0.2f, bx - 0.06f, 0f, 0.022f, bz - 0.06f, bz - 0.035f, bone);
                    Bx(lit, bx - 0.12f, bx - 0.1f, 0f, 0.02f, bz + 0.05f, bz + 0.16f, bone);
                }
            }

        var detail = new LevelDetail { Lit = MeshesFromBoxes(lit), Glow = MeshesFromBoxes(glow), Torches = torches };
        return detail;
    }

    /// <summary>An open stairwell: a stone rim, shaft walls, and steps descending into the dark.</summary>
    static void Stairwell(List<ColBox> l, int x, int z, Color wall, Color dark)
    {
        const float o = 0.42f;
        // Rim around the opening, covering the edge of the tile.
        l.Add(new(new(x - 0.5f, -0.02f, z - 0.5f), new(x + 0.5f, 0.03f, z - o), wall));
        l.Add(new(new(x - 0.5f, -0.02f, z + o), new(x + 0.5f, 0.03f, z + 0.5f), wall));
        l.Add(new(new(x - 0.5f, -0.02f, z - o), new(x - o, 0.03f, z + o), wall));
        l.Add(new(new(x + o, -0.02f, z - o), new(x + 0.5f, 0.03f, z + o), wall));
        // Shaft walls.
        l.Add(new(new(x - o, -1.3f, z - o), new(x + o, -0.02f, z - o + 0.02f), dark));
        l.Add(new(new(x - o, -1.3f, z + o - 0.02f), new(x + o, -0.02f, z + o), dark));
        l.Add(new(new(x - o, -1.3f, z - o), new(x - o + 0.02f, -0.02f, z + o), dark));
        l.Add(new(new(x + o - 0.02f, -1.3f, z - o), new(x + o, -0.02f, z + o), dark));
        // Steps going down from the north edge to the south.
        for (int i = 0; i < 6; i++)
        {
            float z0 = z - o + i * 0.14f, top = -0.13f * (i + 1);
            l.Add(new(new(x - o, -1.3f, z0), new(x + o, top, z0 + 0.14f), i % 2 == 0 ? wall : dark));
        }
    }

    /// <summary>A wooden ladder climbing to a dark hole in the roof, against a wall if there is one.</summary>
    void StairsUp(List<ColBox> l, GameMap m, int x, int z, Color wall, Color dark)
    {
        Color rail = C(110, 74, 42), rung = C(135, 95, 55);
        // You arrive here facing the most open way, so the ladder goes behind you, on a wall if there is one.
        int behind = (OpenDir(m, x, z) + 2) % 4, dir = behind;
        if (!Tiles.IsBlock(m.Get(x + Dirs.DX[behind], z + Dirs.DZ[behind])))
            foreach (int d in new[] { (behind + 1) % 4, (behind + 3) % 4 })
                if (Tiles.IsBlock(m.Get(x + Dirs.DX[d], z + Dirs.DZ[d]))) { dir = d; break; }
        var c = new Vector2(x + Dirs.DX[dir] * 0.5f, z + Dirs.DZ[dir] * 0.5f);
        var t = new Vector2(-Dirs.DZ[dir], Dirs.DX[dir]);
        var n = new Vector2(-Dirs.DX[dir], -Dirs.DZ[dir]);
        void F(float s0, float s1, float y0, float y1, float d0, float d1, Color col)
        {
            var a = c + t * s0 + n * d0;
            var b = c + t * s1 + n * d1;
            l.Add(new(new(MathF.Min(a.X, b.X), y0, MathF.Min(a.Y, b.Y)), new(MathF.Max(a.X, b.X), y1, MathF.Max(a.Y, b.Y)), col));
        }
        // The hole in the roof, with a stone rim, just out from the wall.
        F(-0.22f, 0.22f, 0.988f, 0.996f, 0.02f, 0.36f, C(6, 5, 4));
        F(-0.27f, 0.27f, 0.96f, 0.988f, 0f, 0.04f, wall);
        F(-0.27f, 0.27f, 0.96f, 0.988f, 0.34f, 0.4f, wall);
        F(-0.27f, -0.22f, 0.96f, 0.988f, 0.04f, 0.34f, wall);
        F(0.22f, 0.27f, 0.96f, 0.988f, 0.04f, 0.34f, wall);
        // The ladder, leaning a little away from the wall at the bottom.
        foreach (float s in new[] { -0.15f, 0.15f })
            for (int k = 0; k < 5; k++)
            {
                float y0 = k * 0.2f, d = 0.2f - k * 0.025f;
                F(s - 0.022f, s + 0.022f, y0, y0 + 0.2f, d, d + 0.04f, rail);
            }
        for (int k = 1; k <= 8; k++)
        {
            float y = k * 0.11f, d = 0.2f - y / 0.2f * 0.025f;
            F(-0.15f, 0.15f, y, y + 0.025f, d + 0.005f, d + 0.035f, rung);
        }
    }

    unsafe void DrawUnderground3D()
    {
        if (map.Style is not (MapStyle.Cave or MapStyle.Dungeon)) return;
        if (!levelDetail.TryGetValue(map, out var detail)) levelDetail[map] = detail = BuildLevelDetail(map);
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableBackfaceCulling();
        treeMat.Maps[(int)MaterialMapIndex.Albedo].Color = White;
        SetMeshTorch(true);
        foreach (var mesh in detail.Lit) Raylib.DrawMesh(mesh, treeMat, Matrix4x4.Identity);
        SetMeshTorch(false);
        // Flames, crystals and mushrooms glow on their own.
        foreach (var mesh in detail.Glow) Raylib.DrawMesh(mesh, treeMat, Matrix4x4.Identity);
        Rlgl.EnableBackfaceCulling();
    }

    /// <summary>Wall torches near the player light up the stone around them.</summary>
    void AddTorchLights()
    {
        if (!levelDetail.TryGetValue(map, out var d)) return;
        var me = new Vector3(px, 0.5f, pz);
        foreach (var t in d.Torches.Where(t => Vector3.DistanceSquared(t, me) < 100f).OrderBy(t => Vector3.DistanceSquared(t, me)).Take(6))
            lights.Add(new Light(t, 3.2f, 0.75f * (1f + 0.1f * MathF.Sin(time * 11f + t.X * 3f))));
    }
}
