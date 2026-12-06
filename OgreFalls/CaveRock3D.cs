using System.Numerics;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// Cave walls, floors and roofs as real uneven rock instead of flat squares. Every surface is cut
/// into a fine grid and each point is pushed by the same smooth 3D noise field, so neighbouring
/// surfaces stay joined while the walls bulge and recede, the roof sags and the floor undulates.
/// Points touching anything that isn't plain cave (water, stairs) stay put so nothing tears.
/// </summary>
partial class Game
{
    sealed class CaveRock { public List<Mesh> Walls = new(), Floors = new(); }

    readonly Dictionary<GameMap, CaveRock> caveRock = new(ReferenceEqualityComparer.Instance);
    Material caveWallMat, caveFloorMat, iceWallMat, iceFloorMat;
    bool caveMatsReady;

    void UnloadCaveRock()
    {
        foreach (var r in caveRock.Values) foreach (var m in r.Walls.Concat(r.Floors)) Raylib.UnloadMesh(m);
        caveRock.Clear();
    }

    static float Smooth(float t) => t * t * (3 - 2 * t);

    static float ValueNoise(Vector3 p, int salt)
    {
        int x0 = (int)MathF.Floor(p.X), y0 = (int)MathF.Floor(p.Y), z0 = (int)MathF.Floor(p.Z);
        float fx = Smooth(p.X - x0), fy = Smooth(p.Y - y0), fz = Smooth(p.Z - z0);
        float H(int x, int y, int z) => Hashing.Rand01(x * 73 + z * 19, y * 31 + z * 7, salt);
        float L(float a, float b, float t) => a + (b - a) * t;
        float x00 = L(H(x0, y0, z0), H(x0 + 1, y0, z0), fx), x10 = L(H(x0, y0 + 1, z0), H(x0 + 1, y0 + 1, z0), fx);
        float x01 = L(H(x0, y0, z0 + 1), H(x0 + 1, y0, z0 + 1), fx), x11 = L(H(x0, y0 + 1, z0 + 1), H(x0 + 1, y0 + 1, z0 + 1), fx);
        return L(L(x00, x10, fy), L(x01, x11, fy), fz);
    }

    sealed class TexMeshBuilder
    {
        public readonly List<Vector3> P = new();
        public readonly List<Vector2> UV = new();
        public readonly List<Color> Col = new();
        public int Quads => P.Count / 4;
    }

    static unsafe List<Mesh> UploadTexMeshes(TexMeshBuilder b)
    {
        var meshes = new List<Mesh>();
        const int perMesh = 15000;
        for (int q0 = 0; q0 < b.Quads; q0 += perMesh)
        {
            int quads = Math.Min(perMesh, b.Quads - q0), verts = quads * 4;
            var mesh = new Mesh(verts, quads * 2);
            mesh.AllocVertices(); mesh.AllocTexCoords(); mesh.AllocColors(); mesh.AllocIndices();
            var vs = mesh.VerticesAs<Vector3>();
            var ts = mesh.TexCoordsAs<Vector2>();
            var cs = mesh.ColorsAs<Color>();
            var ix = mesh.IndicesAs<ushort>();
            for (int i = 0; i < verts; i++) { vs[i] = b.P[q0 * 4 + i]; ts[i] = b.UV[q0 * 4 + i]; cs[i] = b.Col[q0 * 4 + i]; }
            for (int q = 0; q < quads; q++)
            {
                int v = q * 4;
                ix[q * 6] = (ushort)v; ix[q * 6 + 1] = (ushort)(v + 1); ix[q * 6 + 2] = (ushort)(v + 2);
                ix[q * 6 + 3] = (ushort)v; ix[q * 6 + 4] = (ushort)(v + 2); ix[q * 6 + 5] = (ushort)(v + 3);
            }
            Raylib.UploadMesh(ref mesh, false);
            meshes.Add(mesh);
        }
        return meshes;
    }

    /// <summary>
    /// Where a point on a cave surface really is once the rock is roughened. A pure function of
    /// position, so surfaces that share a point stay joined. Points touching anything that isn't
    /// plain cave (water, stairs) don't move.
    /// </summary>
    static Vector3 CaveDisplace(GameMap m, Vector3 p)
    {
        const float e = 0.001f;
        for (int tz = (int)MathF.Floor(p.Z + 0.5f - e); tz <= (int)MathF.Floor(p.Z + 0.5f + e); tz++)
            for (int tx = (int)MathF.Floor(p.X + 0.5f - e); tx <= (int)MathF.Floor(p.X + 0.5f + e); tx++)
                if (m.Get(tx, tz) is not (Tile.CaveFloor or Tile.CaveWall)) return p;
        var q = p * 1.35f;
        float dx = (ValueNoise(q, 1500) - 0.5f) * 0.3f;
        float dz = (ValueNoise(q, 1501) - 0.5f) * 0.3f;
        float ampY = 0.05f + 0.16f * Math.Clamp(p.Y, 0f, 1f);
        float dy = (ValueNoise(q * 1.3f, 1502) - 0.5f) * 2f * ampY;
        return p + new Vector3(dx, dy, dz);
    }

