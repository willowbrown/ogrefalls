using System.Numerics;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// The town palisade as real logs: rounded stakes of varied height with sharpened tips, lashed with
/// two rails, plus a gatehouse of tall posts, a crossbeam, a little roof and two torches.
/// Built once per town into a few meshes.
/// </summary>
partial class Game
{
    readonly Dictionary<GameMap, List<Mesh>> wallMeshes = new(ReferenceEqualityComparer.Instance);

    void UnloadWalls3D()
    {
        foreach (var list in wallMeshes.Values) foreach (var m in list) Raylib.UnloadMesh(m);
        wallMeshes.Clear();
    }

    /// <summary>Splits a long box list into meshes small enough for 16-bit indices.</summary>
    static List<Mesh> MeshesFromBoxes(List<ColBox> boxes)
    {
        var meshes = new List<Mesh>();
        const int perMesh = 2500; // 24 vertices a box, well under 65,536
        for (int i = 0; i < boxes.Count; i += perMesh)
            meshes.Add(MeshFromBoxes(boxes.GetRange(i, Math.Min(perMesh, boxes.Count - i))));
        return meshes;
    }

    static List<ColBox> PalisadeBoxes(GameMap m)
    {
        var l = new List<ColBox>();
        Color rail = C(60, 42, 26), tipWood = C(170, 130, 85);
        Color[] logs = { C(120, 84, 50), C(108, 74, 44), C(132, 92, 56), C(98, 68, 40) };

        // Box from two corners given in face coordinates: s along the wall, d out from it towards the open tile.
        void F(Vector2 c, Vector2 t, Vector2 n, float s0, float s1, float y0, float y1, float d0, float d1, Color col)
        {
            var a = c + t * s0 + n * d0;
            var b = c + t * s1 + n * d1;
            l.Add(new(new(MathF.Min(a.X, b.X), y0, MathF.Min(a.Y, b.Y)), new(MathF.Max(a.X, b.X), y1, MathF.Max(a.Y, b.Y)), col));
        }

        for (int z = 0; z < m.H; z++)
            for (int x = 0; x < m.W; x++)
            {
                if (Tiles.IsBlock(m.T[x, z])) continue;
                for (int d = 0; d < 4; d++)
                {
                    if (m.Get(x + Dirs.DX[d], z + Dirs.DZ[d]) != Tile.TownWall) continue;
                    var c = new Vector2(x + Dirs.DX[d] * 0.5f, z + Dirs.DZ[d] * 0.5f);
                    var t = new Vector2(-Dirs.DZ[d], Dirs.DX[d]);
                    var n = new Vector2(-Dirs.DX[d], -Dirs.DZ[d]);
                    // Five stakes per tile. Each is a fat core with slimmer edges so it reads as round.
                    int wx = x + Dirs.DX[d], wz = z + Dirs.DZ[d];
                    for (int k = 0; k < 5; k++)
                    {
                        float s0 = -0.5f + k * 0.2f, mid = s0 + 0.1f;
                        int h = wx * 7 + wz * 13 + k * 3 + d * 5;
                        var col = logs[(h & 0x7fff) % logs.Length];
                        float top = 1.04f + Hashing.Rand01(wx * 5 + k, wz, 1300 + d) * 0.12f;
                        F(c, t, n, mid - 0.07f, mid + 0.07f, 0f, top, 0f, 0.1f, col);
                        F(c, t, n, mid - 0.095f, mid + 0.095f, 0f, top - 0.02f, 0f, 0.07f, col);
                        // Sharpened tip: three shrinking steps with pale cut wood at the point.
                        F(c, t, n, mid - 0.06f, mid + 0.06f, top, top + 0.05f, 0.01f, 0.09f, col);
                        F(c, t, n, mid - 0.04f, mid + 0.04f, top + 0.05f, top + 0.1f, 0.025f, 0.075f, tipWood);
                        F(c, t, n, mid - 0.018f, mid + 0.018f, top + 0.1f, top + 0.15f, 0.04f, 0.06f, tipWood);
                    }
                    // Two lashing rails across the stakes.
                    F(c, t, n, -0.5f, 0.5f, 0.3f, 0.36f, 0.09f, 0.12f, rail);
                    F(c, t, n, -0.5f, 0.5f, 0.74f, 0.8f, 0.09f, 0.12f, rail);
                }
            }

        // The gatehouse over each gate.
        Color post = C(84, 56, 32), beam = C(100, 66, 38), roof = C(150, 58, 42), iron = C(55, 55, 60);
        for (int z = 0; z < m.H; z++)
            for (int x = 0; x < m.W; x++)
            {
                if (m.T[x, z] != Tile.TownGate) continue;
                bool alongX = m.Get(x - 1, z) == Tile.TownWall || m.Get(x + 1, z) == Tile.TownWall;
                var c = new Vector2(x, z);
                var t = alongX ? new Vector2(1, 0) : new Vector2(0, 1);
                var n = alongX ? new Vector2(0, 1) : new Vector2(1, 0);
                foreach (float side in new[] { -1f, 1f })
                {
                    F(c, t, n, side * 0.5f - 0.13f, side * 0.5f + 0.13f, 0f, 1.5f, -0.16f, 0.16f, post);
                    // A torch on the inside of the wall either side of the gateway.
                    float ts = side * 0.78f;
                    F(c, t, n, ts - 0.02f, ts + 0.02f, 0.62f, 0.66f, -0.58f, -0.76f, iron);
                    F(c, t, n, ts - 0.025f, ts + 0.025f, 0.58f, 0.78f, -0.72f, -0.78f, C(110, 70, 40));
                    F(c, t, n, ts - 0.035f, ts + 0.035f, 0.78f, 0.88f, -0.71f, -0.79f, C(255, 190, 70));
                    F(c, t, n, ts - 0.018f, ts + 0.018f, 0.88f, 0.93f, -0.735f, -0.765f, C(255, 240, 170));
                }
                F(c, t, n, -0.68f, 0.68f, 1.3f, 1.42f, -0.12f, 0.12f, beam);
                for (int k = 0; k < 4; k++)
                {
                    float w = 0.3f - k * 0.075f;
                    F(c, t, n, -0.74f, 0.74f, 1.42f + k * 0.06f, 1.48f + k * 0.06f, -w, w, roof);
                }
                // A pair of heavy gate doors swung open against the inside of the wall.
                foreach (float side in new[] { -1f, 1f })
                    F(c, t, n, side * 0.36f - 0.02f, side * 0.36f + 0.02f, 0.02f, 1.08f, -0.2f, -0.68f, post);
            }
        return l;
    }

    unsafe void DrawTownWalls3D()
    {
        if (map.Style != MapStyle.Outdoor || map == world || map.Edge != Tile.TownWall) return;
        if (!wallMeshes.TryGetValue(map, out var meshes)) wallMeshes[map] = meshes = MeshesFromBoxes(PalisadeBoxes(map));
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableBackfaceCulling();
        treeMat.Maps[(int)MaterialMapIndex.Albedo].Color = Shade(new Vector3(px, 0.5f, pz), 1f);
        foreach (var mesh in meshes) Raylib.DrawMesh(mesh, treeMat, Matrix4x4.Identity);
        Rlgl.EnableBackfaceCulling();
    }
}
