using System.Numerics;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// Real 3D detail on the town buildings: the timber frame stands out from the plaster, windows have
/// frames, sills, shutters and flower boxes, doors get a frame and a stone step, the walls sit on a
/// stone plinth, and roofs get a ridge beam, fascia boards and a chimney. Each building is built once
/// into a mesh and cached.
/// </summary>
partial class Game
{
    readonly Dictionary<Building, Mesh> buildingMeshes = new(ReferenceEqualityComparer.Instance);

    void UnloadBuildings3D()
    {
        foreach (var m in buildingMeshes.Values) Raylib.UnloadMesh(m);
        buildingMeshes.Clear();
    }

    readonly record struct ColBox(Vector3 Min, Vector3 Max, Color Col);

    static Mesh MeshFromBoxes(List<ColBox> boxes)
    {
        var verts = new List<Vector3>();
        var cols = new List<Color>();
        foreach (var b in boxes)
        {
            Vector3 a = b.Min, c = b.Max;
            void Face(float l, Vector3 p, Vector3 q, Vector3 r, Vector3 s)
            {
                var fc = C((int)(b.Col.R * l), (int)(b.Col.G * l), (int)(b.Col.B * l));
                verts.Add(p); verts.Add(q); verts.Add(r); verts.Add(s);
                for (int i = 0; i < 4; i++) cols.Add(fc);
            }
            Face(1.08f, new(a.X, c.Y, a.Z), new(a.X, c.Y, c.Z), new(c.X, c.Y, c.Z), new(c.X, c.Y, a.Z)); // top
            Face(0.5f, new(a.X, a.Y, a.Z), new(c.X, a.Y, a.Z), new(c.X, a.Y, c.Z), new(a.X, a.Y, c.Z));  // bottom
            Face(0.82f, new(c.X, a.Y, a.Z), new(c.X, c.Y, a.Z), new(c.X, c.Y, c.Z), new(c.X, a.Y, c.Z)); // +x
            Face(0.7f, new(a.X, a.Y, a.Z), new(a.X, a.Y, c.Z), new(a.X, c.Y, c.Z), new(a.X, c.Y, a.Z));  // -x
            Face(0.95f, new(a.X, a.Y, c.Z), new(c.X, a.Y, c.Z), new(c.X, c.Y, c.Z), new(a.X, c.Y, c.Z)); // +z
            Face(0.66f, new(a.X, a.Y, a.Z), new(a.X, c.Y, a.Z), new(c.X, c.Y, a.Z), new(c.X, a.Y, a.Z)); // -z
        }
        int quads = verts.Count / 4;
        var mesh = new Mesh(verts.Count, quads * 2);
        mesh.AllocVertices();
        mesh.AllocTexCoords();
        mesh.AllocColors();
        mesh.AllocIndices();
        var vs = mesh.VerticesAs<Vector3>();
        var cs = mesh.ColorsAs<Color>();
        for (int i = 0; i < verts.Count; i++) { vs[i] = verts[i]; cs[i] = cols[i]; }
        var ix = mesh.IndicesAs<ushort>();
        for (int q = 0; q < quads; q++)
        {
            int b = q * 4;
            ix[q * 6 + 0] = (ushort)b; ix[q * 6 + 1] = (ushort)(b + 1); ix[q * 6 + 2] = (ushort)(b + 2);
            ix[q * 6 + 3] = (ushort)b; ix[q * 6 + 4] = (ushort)(b + 2); ix[q * 6 + 5] = (ushort)(b + 3);
        }
        Raylib.UploadMesh(ref mesh, false);
        return mesh;
    }

