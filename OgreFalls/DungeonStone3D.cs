using System.Numerics;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// Dungeon walls, floors and ceilings in relief. Every brick in the wall texture becomes a raised
/// block standing proud of its mortar, every flagstone a slab of slightly different height, and
/// every ceiling plank a board hanging below the joists. Each block carries its own part of the
/// texture, so the stonework looks the same as before, only solid. The flat surfaces are still
/// drawn behind them and show through as the mortar lines.
/// </summary>
partial class Game
{
    sealed class DungeonStone { public List<Mesh> Brick = new(), Secret = new(), Floor = new(), Ceiling = new(); public int Version; }

    readonly Dictionary<GameMap, DungeonStone> dungeonStone = new(ReferenceEqualityComparer.Instance);
    Material brickMat, secretMat, dfloorMat, ceilingMat, obsidianMat, obsidianSecretMat, obsidianFloorMat, forgeMat, forgeSecretMat;

    /// <summary>The Titan's Forge on Mount Kharun: walls of old iron-dark stone, with molten metal in the seams.</summary>
    static bool ForgeDungeon(GameMap m) => m.Style == MapStyle.Dungeon && m.Place is { Continent: 2, Island: WorldGen.Kharun };

    /// <summary>The Obsidian Halls (the Shattered Isles): black glassy stone with lava in the seams.</summary>
    static bool ObsidianDungeon(GameMap m) => m.Style == MapStyle.Dungeon && m.Place is { Continent: 2, Island: WorldGen.Cinderreach or WorldGen.Kharun };
    bool stoneMatsReady;

    void UnloadDungeonStone()
    {
        foreach (var s in dungeonStone.Values) Free(s);
        dungeonStone.Clear();
    }

    static void Free(DungeonStone s)
    {
        foreach (var m in s.Brick.Concat(s.Secret).Concat(s.Floor).Concat(s.Ceiling)) Raylib.UnloadMesh(m);
    }

    /// <summary>Changes when a secret wall opens or a trap is found, so the stonework is rebuilt to match.</summary>
    static int StoneVersion(GameMap m)
    {
        int v = 0;
        for (int z = 0; z < m.H; z++)
            for (int x = 0; x < m.W; x++)
                if (m.T[x, z] is Tile.Secret or Tile.TrapHidden or Tile.TrapShown) v = v * 31 + (int)m.T[x, z] + x * 7 + z * 13;
        return v;
    }

    /// <summary>
    /// A raised block: its base face lies on a surface at <paramref name="o"/> spanning du along
    /// <paramref name="u"/> and dv along <paramref name="v"/>; it stands <paramref name="depth"/> out
    /// along <paramref name="n"/>. The face shows the texture between uv0 and uv1; the sides reuse its edges.
    /// </summary>
    static void Block(TexMeshBuilder b, Vector3 o, Vector3 u, Vector3 v, Vector3 n, float du, float dv, float depth, Vector2 uv0, Vector2 uv1, float faceLight)
    {
        var p00 = o; var p10 = o + u * du; var p11 = o + u * du + v * dv; var p01 = o + v * dv;
        var f = n * depth;
        Vector2 t00 = uv0, t10 = new(uv1.X, uv0.Y), t11 = uv1, t01 = new(uv0.X, uv1.Y);
        void Q(Vector3 a, Vector3 bb, Vector3 c, Vector3 d, Vector2 ta, Vector2 tb, Vector2 tc, Vector2 td, Vector3 normal, float baseLight)
        {
            float l = baseLight * (normal.Y > 0.5f ? 1.08f : normal.Y < -0.5f ? 0.55f : 1f);
            var col = C((int)(255 * l), (int)(255 * l), (int)(255 * l));
            b.P.Add(a); b.P.Add(bb); b.P.Add(c); b.P.Add(d);
            b.UV.Add(ta); b.UV.Add(tb); b.UV.Add(tc); b.UV.Add(td);
            for (int i = 0; i < 4; i++) b.Col.Add(col);
        }
        Q(p00 + f, p10 + f, p11 + f, p01 + f, t00, t10, t11, t01, n, faceLight);                // the face
        Q(p00, p10, p10 + f, p00 + f, t00, t10, t10, t00, -v, faceLight * 0.72f);              // edge along u at v=0
        Q(p01, p11, p11 + f, p01 + f, t01, t11, t11, t01, v, faceLight * 0.72f);               // edge along u at v=dv
        Q(p00, p01, p01 + f, p00 + f, t00, t01, t01, t00, -u, faceLight * 0.8f);               // edge along v at u=0
        Q(p10, p11, p11 + f, p10 + f, t10, t11, t11, t10, u, faceLight * 0.8f);                // edge along v at u=du
    }

