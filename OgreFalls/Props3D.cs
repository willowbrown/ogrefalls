using System.Numerics;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>Solid 3D wells and treasure chests (smooth), and items and missiles (voxels).</summary>
partial class Game
{
    Mesh wellMesh, chestMesh, potionMesh, goldMesh, scrollMesh, quiverMesh, sealMesh, arrowMesh, fireMeshA, fireMeshB, boulderMesh, venomMesh;
    readonly Mesh[] boltMeshes = new Mesh[3];
    const float QuiverScale = 0.03f, SealScale = 0.026f, ArrowScale = 0.028f;

    void LoadProps3D()
    {
        wellMesh = SmoothWell();
        chestMesh = SmoothChest();
        potionMesh = SmoothPotion();
        goldMesh = SmoothGold();
        scrollMesh = SmoothScroll();
        quiverMesh = BuildMesh(QuiverVoxels());
        sealMesh = BuildMesh(SealVoxels());
        arrowMesh = BuildMesh(ArrowVoxels());
        fireMeshA = BuildMesh(FireballVoxels(0));
        fireMeshB = BuildMesh(FireballVoxels(1));
        boulderMesh = BuildMesh(BoulderVoxels());
        venomMesh = BuildMesh(VenomVoxels());
        for (int i = 0; i < boltMeshes.Length; i++) boltMeshes[i] = BuildMesh(DarkBoltVoxels(i));
    }

    void UnloadProps3D()
    {
        foreach (var m in new[] { wellMesh, chestMesh, potionMesh, goldMesh, scrollMesh, quiverMesh, sealMesh, arrowMesh, fireMeshA, fireMeshB, boulderMesh, venomMesh }.Concat(boltMeshes))
            Raylib.UnloadMesh(m);
    }

    /// <summary>A leather quiver with banded ends and fletched arrows sticking out of the top.</summary>
    static Color?[,,] QuiverVoxels()
    {
        const int N = 8, H = 15;
        var g = new Color?[N, H, N];
        Color leather = C(130, 80, 40), band = C(80, 50, 25), shaft = C(185, 150, 100);
        Color[] feather = { C(235, 235, 235), C(200, 50, 40), C(235, 235, 235), C(200, 50, 40) };
        var arrows = new (int x, int z)[] { (3, 3), (4, 5), (5, 3), (2, 5) };
        for (int y = 0; y < H; y++)
            for (int z = 0; z < N; z++)
                for (int x = 0; x < N; x++)
                {
                    float dx = x + 0.5f - 4f, dz = z + 0.5f - 4f, r = MathF.Sqrt(dx * dx + dz * dz);
                    if (y <= 8 && r < 2.6f)
                        g[x, y, z] = y is 1 or 7 or 8 ? band : Vary(leather, TreeNoise(x, y, z, 960) * 0.6f);
                }
        for (int a = 0; a < arrows.Length; a++)
        {
            var (ax, az) = arrows[a];
            int top = 13 + a % 2;
            for (int y = 9; y < top - 2; y++) g[ax, y, az] = shaft;
            // Fletching: a slim feather up the shaft, with one vane sticking out at its base.
            for (int y = top - 2; y <= top; y++) g[ax, y, az] = feather[a];
            int side = a % 2 == 0 ? 1 : -1;
            if (ax + side >= 0 && ax + side < N) g[ax + side, top - 2, az] = feather[a];
        }
        return g;
    }

    /// <summary>The Captain's Seal: a gold medallion set with an orange gem, hanging from a chain loop.</summary>
    static Color?[,,] SealVoxels()
    {
        const int W = 12, H = 16, D = 5;
        var g = new Color?[W, H, D];
        Color gold = C(240, 200, 70), darkGold = C(190, 140, 40), gem = C(255, 110, 20), gemLight = C(255, 180, 60), shine = C(255, 250, 220);
        for (int y = 0; y < H; y++)
            for (int z = 0; z < D; z++)
                for (int x = 0; x < W; x++)
                {
                    float dx = x + 0.5f - 6f, dy = y + 0.5f - 5f, r = MathF.Sqrt(dx * dx + dy * dy);
                    if (r < 4.6f && z >= 1 && z <= 3)
                        g[x, y, z] = r > 3.5f ? (z == 2 ? darkGold : gold) : z == 1 ? gem : gold;
                    if (r < 2.6f && (z == 0 || z == 4))
                        g[x, y, z] = z == 4 ? gold : dx < 0 && dy > 0 && r < 1.6f ? (r < 0.9f ? shine : gemLight) : gem; // the gem bulges out of the front
                    // The chain loop above the medallion.
                    float cy = y + 0.5f - 11.5f, cr = MathF.Sqrt(dx * dx + cy * cy);
                    if (z == 2 && y >= 9 && MathF.Abs(cr - 3f) < 0.75f) g[x, y, z] = (x + y) % 2 == 0 ? gold : darkGold;
                }
        return g;
    }