    static List<ColBox> BuildingBoxes(Building b)
    {
        var boxes = new List<ColBox>();
        float x0 = b.X - 0.5f, x1 = b.X + b.W - 0.5f, z0 = b.Z - 0.5f, z1 = b.Z + b.H - 0.5f;
        Color timber = C(92, 60, 36), timberLight = C(120, 82, 50), stone = C(128, 122, 114), stoneDark = C(96, 90, 84);
        Color glass = C(48, 64, 92), glassLight = C(110, 140, 175);
        Color[] shutterColours = { C(60, 110, 70), C(60, 85, 135), C(140, 50, 45), C(110, 85, 50) };
        Color shutter = shutterColours[b.Index % shutterColours.Length];
        Color[] flowers = { C(220, 50, 60), C(240, 200, 60), C(230, 120, 190), C(240, 240, 240) };
        int seed = b.X * 31 + b.Z * 17;

        // The four walls: start corner, along-wall direction, outward normal and length in tiles.
        var sides = new (Vector2 start, Vector2 u, Vector2 n, int len, bool front)[]
        {
            (new(x0, z1), new(1, 0), new(0, 1), b.W, true),
            (new(x0, z0), new(1, 0), new(0, -1), b.W, false),
            (new(x0, z0), new(0, 1), new(-1, 0), b.H, false),
            (new(x1, z0), new(0, 1), new(1, 0), b.H, false),
        };
        for (int si = 0; si < sides.Length; si++)
        {
            var (start, u, n, len, front) = sides[si];
            // A box in wall coordinates: s along the wall, y up, d out from the plaster.
            void W(float s0, float s1, float y0, float y1, float d0, float d1, Color c)
            {
                var p = start + u * s0 + n * d0;
                var q = start + u * s1 + n * d1;
                boxes.Add(new(new(MathF.Min(p.X, q.X), y0, MathF.Min(p.Y, q.Y)), new(MathF.Max(p.X, q.X), y1, MathF.Max(p.Y, q.Y)), c));
            }
            int doorTile = front ? b.DoorX - b.X : -1;

            W(-0.07f, len + 0.07f, 0f, 0.09f, 0f, 0.06f, stone);               // plinth
            W(-0.07f, len + 0.07f, 0.9f, 1.0f, 0f, 0.065f, timber);            // wall plate
            for (int i = 0; i <= len; i++)                                       // posts at every tile joint
            {
                bool corner = i == 0 || i == len;
                W(i - (corner ? 0.07f : 0.09f), i + (corner ? 0.07f : 0.09f), 0.09f, 0.9f, 0f, corner ? 0.07f : 0.05f, timber);
            }
            for (int i = 0; i < len; i++)
            {
                float c = i + 0.5f;
                if (i == doorTile)
                {
                    // Door: a frame, a lintel and a stone step.
                    W(c - 0.3f, c - 0.24f, 0.05f, 0.78f, 0f, 0.06f, timberLight);
                    W(c + 0.24f, c + 0.3f, 0.05f, 0.78f, 0f, 0.06f, timberLight);
                    W(c - 0.32f, c + 0.32f, 0.74f, 0.79f, 0f, 0.045f, timberLight);
                    W(c - 0.34f, c + 0.34f, 0f, 0.05f, 0f, 0.2f, stoneDark);
                    continue;
                }
                W(i, i + 1, 0.47f, 0.53f, 0f, 0.04f, timber);                    // middle rail
                bool window = (i + si + seed) % 2 == 0 || len <= 2;
                if (!window)
                {
                    W(c - 0.03f, c + 0.03f, 0.09f, 0.9f, 0f, 0.035f, timber);   // a plain middle post
                    continue;
                }
                W(c - 0.03f, c + 0.03f, 0.09f, 0.47f, 0f, 0.035f, timber);      // post below the window
                // Window: glass with a highlight, frame and mullions, sill, shutters.
                W(c - 0.15f, c + 0.15f, 0.58f, 0.83f, 0f, 0.012f, glass);
                W(c - 0.13f, c - 0.05f, 0.74f, 0.81f, 0f, 0.016f, glassLight);
                W(c - 0.18f, c + 0.18f, 0.83f, 0.86f, 0f, 0.04f, timber);
                W(c - 0.18f, c - 0.15f, 0.58f, 0.83f, 0f, 0.04f, timber);
                W(c + 0.15f, c + 0.18f, 0.58f, 0.83f, 0f, 0.04f, timber);
                W(c - 0.012f, c + 0.012f, 0.58f, 0.83f, 0f, 0.028f, timber);
                W(c - 0.15f, c + 0.15f, 0.7f, 0.715f, 0f, 0.028f, timber);
                W(c - 0.21f, c + 0.21f, 0.55f, 0.58f, 0f, 0.08f, timberLight);
                W(c - 0.33f, c - 0.185f, 0.59f, 0.83f, 0f, 0.025f, shutter);
                W(c + 0.185f, c + 0.33f, 0.59f, 0.83f, 0f, 0.025f, shutter);
                if (b.Kind == BuildingKind.House || b.Kind == BuildingKind.Inn)
                {
                    // A flower box under the sill.
                    W(c - 0.17f, c + 0.17f, 0.5f, 0.55f, 0.03f, 0.11f, timberLight);
                    for (int f = 0; f < 5; f++)
                    {
                        float fs = c - 0.14f + f * 0.07f;
                        W(fs - 0.02f, fs + 0.02f, 0.55f, 0.58f, 0.05f, 0.09f, C(70, 130, 55));
                        W(fs - 0.02f, fs + 0.02f, 0.58f, 0.61f, 0.055f, 0.085f, flowers[(f + i + seed) % flowers.Length]);
                    }
                }
            }
        }

        // Roof trim: fascia boards along the eaves, a ridge beam and a chimney, matching Roof().
        const float o = 0.12f, eave = 1f, top = 1.65f;
        float rx0 = x0 - o, rx1 = x1 + o, rz0 = z0 - o, rz1 = z1 + o;
        Color slate = C(70, 28, 22), brick = C(150, 80, 60), cap = C(80, 76, 72);
        if (b.W >= b.H)
        {
            float zm = (rz0 + rz1) / 2;
            boxes.Add(new(new(rx0 - 0.02f, eave - 0.07f, rz0 - 0.03f), new(rx1 + 0.02f, eave + 0.01f, rz0 + 0.03f), timber));
            boxes.Add(new(new(rx0 - 0.02f, eave - 0.07f, rz1 - 0.03f), new(rx1 + 0.02f, eave + 0.01f, rz1 + 0.03f), timber));
            boxes.Add(new(new(rx0 - 0.04f, top - 0.03f, zm - 0.06f), new(rx1 + 0.04f, top + 0.06f, zm + 0.06f), slate));
            float cx = rx0 + (rx1 - rx0) * (0.22f + 0.56f * Hashing.Rand01(b.X, b.Z, 1200)), cz = zm + (rz0 - zm) * 0.4f;
            boxes.Add(new(new(cx - 0.12f, eave, cz - 0.12f), new(cx + 0.12f, top + 0.3f, cz + 0.12f), brick));
            boxes.Add(new(new(cx - 0.15f, top + 0.3f, cz - 0.15f), new(cx + 0.15f, top + 0.36f, cz + 0.15f), cap));
        }
        else
        {
            float xm = (rx0 + rx1) / 2;
            boxes.Add(new(new(rx0 - 0.03f, eave - 0.07f, rz0 - 0.02f), new(rx0 + 0.03f, eave + 0.01f, rz1 + 0.02f), timber));
            boxes.Add(new(new(rx1 - 0.03f, eave - 0.07f, rz0 - 0.02f), new(rx1 + 0.03f, eave + 0.01f, rz1 + 0.02f), timber));
            boxes.Add(new(new(xm - 0.06f, top - 0.03f, rz0 - 0.04f), new(xm + 0.06f, top + 0.06f, rz1 + 0.04f), slate));
            float cz = rz0 + (rz1 - rz0) * (0.22f + 0.56f * Hashing.Rand01(b.X, b.Z, 1200)), cx = xm + (rx1 - xm) * 0.4f;
            boxes.Add(new(new(cx - 0.12f, eave, cz - 0.12f), new(cx + 0.12f, top + 0.3f, cz + 0.12f), brick));
            boxes.Add(new(new(cx - 0.15f, top + 0.3f, cz - 0.15f), new(cx + 0.15f, top + 0.36f, cz + 0.15f), cap));
        }
        return boxes;
    }

    unsafe void DrawBuildings3D()
    {
        if (map.Style != MapStyle.Outdoor || map.Buildings.Count == 0) return;
        int R = ViewRadius;
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableBackfaceCulling();
        foreach (var b in map.Buildings)
        {
            if (Math.Abs(b.X - px) >= R + 6 || Math.Abs(b.Z - pz) >= R + 6) continue;
            if (!buildingMeshes.TryGetValue(b, out var mesh)) buildingMeshes[b] = mesh = MeshFromBoxes(BuildingBoxes(b));
            treeMat.Maps[(int)MaterialMapIndex.Albedo].Color = Shade(new Vector3(b.X + b.W / 2f, 0.6f, b.Z + b.H / 2f), 1f);
            Raylib.DrawMesh(mesh, treeMat, Matrix4x4.Identity);
        }
        Rlgl.EnableBackfaceCulling();
    }
}