    DungeonStone BuildDungeonStone(GameMap m)
    {
        var brick = new TexMeshBuilder();
        var secret = new TexMeshBuilder();
        var floor = new TexMeshBuilder();
        var ceiling = new TexMeshBuilder();
        const float P = 1f / 32f; // one texture pixel in world units

        for (int z = 0; z < m.H; z++)
            for (int x = 0; x < m.W; x++)
            {
                var t = m.T[x, z];
                if (Tiles.IsBlock(t) || Tiles.IsWater(t)) continue;

                // ---- walls: the bricks of the texture, raised
                for (int d = 0; d < 4; d++)
                {
                    var wt = m.Get(x + Dirs.DX[d], z + Dirs.DZ[d]);
                    if (wt is not (Tile.DungeonWall or Tile.Secret)) continue;
                    var b = wt == Tile.Secret ? secret : brick;
                    var c = new Vector3(x + Dirs.DX[d] * 0.5f, 0, z + Dirs.DZ[d] * 0.5f);
                    var along = new Vector3(-Dirs.DZ[d], 0, Dirs.DX[d]);
                    var n = new Vector3(-Dirs.DX[d], 0, -Dirs.DZ[d]);
                    var a = c - along * 0.5f;
                    int wx = x + Dirs.DX[d], wz = z + Dirs.DZ[d];
                    for (int row = 0; row < 4; row++)
                    {
                        // Texture rows of 8 pixels: 7 of brick then a mortar line; odd rows are offset by half a brick.
                        int top = row * 8, bottom = row * 8 + 7; // pixel rows [top, bottom)
                        float y0 = 1f - bottom * P, y1 = 1f - top * P;
                        int[][] spans = row % 2 == 0 ? new[] { new[] { 0, 15 }, new[] { 16, 31 } } : new[] { new[] { 0, 7 }, new[] { 8, 23 }, new[] { 24, 32 } };
                        for (int k = 0; k < spans.Length; k++)
                        {
                            int px0 = spans[k][0], px1 = spans[k][1];
                            float depth = 0.022f + Hashing.Rand01(wx * 4 + k + row * 3, wz * 4 + d, 1600) * 0.022f;
                            Block(b, a + along * (px0 * P) + Vector3.UnitY * y0, along, Vector3.UnitY, n, (px1 - px0) * P, y1 - y0, depth,
                                new(px0 * P, bottom * P), new(px1 * P, top * P), 1f);
                        }
                    }
                }

                // ---- floor: four flagstones per tile, each a slab of its own height
                if (t is Tile.DungeonFloor or Tile.Door or Tile.DoorOpen or Tile.TrapHidden)
                    for (int sz = 0; sz < 2; sz++)
                        for (int sx = 0; sx < 2; sx++)
                        {
                            float u0 = (sx * 16 + 1) * P, v0 = (sz * 16 + 1) * P, size = 15 * P;
                            float h = 0.012f + Hashing.Rand01(x * 2 + sx, z * 2 + sz, 1601) * 0.022f;
                            Block(floor, new(x - 0.5f + u0, 0, z - 0.5f + v0), Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY, size, size, h,
                                new(u0, v0), new(u0 + size, v0 + size), 1f);
                        }

                // ---- ceiling: four planks per tile, hanging below the joists
                for (int row = 0; row < 4; row++)
                {
                    float v0 = row * 8 * P, dv = 7 * P;
                    float h = 0.02f + Hashing.Rand01(x, z * 4 + row, 1602) * 0.012f;
                    Block(ceiling, new(x - 0.5f, 1f, z - 0.5f + v0), Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitY, 1f, dv, h,
                        new(0, v0), new(1, v0 + dv), 0.8f);
                }
            }

        return new DungeonStone
        {
            Brick = UploadTexMeshes(brick), Secret = UploadTexMeshes(secret),
            Floor = UploadTexMeshes(floor), Ceiling = UploadTexMeshes(ceiling), Version = StoneVersion(m),
        };
    }

    unsafe void DrawDungeonStone()
    {
        if (map.Style != MapStyle.Dungeon) return;
        if (!stoneMatsReady)
        {
            Material Mat(string key)
            {
                var mat = Raylib.LoadMaterialDefault();
                mat.Shader = fogMesh;
                mat.Maps[(int)MaterialMapIndex.Albedo].Texture = tex[key];
                return mat;
            }
            brickMat = Mat("brick"); secretMat = Mat("secret"); dfloorMat = Mat("dfloor"); ceilingMat = Mat("ceiling");
            obsidianMat = Mat("obsidian"); obsidianSecretMat = Mat("obsidiansecret"); obsidianFloorMat = Mat("obsidianfloor");
            forgeMat = Mat("forgewall"); forgeSecretMat = Mat("forgesecret");
            stoneMatsReady = true;
        }
        int version = StoneVersion(map);
        if (dungeonStone.TryGetValue(map, out var stone) && stone.Version != version) { Free(stone); dungeonStone.Remove(map); stone = null; }
        if (stone == null) dungeonStone[map] = stone = BuildDungeonStone(map);

        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableBackfaceCulling();
        SetMeshTorch(true);
        bool obs = ObsidianDungeon(map);
        bool forge = ForgeDungeon(map);
        foreach (var mesh in stone.Brick) Raylib.DrawMesh(mesh, forge ? forgeMat : obs ? obsidianMat : brickMat, Matrix4x4.Identity);
        foreach (var mesh in stone.Secret) Raylib.DrawMesh(mesh, forge ? forgeSecretMat : obs ? obsidianSecretMat : secretMat, Matrix4x4.Identity);
        foreach (var mesh in stone.Floor) Raylib.DrawMesh(mesh, obs ? obsidianFloorMat : dfloorMat, Matrix4x4.Identity);
        foreach (var mesh in stone.Ceiling) Raylib.DrawMesh(mesh, ceilingMat, Matrix4x4.Identity);
        SetMeshTorch(false);
        Rlgl.EnableBackfaceCulling();
    }
}