    /// <summary>An arrow pointing along +z: iron head, wooden shaft, four feather vanes at the back.</summary>
    static Color?[,,] ArrowVoxels()
    {
        const int W = 5, H = 5, D = 16;
        var g = new Color?[W, H, D];
        Color shaft = C(185, 150, 100), head = C(170, 172, 182), headDark = C(110, 112, 122), white = C(240, 240, 240), red = C(200, 50, 40);
        for (int z = 2; z <= 12; z++) g[2, 2, z] = shaft;
        // A broad, pointed head.
        for (int z = 12; z <= 15; z++)
        {
            // A flat broadhead: wide at the back, narrowing to a point.
            int r = z switch { 12 => 2, 13 => 1, _ => 0 };
            for (int x = 2 - r; x <= 2 + r; x++) g[x, 2, z] = x == 2 ? head : headDark;
        }
        // Fletching: four vanes, red on top and bottom, white on the sides.
        for (int z = 0; z <= 3; z++)
        {
            int r = z == 3 ? 1 : 2;
            for (int k = 1; k <= r; k++)
            {
                g[2 - k, 2, z] = white; g[2 + k, 2, z] = white;
                g[2, 2 - k, z] = red; g[2, 2 + k, z] = red;
            }
            g[2, 2, z] = shaft;
        }
        return g;
    }

    const int BallGrid = 11;

    /// <summary>A ball of fire: white-hot core, orange body, ragged red flames on the outside.</summary>
    static Color?[,,] FireballVoxels(int seed)
    {
        var g = new Color?[BallGrid, BallGrid, BallGrid];
        Color core = C(255, 250, 210), hot = C(255, 225, 90), body = C(255, 160, 40), flame = C(255, 95, 25);
        float c = BallGrid / 2f;
        for (int y = 0; y < BallGrid; y++)
            for (int z = 0; z < BallGrid; z++)
                for (int x = 0; x < BallGrid; x++)
                {
                    float dx = x + 0.5f - c, dy = y + 0.5f - c, dz = z + 0.5f - c, d = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
                    float n = TreeNoise(x, y, z, 970 + seed);
                    if (d < 2.4f) g[x, y, z] = core;
                    else if (d < 3.7f) g[x, y, z] = n > 0.55f ? hot : body;          // a bright, mottled surface
                    else if (d < 5.2f && n > 0.62f) g[x, y, z] = n > 0.85f ? body : flame; // sparse licks and sparks
                }
        return g;
    }

    /// <summary>A lumpy grey boulder with darker cracks and lighter chips.</summary>
    static Color?[,,] BoulderVoxels()
    {
        var g = new Color?[BallGrid, BallGrid, BallGrid];
        Color rock = C(120, 112, 100), dark = C(72, 66, 60), light = C(150, 142, 130);
        float c = BallGrid / 2f;
        for (int y = 0; y < BallGrid; y++)
            for (int z = 0; z < BallGrid; z++)
                for (int x = 0; x < BallGrid; x++)
                {
                    float dx = x + 0.5f - c, dy = (y + 0.5f - c) * 1.12f, dz = z + 0.5f - c, d = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
                    // Big lumps from a coarse noise, so it looks hewn rather than round.
                    float lump = Hashing.Rand01(x / 3, y / 3 + z / 3 * 5, 980);
                    if (d > 4.3f + lump * 1.1f) continue;
                    float n = TreeNoise(x, y, z, 981);
                    g[x, y, z] = n < 0.15f ? dark : n > 0.85f ? light : Vary(rock, n);
                }
        return g;
    }

