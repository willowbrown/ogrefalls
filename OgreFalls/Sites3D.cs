using System.Numerics;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// The world-map landmarks as solid voxel models: walled towns, cave mounds, dungeon towers,
/// the falls themselves, and the ships moored at the ports.
/// </summary>
partial class Game
{
    Mesh townMesh, caveMesh, towerMesh, shipMesh;
    readonly Mesh[] fallsMeshes = new Mesh[3];
    const float TownScale = 0.056f, CaveScale = 0.055f, TowerScale = 0.06f, FallsScale = 0.055f, ShipScale = 0.05f;

    void LoadSites3D()
    {
        townMesh = BuildMesh(TownVoxels());
        caveMesh = BuildMesh(CaveVoxels());
        towerMesh = BuildMesh(TowerVoxels());
        shipMesh = BuildMesh(ShipVoxels());
        for (int i = 0; i < fallsMeshes.Length; i++) fallsMeshes[i] = BuildMesh(FallsVoxels(i));
    }

    void UnloadSites3D()
    {
        foreach (var m in new[] { townMesh, caveMesh, towerMesh, shipMesh }.Concat(fallsMeshes)) Raylib.UnloadMesh(m);
    }

    static void Fill(Color?[,,] g, int x0, int y0, int z0, int x1, int y1, int z1, Color c)
    {
        for (int y = y0; y <= y1; y++)
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                    if (x >= 0 && y >= 0 && z >= 0 && x < g.GetLength(0) && y < g.GetLength(1) && z < g.GetLength(2)) g[x, y, z] = c;
    }

    /// <summary>A tiny walled village: a palisade with a gate, three cottages and a church spire.</summary>
    static Color?[,,] TownVoxels()
    {
        const int N = 20, H = 15;
        var g = new Color?[N, H, N];
        Color wood = C(120, 80, 45), woodDark = C(85, 55, 30), wall = C(225, 205, 160), timber = C(90, 60, 35);
        Color roof = C(180, 60, 45), stone = C(150, 145, 135), spire = C(70, 80, 100), gold = C(240, 200, 70);
        float c = N / 2f;
        for (int z = 0; z < N; z++)
            for (int x = 0; x < N; x++)
            {
                float dx = x + 0.5f - c, dz = z + 0.5f - c, r = MathF.Sqrt(dx * dx + dz * dz);
                if (r < 8.3f || r >= 9.3f || (dz > 0 && MathF.Abs(dx) < 1.6f)) continue; // ring, with the gate gap at the front
                int top = (x + z) % 2 == 0 ? 4 : 3;                                       // pointed stakes
                for (int y = 0; y <= top; y++) g[x, y, z] = y == top ? woodDark : wood;
            }
        // Gate posts.
        Fill(g, 7, 0, 18, 7, 5, 18, woodDark);
        Fill(g, 12, 0, 18, 12, 5, 18, woodDark);

        void Cottage(int x0, int z0, int x1, int z1)
        {
            Fill(g, x0, 0, z0, x1, 3, z1, wall);
            foreach (var (cx, cz) in new[] { (x0, z0), (x1, z0), (x0, z1), (x1, z1) }) Fill(g, cx, 0, cz, cx, 3, cz, timber);
            Fill(g, (x0 + x1) / 2, 0, z1, (x0 + x1) / 2, 1, z1, timber); // door
            for (int k = 0; k < 3; k++) Fill(g, x0 - 1 + k, 4 + k, z0 - 1 + k, x1 + 1 - k, 4 + k, z1 + 1 - k, roof);
        }
        Cottage(3, 5, 7, 8);
        Cottage(12, 3, 16, 6);
        Cottage(4, 11, 7, 14);
        // The church: a stone tower with a slate spire and a golden tip.
        Fill(g, 11, 0, 10, 14, 8, 13, stone);
        Fill(g, 12, 6, 13, 13, 7, 13, C(30, 30, 40)); // belfry opening
        for (int k = 0; k < 3; k++) Fill(g, 11 + k / 2, 9 + k, 10 + k / 2, 14 - k / 2, 9 + k, 13 - k / 2, spire);
        Fill(g, 12, 12, 11, 13, 13, 12, spire);
        Fill(g, 12, 14, 11, 12, 14, 11, gold);
        return g;
    }