    CaveRock BuildCaveRock(GameMap m)
    {
        const int Sub = 4;
        Vector3 Displace(Vector3 p) => CaveDisplace(m, p);

        var L = Vector3.Normalize(new Vector3(0.3f, 0.85f, 0.45f));
        void Surface(TexMeshBuilder b, Vector3 origin, Vector3 u, Vector3 v, Func<Vector3, Vector2> uvOf, bool roof)
        {
            var grid = new Vector3[Sub + 1, Sub + 1];
            var flat = new Vector3[Sub + 1, Sub + 1];
            for (int j = 0; j <= Sub; j++)
                for (int i = 0; i <= Sub; i++)
                {
                    flat[i, j] = origin + u * (i / (float)Sub) + v * (j / (float)Sub);
                    grid[i, j] = Displace(flat[i, j]);
                }
            for (int j = 0; j < Sub; j++)
                for (int i = 0; i < Sub; i++)
                {
                    var a = grid[i, j]; var bb = grid[i + 1, j]; var c = grid[i + 1, j + 1]; var d = grid[i, j + 1];
                    var n = Vector3.Cross(bb - a, d - a);
                    n = n.LengthSquared() > 1e-8f ? Vector3.Normalize(n) : Vector3.UnitY;
                    if (roof) n = -n;
                    // Light the lumps so they read as rock: faces turned up and towards the light are brighter.
                    float f = 0.62f + 0.42f * MathF.Abs(Vector3.Dot(n, L)) + (ValueNoise(a * 3f, 1503) - 0.5f) * 0.18f;
                    var col = C((int)(255 * f), (int)(255 * f), (int)(255 * f));
                    foreach (var (p, fp) in new[] { (a, flat[i, j]), (bb, flat[i + 1, j]), (c, flat[i + 1, j + 1]), (d, flat[i, j + 1]) })
                    {
                        b.P.Add(p); b.UV.Add(uvOf(fp)); b.Col.Add(col);
                    }
                }
        }

        var walls = new TexMeshBuilder();
        var floors = new TexMeshBuilder();
        for (int z = 0; z < m.H; z++)
            for (int x = 0; x < m.W; x++)
            {
                var t = m.T[x, z];
                if (Tiles.IsBlock(t)) continue;
                // Floor (plain cave floor only; water and stairs are drawn as before).
                if (t == Tile.CaveFloor)
                    Surface(floors, new(x - 0.5f, 0, z - 0.5f), Vector3.UnitX, Vector3.UnitZ, p => new(p.X, p.Z), false);
                // Roof over every open tile.
                Surface(walls, new(x - 0.5f, 1, z - 0.5f), Vector3.UnitX, Vector3.UnitZ, p => new(p.X, p.Z), true);
                // Walls.
                for (int d = 0; d < 4; d++)
                {
                    if (m.Get(x + Dirs.DX[d], z + Dirs.DZ[d]) != Tile.CaveWall) continue;
                    var c = new Vector3(x + Dirs.DX[d] * 0.5f, 0, z + Dirs.DZ[d] * 0.5f);
                    var along = new Vector3(-Dirs.DZ[d], 0, Dirs.DX[d]);
                    var start = c - along * 0.5f;
                    bool alongX = along.X != 0;
                    Surface(walls, start, along, Vector3.UnitY, p => new(alongX ? p.X : p.Z, 1f - p.Y), false);
                }
            }
        return new CaveRock { Walls = UploadTexMeshes(walls), Floors = UploadTexMeshes(floors) };
    }

    /// <summary>The Icewell Caverns on Rimeholm (the Shattered Isles): walls and floor of ice instead of rock.</summary>
    static bool IcyCave(GameMap m) => m.Style == MapStyle.Cave && m.Place is { Continent: 2, Island: WorldGen.Rimeholm };

    unsafe void DrawCaveRock()
    {
        if (map.Style != MapStyle.Cave) return;
        if (!caveMatsReady)
        {
            caveWallMat = Raylib.LoadMaterialDefault();
            caveWallMat.Shader = fogMesh;
            caveWallMat.Maps[(int)MaterialMapIndex.Albedo].Texture = tex["cavewall"];
            caveFloorMat = Raylib.LoadMaterialDefault();
            caveFloorMat.Shader = fogMesh;
            caveFloorMat.Maps[(int)MaterialMapIndex.Albedo].Texture = tex["cavefloor"];
            iceWallMat = Raylib.LoadMaterialDefault();
            iceWallMat.Shader = fogMesh;
            iceWallMat.Maps[(int)MaterialMapIndex.Albedo].Texture = tex["icewall"];
            iceFloorMat = Raylib.LoadMaterialDefault();
            iceFloorMat.Shader = fogMesh;
            iceFloorMat.Maps[(int)MaterialMapIndex.Albedo].Texture = tex["icefloor"];
            caveMatsReady = true;
        }
        if (!caveRock.TryGetValue(map, out var rock)) caveRock[map] = rock = BuildCaveRock(map);
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableBackfaceCulling();
        SetMeshTorch(true);
        bool icy = IcyCave(map);
        foreach (var mesh in rock.Walls) Raylib.DrawMesh(mesh, icy ? iceWallMat : caveWallMat, Matrix4x4.Identity);
        foreach (var mesh in rock.Floors) Raylib.DrawMesh(mesh, icy ? iceFloorMat : caveFloorMat, Matrix4x4.Identity);
        SetMeshTorch(false);
        Rlgl.EnableBackfaceCulling();
    }
}