    /// <summary>The Spider Queen's venom: a sticky glob of pale silk with green venom oozing through and strands trailing off.</summary>
    static Color?[,,] VenomVoxels()
    {
        var g = new Color?[BallGrid, BallGrid, BallGrid];
        Color silk = C(235, 235, 240), silkDark = C(170, 172, 180), venom = C(120, 220, 70), venomDark = C(60, 150, 40);
        float c = BallGrid / 2f;
        for (int y = 0; y < BallGrid; y++)
            for (int z = 0; z < BallGrid; z++)
                for (int x = 0; x < BallGrid; x++)
                {
                    float dx = x + 0.5f - c, dy = y + 0.5f - c, dz = z + 0.5f - c, d = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
                    float n = TreeNoise(x, y, z, 990);
                    if (d < 3.6f + n * 0.6f)
                        g[x, y, z] = n > 0.72f ? venom : n > 0.62f ? venomDark : (x + y + z) % 3 == 0 ? silkDark : silk;
                }
        // Strands of silk trailing off along the diagonals and axes.
        int m = BallGrid / 2;
        foreach (var (sx, sy, sz) in new[] { (1, 1, 0), (-1, 0, 1), (0, -1, -1), (1, 0, 0), (-1, 1, -1), (0, 0, 1) })
            for (int k = 3; k <= 5; k++)
            {
                int x = m + sx * k, y = m + sy * k, z = m + sz * k;
                if (x >= 0 && y >= 0 && z >= 0 && x < BallGrid && y < BallGrid && z < BallGrid) g[x, y, z] = k == 5 ? venom : silk;
            }
        return g;
    }

    /// <summary>The Wraith Lord's dark bolt: a crackling violet orb with jagged spikes of shadow.</summary>
    static Color?[,,] DarkBoltVoxels(int seed)
    {
        var g = new Color?[BallGrid, BallGrid, BallGrid];
        Color core = C(240, 215, 255), bright = C(200, 120, 255), body = C(140, 60, 210), shadow = C(70, 20, 110);
        float c = BallGrid / 2f;
        for (int y = 0; y < BallGrid; y++)
            for (int z = 0; z < BallGrid; z++)
                for (int x = 0; x < BallGrid; x++)
                {
                    float dx = x + 0.5f - c, dy = y + 0.5f - c, dz = z + 0.5f - c, d = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
                    float n = TreeNoise(x, y, z, 995 + seed);
                    if (d < 2.2f) g[x, y, z] = core;
                    else if (d < 3.4f) g[x, y, z] = n > 0.6f ? bright : body;
                }
        // Jagged spikes of shadow crackling outwards, different on each frame.
        var rng = new Random(400 + seed);
        int m = BallGrid / 2;
        for (int s = 0; s < 9; s++)
        {
            var dir = Vector3.Normalize(new Vector3(rng.NextSingle() - 0.5f, rng.NextSingle() - 0.5f, rng.NextSingle() - 0.5f));
            for (float k = 3f; k <= 5.4f; k += 0.6f)
            {
                var p = new Vector3(m + 0.5f, m + 0.5f, m + 0.5f) + dir * k + new Vector3(rng.NextSingle() - 0.5f, rng.NextSingle() - 0.5f, rng.NextSingle() - 0.5f) * 0.8f;
                int x = (int)p.X, y = (int)p.Y, z = (int)p.Z;
                if (x >= 0 && y >= 0 && z >= 0 && x < BallGrid && y < BallGrid && z < BallGrid) g[x, y, z] = k < 4f ? bright : shadow;
            }
        }
        return g;
    }

    /// <summary>Draws a ball-shaped mesh centred on <paramref name="centre"/>, tumbling by <paramref name="rot"/>.</summary>
    unsafe void DrawBall(Mesh mesh, Vector3 centre, float size, Vector3 rot, Color light)
    {
        treeMat.Maps[(int)MaterialMapIndex.Albedo].Color = light;
        float s = size / BallGrid, h = BallGrid / 2f;
        var m = Raymath.MatrixMultiply(Raymath.MatrixTranslate(0, -h, 0), Raymath.MatrixScale(s, s, s));
        m = Raymath.MatrixMultiply(m, Raymath.MatrixRotateXYZ(rot));
        m = Raymath.MatrixMultiply(m, Raymath.MatrixTranslate(centre.X, centre.Y, centre.Z));
        Raylib.DrawMesh(mesh, treeMat, m);
    }