    /// <summary>A rocky, mossy mound with a dark cave mouth on its front (+z) side.</summary>
    static Color?[,,] CaveVoxels()
    {
        const int N = 20, H = 12;
        var g = new Color?[N, H, N];
        Color rock = C(112, 102, 92), rockDark = C(80, 72, 66), moss = C(80, 120, 55), black = C(14, 11, 10), rim = C(55, 48, 42);
        float c = N / 2f;
        bool InMouth(int x, int y) { float dx = x + 0.5f - c; return dx * dx / 9.5f + (y + 0.5f) * (y + 0.5f) / 40f < 1f; }
        for (int y = 0; y < H; y++)
            for (int z = 0; z < N; z++)
                for (int x = 0; x < N; x++)
                {
                    float dx = x + 0.5f - c, dy = y + 1.5f, dz = z + 0.5f - c;
                    float n = TreeNoise(x, y, z, 1100), lump = Hashing.Rand01(x / 3, y / 3 + z / 3 * 7, 1101);
                    if (dx * dx / 81f + dy * dy / 121f + dz * dz / 81f > 0.85f + lump * 0.3f) continue;
                    if (InMouth(x, y) && z > c) continue;                  // the tunnel into the hill
                    g[x, y, z] = InMouth(x, y) && z == (int)c ? black      // darkness at the back of the tunnel
                        : InMouth(x - 1, y) || InMouth(x + 1, y) || InMouth(x, y - 1) ? rim
                        : n < 0.2f ? rockDark : Vary(rock, n);
                }
        // Moss on whatever faces the sky.
        for (int z = 0; z < N; z++)
            for (int x = 0; x < N; x++)
                for (int y = H - 1; y >= 0; y--)
                    if (g[x, y, z] != null)
                    {
                        if (y > 3 && TreeNoise(x, y, z, 1102) > 0.35f) g[x, y, z] = Vary(moss, TreeNoise(z, x, y, 1103));
                        break;
                    }
        return g;
    }

    /// <summary>A round stone keep tower: battlements, a door on the front (+z), arrow slits and a red flag.</summary>
    static Color?[,,] TowerVoxels()
    {
        const int N = 12, H = 30;
        var g = new Color?[N, H, N];
        Color stone = C(140, 134, 124), mortar = C(98, 92, 86), door = C(90, 60, 30), slit = C(20, 18, 18), pole = C(80, 60, 40), flag = C(200, 40, 35);
        float c = N / 2f;
        for (int y = 0; y < 26; y++)
            for (int z = 0; z < N; z++)
                for (int x = 0; x < N; x++)
                {
                    float dx = x + 0.5f - c, dz = z + 0.5f - c, r = MathF.Sqrt(dx * dx + dz * dz);
                    float ang = MathF.Atan2(dz, dx);
                    float radius = y < 3 ? 5.4f : y >= 23 ? 5.6f : 4.6f; // flared base and overhanging battlements
                    if (r >= radius) continue;
                    if (y == 25 && ((int)((ang + MathF.PI) / MathF.Tau * 12) % 2 == 0 || r < 4.2f)) continue; // merlons
                    if (y >= 24 && r < 4.2f) continue;                                                       // the open roof
                    int course = (int)((ang + MathF.PI) / MathF.Tau * 16 + (y % 2) * 0.5f);
                    g[x, y, z] = y % 3 == 2 ? mortar : Vary(stone, TreeNoise(course, y, 0, 1110));
                }
        // Door and arrow slits.
        for (int y = 0; y <= 4; y++)
            for (int x = 4; x <= 7; x++)
                if (y < 4 || x is 5 or 6)
                    for (int z = 8; z < N; z++) if (g[x, y, z] != null) g[x, y, z] = door;
        foreach (int sy in new[] { 10, 11, 17, 18 })
        {
            for (int z = 8; z < N; z++) if (g[5, sy, z] != null) g[5, sy, z] = slit;
            for (int z = 0; z < 4; z++) if (g[6, sy, z] != null) g[6, sy, z] = slit;
            for (int x = 8; x < N; x++) if (g[x, sy, 5] != null) g[x, sy, 5] = slit;
            for (int x = 0; x < 4; x++) if (g[x, sy, 6] != null) g[x, sy, 6] = slit;
        }
        // Flagpole and flag.
        Fill(g, 5, 24, 5, 5, 29, 5, pole);
        Fill(g, 6, 27, 5, 8, 29, 5, flag);
        return g;
    }