    /// <summary>Arrows, fireballs and boulders in flight.</summary>
    void DrawArrows3D()
    {
        uint arrowTex = spr["arrow"].Id, fireTex = spr["fireball"].Id, boulderTex = spr["boulder"].Id, webTex = spr["web"].Id, boltTex = spr["bolt"].Id;
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableBackfaceCulling();
        foreach (var pr in projectiles)
        {
            var dir = pr.To - pr.From;
            float turn = MathF.Atan2(dir.X, dir.Z);
            var pos = pr.Pos;
            if (pr.Tex.Id == arrowTex)
            {
                // Tilt the arrow up or down along its flight (aimed shots can go at any angle).
                float flat = MathF.Sqrt(dir.X * dir.X + dir.Z * dir.Z);
                float tilt = MathF.Atan2(dir.Y, MathF.Max(flat, 1e-4f));
                DrawArrowMesh(pos, turn, tilt);
            }
            else if (pr.Tex.Id == fireTex)
            {
                // Fire makes its own light: drawn unshaded, churning, flickering between two shapes.
                int frame = (int)(time * 12f + pos.X * 3f) & 1;
                var rot = new Vector3(time * 7f, time * 5f + turn, time * 3f);
                DrawBall(frame == 0 ? fireMeshA : fireMeshB, pos, pr.Size * (0.95f + 0.1f * MathF.Sin(time * 30f)), rot, White);
            }
            else if (pr.Tex.Id == boulderTex)
            {
                // A boulder rolls end over end in the direction it was thrown.
                float roll = pr.Traveled / (pr.Size * 0.5f);
                var rot = new Vector3(roll * MathF.Cos(turn), 0, -roll * MathF.Sin(turn));
                DrawBall(boulderMesh, pos, pr.Size, rot, Shade(pos, 1f));
            }
            else if (pr.Tex.Id == webTex)
            {
                // Venom wobbles and spins lazily; it glows faintly so it shows in the dark.
                var lit = Shade(pos, 1f);
                lit = C(lit.R + 90, lit.G + 110, lit.B + 80);
                float wob = 1f + 0.08f * MathF.Sin(time * 14f);
                DrawBall(venomMesh, pos, pr.Size * wob, new Vector3(time * 2f, time * 3f + turn, 0), lit);
            }
            else if (pr.Tex.Id == boltTex)
            {
                // Dark magic crackles: it spins fast and its spikes jump between three shapes.
                int frame = (int)(time * 15f + pos.X * 3f) % 3;
                DrawBall(boltMeshes[frame], pos, pr.Size, new Vector3(time * 9f, time * 6f, time * 4f), White);
            }
        }
        // Burning ground (GameCinder.cs): a few small flames licking up from each patch, dying down as it burns out.
        foreach (var b in burns)
        {
            float fade = MathF.Min(1f, b.Life * 1.5f);
            for (int k = 0; k < 3; k++)
            {
                float a = k * 2.1f + b.Pos.X * 5f, ph = time * (9f + k) + b.Pos.Z * 7f;
                float s = (0.22f + 0.07f * MathF.Sin(ph)) * fade;
                var at = b.Pos + new Vector3(MathF.Cos(a) * 0.18f, s * 0.6f, MathF.Sin(a) * 0.18f);
                int frame = (int)(time * 12f + k + b.Pos.X * 3f) & 1;
                DrawBall(frame == 0 ? fireMeshA : fireMeshB, at, s, new Vector3(time * 3f, time * 4f + k, time * 2f), White);
            }
        }
        Rlgl.EnableBackfaceCulling();
    }

    /// <summary>An arrow in flight, centred on <paramref name="pos"/>, pointing along its yaw and tilt (radians, + = up).</summary>
    unsafe void DrawArrowMesh(Vector3 pos, float turn, float tilt)
    {
        var lit = Shade(pos, 1f);
        lit = C(lit.R + 25, lit.G + 22, lit.B + 16);
        treeMat.Maps[(int)MaterialMapIndex.Albedo].Color = lit;
        // The arrow's model lies along +Z with its shaft 2.5 units up; centre it, then pitch, turn and place it.
        var m = Raymath.MatrixMultiply(Raymath.MatrixTranslate(0, -2.5f, 0), Raymath.MatrixScale(ArrowScale, ArrowScale, ArrowScale));
        m = Raymath.MatrixMultiply(m, Raymath.MatrixRotateX(-tilt));
        m = Raymath.MatrixMultiply(m, Raymath.MatrixRotateY(turn));
        m = Raymath.MatrixMultiply(m, Raymath.MatrixTranslate(pos.X, pos.Y, pos.Z));
        Raylib.DrawMesh(arrowMesh, treeMat, m);
    }