    /// <summary>
    /// Ogre Falls: a tall mossy cliff with a waterfall pouring down its front (+z) into a rocky pool.
    /// Frames shift the water's stripes so it flows.
    /// </summary>
    static Color?[,,] FallsVoxels(int frame)
    {
        const int N = 20, H = 30;
        var g = new Color?[N, H, N];
        Color rock = C(95, 90, 85), rockDark = C(65, 62, 60), moss = C(70, 110, 55);
        Color[] water = { C(235, 245, 255), C(120, 175, 230), C(60, 110, 190) };
        Color pool = C(50, 95, 170), foam = C(225, 238, 250);
        const int cliffBack = 10, lipH = 23;
        for (int z = 0; z < cliffBack; z++)
            for (int x = 0; x < N; x++)
            {
                bool channel = x >= 7 && x <= 12;
                int h = channel ? lipH : lipH + 1 + (int)(Hashing.Rand01(x / 2, z / 2, 1120) * 5);
                if (x < 2 || x > 17) h -= 6;                       // shoulders step down at the sides
                for (int y = 0; y <= h; y++)
                {
                    float n = TreeNoise(x, y, z, 1121);
                    g[x, y, z] = y == h && !channel ? Vary(moss, n) : n < 0.2f ? rockDark : Vary(rock, n);
                }
                if (channel) g[x, lipH, z] = water[(z + frame) % 3 == 0 ? 0 : 1]; // the river running to the edge
            }
        // The falling water, a voxel proud of the cliff face.
        for (int y = 0; y <= lipH; y++)
            for (int x = 7; x <= 12; x++)
                g[x, y, cliffBack] = water[((lipH - y) + frame + (x % 2)) % 3];
        // The pool, its rocky rim and the foam where the water lands.
        for (int z = cliffBack; z < N; z++)
            for (int x = 0; x < N; x++)
            {
                float dx = x + 0.5f - 10f, dz = z + 0.5f - 14f, r = MathF.Sqrt(dx * dx + dz * dz);
                if (r < 6.2f) g[x, 0, z] = pool;
                else if (r < 7.6f) for (int y = 0; y <= 1 + (int)(Hashing.Rand01(x, z, 1122) * 2); y++) g[x, y, z] = Vary(rock, TreeNoise(x, y, z, 1123));
            }
        for (int x = 6; x <= 13; x++)
            for (int z = cliffBack + 1; z <= cliffBack + 2; z++)
                if ((x + z + frame) % 3 != 0) g[x, 1, z] = foam;
        return g;
    }

    /// <summary>A small sailing ship: a tapered hull, deck rail, stern cabin, mast, striped sail and pennant. Bow is +z.</summary>
    static Color?[,,] ShipVoxels()
    {
        const int W = 12, H = 25, D = 26;
        var g = new Color?[W, H, D];
        Color hull = C(110, 70, 40), hullDark = C(70, 45, 25), deck = C(170, 130, 80), cabin = C(140, 95, 55);
        Color mast = C(80, 55, 30), sail = C(240, 235, 220), stripe = C(190, 45, 40), pennant = C(200, 40, 35);
        float c = W / 2f;
        for (int z = 0; z < D; z++)
        {
            float hw = z < 17 ? 5.2f : 5.2f * (D - z) / (D - 17f);
            for (int y = 0; y <= 6; y++)
            {
                float half = hw * (0.5f + 0.5f * MathF.Min(1f, y / 4f));
                for (int x = 0; x < W; x++)
                {
                    float dx = MathF.Abs(x + 0.5f - c);
                    if (dx >= half) continue;
                    bool edge = dx >= half - 1f || z == 0;
                    if (y == 6) { if (edge) g[x, y, z] = hullDark; continue; }  // the rail
                    g[x, y, z] = y == 5 && !edge ? deck : y == 0 ? hullDark : y == 3 ? hullDark : Vary(hull, TreeNoise(x, y, z, 1130) * 0.5f);
                }
            }
        }
        Fill(g, 3, 6, 1, 8, 8, 5, cabin);
        Fill(g, 2, 9, 0, 9, 9, 6, hullDark);
        Fill(g, 5, 6, 13, 6, 23, 14, mast);
        Fill(g, 0, 21, 12, 11, 21, 12, mast);              // the yard
        for (int y = 10; y <= 20; y++)
            for (int x = 1; x <= 10; x++)
                g[x, y, x is >= 3 and <= 8 && y is >= 12 and <= 18 ? 11 : 12] = y is 15 or 16 ? stripe : sail; // billowing sail
        Fill(g, 7, 22, 13, 9, 23, 13, pennant);
        return g;
    }

    unsafe void DrawSiteMesh(Mesh mesh, float x, float y, float z, float scale, float turn, float roll = 0f)
    {
        treeMat.Maps[(int)MaterialMapIndex.Albedo].Color = Shade(new Vector3(x, 0.6f, z), 1f);
        var m = Raymath.MatrixMultiply(Raymath.MatrixScale(scale, scale, scale), Raymath.MatrixRotateZ(roll));
        m = Raymath.MatrixMultiply(m, Raymath.MatrixRotateY(turn));
        m = Raymath.MatrixMultiply(m, Raymath.MatrixTranslate(x, y, z));
        Raylib.DrawMesh(mesh, treeMat, m);
    }

    /// <summary>Faces a landmark's entrance towards open, walkable ground rather than a mountain or the sea.</summary>
    float OpenFacing(int x, int z)
    {
        int first = (int)(Hashing.Rand01(x, z, 1140) * 4);
        for (int k = 0; k < 4; k++)
        {
            int d = (first + k + 2) % 4;
            var t = world.Get(x + Dirs.DX[d], z + Dirs.DZ[d]);
            if (!Tiles.IsBlock(t) && !Tiles.IsWater(t)) return MathF.Atan2(Dirs.DX[d], Dirs.DZ[d]);
        }
        return 0f;
    }

    void DrawSites3D()
    {
        if (map != world) return;
        int R = ViewRadius;
        bool Near(float x, float z) => MathF.Abs(x - px) <= R && MathF.Abs(z - pz) <= R;
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableBackfaceCulling();
        // The Shattered Isles: a small boat at every jetty (WorldIsles.cs).
        foreach (var l in world.Landings)
            if (Near(l.BoatX, l.BoatZ))
            {
                float turn = MathF.Atan2(l.BoatX - l.DockX, l.BoatZ - l.DockZ);
                float bob = MathF.Sin(time * 1.5f + l.BoatX) * 0.03f, roll = MathF.Sin(time * 1.1f + l.BoatZ) * 0.06f;
                DrawSiteMesh(shipMesh, l.BoatX, -0.2f + bob, l.BoatZ, ShipScale * 0.6f, turn, roll);
            }
        foreach (var p in world.Places)
        {
            if (p.IsPort && Near(p.ShipX, p.ShipZ))
            {
                // The ship rides the swell, bow pointing out to sea away from the dock.
                float turn = MathF.Atan2(p.ShipX - p.DockX, p.ShipZ - p.DockZ);
                float bob = MathF.Sin(time * 1.3f + p.ShipX) * 0.025f, roll = MathF.Sin(time * 0.9f + p.ShipZ) * 0.05f;
                DrawSiteMesh(shipMesh, p.ShipX, -0.2f + bob, p.ShipZ, ShipScale, turn, roll);
            }
            if (!Near(p.X, p.Z) || (p.X == px && p.Z == pz)) continue; // standing at the entrance: don't draw it over the camera
            switch (p.Kind)
            {
                case PlaceKind.Town: DrawSiteMesh(townMesh, p.X, 0, p.Z, TownScale, OpenFacing(p.X, p.Z)); break;
                case PlaceKind.Cave: DrawSiteMesh(caveMesh, p.X, 0, p.Z, CaveScale, OpenFacing(p.X, p.Z)); break;
                default:
                    if (p.IsFinal) DrawSiteMesh(fallsMeshes[(int)(time * 8f) % fallsMeshes.Length], p.X, 0, p.Z, FallsScale, OpenFacing(p.X, p.Z));
                    else DrawSiteMesh(towerMesh, p.X, 0, p.Z, TowerScale, OpenFacing(p.X, p.Z));
                    break;
            }
        }
        Rlgl.EnableBackfaceCulling();
    }
}