    unsafe void DrawPropMesh(Mesh mesh, Vector3 foot, float scale, float turn, Vector3 lightAt, float boost = 0f)
    {
        var lit = Shade(lightAt, 1f);
        if (boost > 0) lit = C(lit.R + (int)(255 * boost), lit.G + (int)(220 * boost), lit.B + (int)(160 * boost));
        treeMat.Maps[(int)MaterialMapIndex.Albedo].Color = lit;
        var m = Raymath.MatrixMultiply(Raymath.MatrixMultiply(Raymath.MatrixScale(scale, scale, scale), Raymath.MatrixRotateY(turn)), Raymath.MatrixTranslate(foot.X, foot.Y, foot.Z));
        Raylib.DrawMesh(mesh, treeMat, m);
    }

    /// <summary>Draws a smooth prop built in world units, standing at <paramref name="foot"/>.</summary>
    void DrawSmoothProp(Mesh mesh, Vector3 foot, float turn, Vector3 lightAt, float boost = 0f)
    {
        var lit = Shade(lightAt, 1f);
        if (boost > 0) lit = C(lit.R + (int)(255 * boost), lit.G + (int)(220 * boost), lit.B + (int)(160 * boost));
        DrawLit(mesh, Raymath.MatrixMultiply(Raymath.MatrixRotateY(turn), Raymath.MatrixTranslate(foot.X, foot.Y, foot.Z)), lit);
    }

    /// <summary>Wells (town props) and chests (items) in view.</summary>
    void DrawProps3D()
    {
        int R = ViewRadius;
        bool Near(float x, float z) => MathF.Abs(x - px) <= R && MathF.Abs(z - pz) <= R;
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableBackfaceCulling();
        foreach (var p in map.Props)
            if (p.Sprite == "well" && Near(p.X, p.Z))
                DrawSmoothProp(wellMesh, new Vector3(p.X, 0, p.Z), 0f, new Vector3(p.X, 0.4f, p.Z));
        foreach (var it in map.Items)
        {
            if (!Near(it.X, it.Z)) continue;
            // Potions and scrolls hover and spin slowly so they catch the eye; gold sits on the ground.
            float bob = 0.05f + MathF.Sin(time * 2.5f + it.X) * 0.03f, spin = time * 1.2f + it.X * 1.7f + it.Z;
            var at = new Vector3(it.X, 0.2f, it.Z);
            switch (it.Kind)
            {
                case ItemKind.Potion: DrawSmoothProp(potionMesh, new Vector3(it.X, bob, it.Z), spin, at, 0.1f); break;
                case ItemKind.FireScroll: DrawSmoothProp(scrollMesh, new Vector3(it.X, bob, it.Z), spin, at, 0.1f); break;
                case ItemKind.Arrows: DrawPropMesh(quiverMesh, new Vector3(it.X, bob, it.Z), QuiverScale, spin, at, 0.1f); break;
                case ItemKind.Seal: DrawPropMesh(sealMesh, new Vector3(it.X, bob + 0.05f, it.Z), SealScale, spin, at, 0.15f); break;
                case ItemKind.Gold: DrawSmoothProp(goldMesh, new Vector3(it.X, 0, it.Z), Hashing.Rand01(it.X, it.Z, 72) * MathF.Tau, at, 0.1f); break;
            }
        }
        foreach (var it in map.Items)
            if (it.Kind == ItemKind.Chest && Near(it.X, it.Z))
            {
                // Chests sit square to the grid with the lock facing open floor, not a wall.
                int first = (int)(Hashing.Rand01(it.X, it.Z, 71) * 4), d = first;
                for (int k = 0; k < 4; k++)
                {
                    d = (first + k) % 4;
                    if (!Tiles.IsBlock(map.Get(it.X + Dirs.DX[d], it.Z + Dirs.DZ[d]))) break;
                }
                float turn = MathF.Atan2(-Dirs.DX[d], -Dirs.DZ[d]);
                DrawSmoothProp(chestMesh, new Vector3(it.X, 0, it.Z), turn, new Vector3(it.X, 0.3f, it.Z));
            }
        Rlgl.EnableBackfaceCulling();
    }
}
