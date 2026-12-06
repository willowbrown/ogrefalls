using System.Numerics;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// Real 3D trees: smooth modelled oaks, pines, jungle giants and palms, built once into GPU meshes and drawn with a
/// random turn and size each, so a forest looks full from every side.
/// </summary>
partial class Game
{
    const int TreeVariants = 3;
    readonly List<Mesh> oakMeshes = new(), pineMeshes = new();
    Material treeMat;
    Shader fogMesh;
    int locMeshCam, locMeshFogColor, locMeshFogNear, locMeshFogFar, locTorchOn, locTorchRadius, locTorchFlicker;
    int locLightCount, locLightPos, locLightRadius, locLightStrength;

    /// <summary>Turns underground lighting on (player's torch plus nearby lights) or off for mesh drawing.</summary>
    void SetMeshTorch(bool on)
    {
        Raylib.SetShaderValue(fogMesh, locTorchOn, on ? 1f : 0f, ShaderUniformDataType.Float);
        if (!on) return;
        Raylib.SetShaderValue(fogMesh, locTorchRadius, 7f + SightBonus * 1.25f, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(fogMesh, locTorchFlicker, flicker, ShaderUniformDataType.Float);
        var near = lights.OrderBy(l => Vector3.DistanceSquared(l.Pos, camPos)).Take(8).ToArray();
        Raylib.SetShaderValue(fogMesh, locLightCount, near.Length, ShaderUniformDataType.Int);
        if (near.Length == 0) return;
        Raylib.SetShaderValueV(fogMesh, locLightPos, near.Select(l => l.Pos).ToArray(), ShaderUniformDataType.Vec3, near.Length);
        Raylib.SetShaderValueV(fogMesh, locLightRadius, near.Select(l => l.Radius).ToArray(), ShaderUniformDataType.Float, near.Length);
        Raylib.SetShaderValueV(fogMesh, locLightStrength, near.Select(l => l.Strength).ToArray(), ShaderUniformDataType.Float, near.Length);
    }

    // Like FogVs, but meshes are drawn with a model matrix, so fog needs the world position.
    const string FogMeshVs = @"#version 330
in vec3 vertexPosition;
in vec2 vertexTexCoord;
in vec4 vertexColor;
uniform mat4 mvp;
uniform mat4 matModel;
out vec2 fragTexCoord;
out vec4 fragColor;
out vec3 fragPos;
void main()
{
    fragTexCoord = vertexTexCoord;
    fragColor = vertexColor;
    fragPos = (matModel * vec4(vertexPosition, 1.0)).xyz;
    gl_Position = mvp * vec4(vertexPosition, 1.0);
}";

    unsafe void LoadTrees()
    {
        fogMesh = Raylib.LoadShaderFromMemory(FogMeshVs, FogFs);
        locMeshCam = Raylib.GetShaderLocation(fogMesh, "camPos");
        locMeshFogColor = Raylib.GetShaderLocation(fogMesh, "fogColor");
        locMeshFogNear = Raylib.GetShaderLocation(fogMesh, "fogNear");
        locMeshFogFar = Raylib.GetShaderLocation(fogMesh, "fogFar");
        locTorchOn = Raylib.GetShaderLocation(fogMesh, "torchOn");
        locTorchRadius = Raylib.GetShaderLocation(fogMesh, "torchRadius");
        locTorchFlicker = Raylib.GetShaderLocation(fogMesh, "torchFlicker");
        Raylib.SetShaderValue(fogMesh, locTorchOn, 0f, ShaderUniformDataType.Float);
        locLightCount = Raylib.GetShaderLocation(fogMesh, "lightCount");
        locLightPos = Raylib.GetShaderLocation(fogMesh, "lightPos");
        locLightRadius = Raylib.GetShaderLocation(fogMesh, "lightRadius");
        locLightStrength = Raylib.GetShaderLocation(fogMesh, "lightStrength");
        treeMat = Raylib.LoadMaterialDefault();
        treeMat.Shader = fogMesh;
        LoadSmooth3D();
        LoadPadMap();   // the player's saved controller buttons (GamePad.cs)
        for (int v = 0; v < TreeVariants; v++)
        {
            oakMeshes.Add(OakModel(v));
            pineMeshes.Add(PineModel(v, false));
            snowPineMeshes.Add(PineModel(v, true));
            jungleMeshes.Add(JungleGiantModel(v));
            palmMeshes.Add(PalmModel(v));
        }
        LoadProps3D();
        LoadSites3D();
        LoadInterior3D();
        LoadUnderground3D();
        LoadTerrain3D();
        LoadGround3D();
        LoadCharacterModels();   // people and creatures as 3D models (CharacterModels.cs)
    }

    void UnloadTrees()
    {
        foreach (var m in oakMeshes.Concat(pineMeshes).Concat(snowPineMeshes).Concat(jungleMeshes).Concat(palmMeshes)) Raylib.UnloadMesh(m);
        UnloadProps3D();
        UnloadSites3D();
        UnloadBuildings3D();
        UnloadInterior3D();
        UnloadWalls3D();
        UnloadUnderground3D();
        UnloadCaveRock();
        UnloadDungeonStone();
        UnloadTerrain3D();
        UnloadGround3D();
        UnloadFigures();
        UnloadCharacterModels();
        UnloadSmooth3D();
        Raylib.UnloadShader(fogMesh);
    }

    void SetMeshFog(Vector3 fogColor, float near, float far)
    {
        Raylib.SetShaderValue(fogMesh, locMeshCam, camPos, ShaderUniformDataType.Vec3);
        Raylib.SetShaderValue(fogMesh, locMeshFogColor, fogColor, ShaderUniformDataType.Vec3);
        Raylib.SetShaderValue(fogMesh, locMeshFogNear, near, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(fogMesh, locMeshFogFar, far, ShaderUniformDataType.Float);
    }

    readonly List<Mesh> snowPineMeshes = new();

    // ------------------------------------------------------------------ smooth, modelled trees (height 1, foot at the origin)

    static Color Shaded(Color c, float f) => C((int)(c.R * f), (int)(c.G * f), (int)(c.B * f));

    /// <summary>
    /// A broadleaf oak: a tapering trunk with flared roots, branches reaching up into a crown
    /// made of lumpy clumps of leaves, lighter where they face the sky.
    /// </summary>
    static Mesh OakModel(int seed)
    {
        var b = new SmoothBuilder();
        var rng = new Random(seed * 7 + 11);
        Color bark = C(104, 78, 52), barkDark = C(70, 52, 36);
        var top = new Vector3((rng.NextSingle() - 0.5f) * 0.06f, 0.5f, (rng.NextSingle() - 0.5f) * 0.06f);
        b.Tube(new(0, -0.02f, 0), top, 0.05f, 0.033f, 10, (ring, u) => ring == 0 ? barkDark : bark);
        for (int k = 0; k < 4; k++)
        {
            float a = k * MathF.PI / 2 + rng.NextSingle() * 0.6f;
            b.Tube(new(0, 0.07f, 0), new(MathF.Cos(a) * 0.1f, -0.01f, MathF.Sin(a) * 0.1f), 0.026f, 0.01f, 6, (_, _) => barkDark);
        }
        var crowns = new List<(Vector3 c, float r)> { (new(top.X, 0.73f, top.Z), 0.25f) };
        int around = 5 + seed % 2;
        for (int i = 0; i < around; i++)
        {
            float a = i * MathF.Tau / around + rng.NextSingle() * 0.5f, d = 0.17f + rng.NextSingle() * 0.06f;
            crowns.Add((new(top.X + MathF.Cos(a) * d, 0.58f + rng.NextSingle() * 0.22f, top.Z + MathF.Sin(a) * d), 0.15f + rng.NextSingle() * 0.06f));
        }
        foreach (var (c, _) in crowns.Skip(1))
            b.Tube(top - new Vector3(0, 0.08f, 0), Vector3.Lerp(top, c, 0.8f), 0.022f, 0.01f, 6, (_, _) => bark);
        Color dark = C(38, 84, 34), light = C(104, 162, 66);
        for (int i = 0; i < crowns.Count; i++)
        {
            var (c, r) = crowns[i];
            b.Blob(c, new(r, r * 0.82f, r), 0.5f, seed * 10 + i, (p, n) =>
            {
                float t = Math.Clamp(n.Y * 0.45f + 0.45f + (p.Y - 0.7f) * 0.8f, 0f, 1f);
                float spot = ValueNoise(p * 14f, 3200 + seed);
                return Shaded(Mix(dark, light, t), 0.85f + spot * 0.3f);
            });
        }
        return b.Upload();
    }

    /// <summary>
    /// A conifer: a straight trunk and tiers of drooping boughs, each a ragged-edged cone with a
    /// darker underside; the snowy kind carries snow on the tops of its boughs.
    /// </summary>
    static Mesh PineModel(int seed, bool snowy)
    {
        var b = new SmoothBuilder();
        var rng = new Random(seed * 13 + 5);
        b.Tube(new(0, -0.02f, 0), new(0, 0.4f, 0), 0.04f, 0.026f, 8, (ring, _) => ring == 0 ? C(70, 50, 36) : C(92, 66, 44));
        Color needle = C(34, 82, 48), needleLight = C(64, 124, 72), under = C(24, 58, 36), snow = C(232, 238, 248), snowShade = C(200, 212, 230);
        int tiers = 5;
        for (int i = 0; i < tiers; i++)
        {
            float y0 = 0.15f + i * 0.155f, h = 0.32f - i * 0.025f, R = 0.37f * (1f - i * 0.16f);
            int sides = 16;
            var apex = new Vector3((rng.NextSingle() - 0.5f) * 0.02f, y0 + h, (rng.NextSingle() - 0.5f) * 0.02f);
            float twist = rng.NextSingle();
            var ring = new Vector3[sides];
            for (int s = 0; s < sides; s++)
            {
                float a = (s + twist) * MathF.Tau / sides;
                bool tip = s % 2 == 0;
                float r = R * (tip ? 1f : 0.74f) * (0.92f + rng.NextSingle() * 0.16f);
                ring[s] = new Vector3(MathF.Cos(a) * r, y0 - (tip ? 0.035f : 0f), MathF.Sin(a) * r);
            }
            // Upper surface of the bough.
            int apexTop = b.Vert(apex, Vector3.UnitY, snowy ? snow : needleLight);
            int start = b.P.Count;
            for (int s = 0; s < sides; s++)
            {
                var outward = Vector3.Normalize(new Vector3(ring[s].X, 0, ring[s].Z));
                var n = Vector3.Normalize(outward * h + Vector3.UnitY * R);
                Color col = needle;
                // Snow lies in patches, leaving the odd green bough tip showing through.
                if (snowy && ValueNoise(ring[s] * 9f, 3300 + seed) > 0.55f) col = s % 3 == 0 ? snowShade : snow;
                b.Vert(ring[s], n, Shaded(col, 0.9f + rng.NextSingle() * 0.2f));
            }
            for (int s = 0; s < sides; s++) b.Triangle(start + s, apexTop, start + (s + 1) % sides);
            // Underside, so the tiers look solid from below.
            int under0 = b.Vert(new Vector3(apex.X, y0 + 0.05f, apex.Z), -Vector3.UnitY, under);
            int ustart = b.P.Count;
            for (int s = 0; s < sides; s++) b.Vert(ring[s], Vector3.Normalize(new Vector3(ring[s].X, -R, ring[s].Z)), under);
            for (int s = 0; s < sides; s++) b.Triangle(ustart + s, under0, ustart + (s + 1) % sides);
        }
        return b.Upload();
    }

    /// <summary>
    /// A jungle giant: a pale trunk on buttress roots, branches spreading into a broad, flat crown
    /// of leafy clumps (with the odd pink blossom), a lower tier, and vines hanging down.
    /// </summary>
    static Mesh JungleGiantModel(int seed)
    {
        var b = new SmoothBuilder();
        var rng = new Random(seed * 17 + 3);
        Color bark = C(150, 132, 100), barkDark = C(110, 96, 72), vine = C(52, 112, 44);
        var top = new Vector3(0, 0.74f, 0);
        b.Tube(new(0, -0.02f, 0), top, 0.05f, 0.032f, 10, (ring, _) => ring == 0 ? barkDark : bark);
        for (int k = 0; k < 4; k++)
        {
            float a = k * MathF.PI / 2 + rng.NextSingle() * 0.5f;
            b.Tube(new(0, 0.2f, 0), new(MathF.Cos(a) * 0.13f, -0.01f, MathF.Sin(a) * 0.13f), 0.03f, 0.012f, 6, (_, _) => barkDark);
        }
        var crowns = new List<(Vector3 c, Vector3 r)> { (new(0, 0.86f, 0), new(0.3f, 0.11f, 0.3f)) };
        for (int i = 0; i < 6; i++)
        {
            float a = i * MathF.Tau / 6 + rng.NextSingle() * 0.4f, d = 0.26f + rng.NextSingle() * 0.08f;
            crowns.Add((new(MathF.Cos(a) * d, 0.8f + rng.NextSingle() * 0.08f, MathF.Sin(a) * d), new(0.2f, 0.09f, 0.2f)));
        }
        for (int i = 0; i < 2; i++)
        {
            float a = rng.NextSingle() * MathF.Tau;
            crowns.Add((new(MathF.Cos(a) * 0.18f, 0.62f, MathF.Sin(a) * 0.18f), new(0.14f, 0.07f, 0.14f)));
        }
        foreach (var (c, _) in crowns.Skip(1))
            b.Tube(Vector3.Lerp(new Vector3(0, c.Y - 0.12f, 0), top, 0.5f), Vector3.Lerp(top, c, 0.85f), 0.02f, 0.01f, 6, (_, _) => bark);
        Color dark = C(28, 86, 38), light = C(70, 146, 56), bloom = C(232, 80, 130);
        for (int i = 0; i < crowns.Count; i++)
        {
            var (c, r) = crowns[i];
            b.Blob(c, r, 0.45f, seed * 20 + i, (p, n) =>
            {
                float spot = ValueNoise(p * 16f, 3400 + seed);
                if (spot > 0.84f && n.Y > 0) return bloom;
                return Shaded(Mix(dark, light, Math.Clamp(n.Y * 0.5f + 0.4f, 0f, 1f)), 0.85f + spot * 0.3f);
            });
        }
        for (int v = 0; v < 8; v++)
        {
            float a = rng.NextSingle() * MathF.Tau, d = 0.12f + rng.NextSingle() * 0.16f, len = 0.18f + rng.NextSingle() * 0.2f;
            var p = new Vector3(MathF.Cos(a) * d, 0.78f, MathF.Sin(a) * d);
            b.Tube(p, p - new Vector3(0.01f, len, 0), 0.007f, 0.004f, 5, (_, _) => vine);
        }
        return b.Upload();
    }

    /// <summary>A coconut palm: a ringed trunk curving as it rises, drooping folded fronds and a cluster of coconuts.</summary>
    static Mesh PalmModel(int seed)
    {
        var b = new SmoothBuilder();
        var rng = new Random(seed * 23 + 9);
        float lean = 0.16f + seed * 0.04f;
        Vector3 At(float t) => new(lean * t * t, t * 0.82f, 0);
        const int segs = 10;
        for (int i = 0; i < segs; i++)
        {
            float t0 = i / (float)segs, t1 = (i + 1) / (float)segs;
            b.Tube(At(t0), At(t1), 0.032f - t0 * 0.01f, 0.032f - t1 * 0.01f, 8, (ring, _) => ring == 0 ? C(112, 88, 60) : C(156, 128, 88));
        }
        var crown = At(1);
        b.Blob(crown, new(0.04f, 0.035f, 0.04f), 0.2f, seed, (_, _) => C(60, 104, 44), 1);
        for (int k = 0; k < 3; k++)
        {
            float a = k * MathF.Tau / 3 + 0.4f;
            b.Blob(crown + new Vector3(MathF.Cos(a) * 0.04f, -0.035f, MathF.Sin(a) * 0.04f), new(0.024f, 0.026f, 0.024f), 0.1f, seed + k, (_, _) => C(98, 70, 40), 1);
        }
        // Fronds: long tapering strips that arch out and droop, folded along the midrib.
        int fronds = 8;
        Color frondDark = C(40, 108, 40), frondLight = C(84, 156, 60);
        for (int f = 0; f < fronds; f++)
        {
            float a = f * MathF.Tau / fronds + rng.NextSingle() * 0.3f;
            var dir = new Vector3(MathF.Cos(a), 0, MathF.Sin(a));
            var side = new Vector3(-dir.Z, 0, dir.X);
            float len = 0.42f + rng.NextSingle() * 0.08f, lift = 0.06f + rng.NextSingle() * 0.04f;
            const int n = 9;
            int[] left = new int[n + 1], mid = new int[n + 1], right = new int[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n;
                var c = crown + dir * (t * len) + new Vector3(0, lift * t - t * t * 0.32f, 0);
                float w = 0.075f * MathF.Sin(MathF.PI * MathF.Min(1f, t * 1.1f + 0.05f));
                var up = Vector3.Normalize(new Vector3(0, 1, 0) - dir * (lift - 0.64f * t));
                Color col = Mix(frondDark, frondLight, 1f - t * 0.6f);
                mid[i] = b.Vert(c + up * w * 0.25f, up, col);
                left[i] = b.Vert(c - side * w, Vector3.Normalize(up - side * 0.4f), Shaded(col, 0.9f));
                right[i] = b.Vert(c + side * w, Vector3.Normalize(up + side * 0.4f), Shaded(col, 0.9f));
            }
            for (int i = 0; i < n; i++)
            {
                b.Triangle(left[i], mid[i], left[i + 1]); b.Triangle(mid[i], mid[i + 1], left[i + 1]);
                b.Triangle(mid[i], right[i], mid[i + 1]); b.Triangle(right[i], right[i + 1], mid[i + 1]);
            }
        }
        return b.Upload();
    }

    static float TreeNoise(int x, int y, int z, int seed) => Hashing.Rand01(x * 31 + z * 7 + seed * 1013, y, seed + 77);

    static Color Mix(Color a, Color b, float t) =>
        C((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    static Color Vary(Color c, float n) { float f = 0.88f + n * 0.24f; return C((int)(c.R * f), (int)(c.G * f), (int)(c.B * f)); }

    /// <summary>Turns a voxel grid into one mesh, keeping only the faces that can be seen.</summary>
    static unsafe Mesh BuildMesh(Color?[,,] g)
    {
        int W = g.GetLength(0), H = g.GetLength(1), D = g.GetLength(2);
        bool Solid(int x, int y, int z) => x >= 0 && y >= 0 && z >= 0 && x < W && y < H && z < D && g[x, y, z] != null;

        var verts = new List<Vector3>();
        var cols = new List<Color>();
        // Each face: normal, light, and its four corners as offsets from the voxel's min corner.
        var faces = new (int nx, int ny, int nz, float light, Vector3[] c)[]
        {
            (0, 1, 0, 1.08f, new Vector3[] { new(0, 1, 0), new(0, 1, 1), new(1, 1, 1), new(1, 1, 0) }),
            (0, -1, 0, 0.5f, new Vector3[] { new(0, 0, 0), new(1, 0, 0), new(1, 0, 1), new(0, 0, 1) }),
            (1, 0, 0, 0.82f, new Vector3[] { new(1, 0, 0), new(1, 1, 0), new(1, 1, 1), new(1, 0, 1) }),
            (-1, 0, 0, 0.7f, new Vector3[] { new(0, 0, 0), new(0, 0, 1), new(0, 1, 1), new(0, 1, 0) }),
            (0, 0, 1, 0.92f, new Vector3[] { new(0, 0, 1), new(1, 0, 1), new(1, 1, 1), new(0, 1, 1) }),
            (0, 0, -1, 0.64f, new Vector3[] { new(0, 0, 0), new(0, 1, 0), new(1, 1, 0), new(1, 0, 0) }),
        };
        for (int y = 0; y < H; y++)
            for (int z = 0; z < D; z++)
                for (int x = 0; x < W; x++)
                {
                    if (g[x, y, z] is not Color col) continue;
                    // Crude ambient occlusion: the lower and more buried a voxel, the darker.
                    int cover = 0;
                    for (int k = 1; k <= 4; k++) if (Solid(x, y + k, z)) cover++;
                    float ao = 1f - cover * 0.07f;
                    foreach (var f in faces)
                    {
                        if (Solid(x + f.nx, y + f.ny, z + f.nz)) continue;
                        float l = f.light * ao;
                        var fc = C((int)(col.R * l), (int)(col.G * l), (int)(col.B * l));
                        foreach (var corner in f.c)
                        {
                            verts.Add(new Vector3(x - W / 2f, y, z - D / 2f) + corner);
                            cols.Add(fc);
                        }
                    }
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

    /// <summary>Draws one tree with its foot at (x, 0, z), <paramref name="size"/> tall.</summary>
    unsafe void DrawTree(bool oak, int variant, float x, float z, float size, float turn, bool snowy = false)
    {
        var lit = Shade(new Vector3(x, size / 2, z), 1f);
        // Keep the canopy inside its own tile (about 0.45 out from the trunk) so the camera never ends up inside a tree.
        float s = size, sw = MathF.Min(s, 0.45f / (oak ? 0.44f : 0.38f));
        var m = Raymath.MatrixMultiply(Raymath.MatrixMultiply(Raymath.MatrixScale(sw, s, sw), Raymath.MatrixRotateY(turn)), Raymath.MatrixTranslate(x, 0, z));
        DrawLit((snowy ? snowPineMeshes : oak ? oakMeshes : pineMeshes)[variant % TreeVariants], m, lit);
    }

    readonly List<Mesh> jungleMeshes = new(), palmMeshes = new();

    unsafe void DrawJungleTree(bool palm, int variant, float x, float z, float size, float turn)
    {
        var m = Raymath.MatrixMultiply(Raymath.MatrixMultiply(Raymath.MatrixScale(size, size, size), Raymath.MatrixRotateY(turn)), Raymath.MatrixTranslate(x, 0, z));
        DrawLit((palm ? palmMeshes : jungleMeshes)[variant % TreeVariants], m, Shade(new Vector3(x, size / 2, z), 1f));
    }

    /// <summary>Forest trees on the world map and the trees planted in towns.</summary>
    void DrawTrees()
    {
        int R = ViewRadius;
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableBackfaceCulling();
        SetLitLight(Vector3.Normalize(new Vector3(-0.35f, 0.85f, 0.4f)), 0.5f);
        if (map == world)
            for (int z = pz - R; z <= pz + R; z++)
                for (int x = px - R; x <= px + R; x++)
                {
                    var wt = world.Get(x, z);
                    if (wt is not (Tile.Forest or Tile.Jungle)) continue;
                    // Leave a clearing where the player is standing, and where the camera behind them is.
                    if ((x == px && z == pz) || (x == (int)MathF.Round(camPos.X) && z == (int)MathF.Round(camPos.Z))) continue;
                    if (wt == Tile.Jungle)
                    {
                        // Jungle giants with crowns that meet overhead; palms near the sand.
                        bool nearSand = false;
                        for (int dz = -2; dz <= 2 && !nearSand; dz++)
                            for (int dx = -2; dx <= 2; dx++)
                                if (world.Get(x + dx, z + dz) is Tile.Sand or Tile.Ocean) { nearSand = true; break; }
                        bool palm = nearSand ? Hashing.Rand01(x, z, 41) < 0.75f : Hashing.Rand01(x, z, 41) < 0.15f;
                        float jx = x + (Hashing.Rand01(x, z, 10) - 0.5f) * 0.12f, jz = z + (Hashing.Rand01(x, z, 20) - 0.5f) * 0.12f;
                        DrawJungleTree(palm, (int)(Hashing.Rand01(x, z, 50) * TreeVariants), jx, jz,
                            (palm ? 1.5f : 1.7f) + Hashing.Rand01(x, z, 30) * 0.5f, Hashing.Rand01(x, z, 60) * MathF.Tau);
                        continue;
                    }
                    float ox = (Hashing.Rand01(x, z, 10) - 0.5f) * 0.12f, oz = (Hashing.Rand01(x, z, 20) - 0.5f) * 0.12f;
                    float size = 1.3f + Hashing.Rand01(x, z, 30) * 0.6f;
                    int variant = (int)(Hashing.Rand01(x, z, 50) * TreeVariants);
                    // Forests in the frozen north are all pines, laden with snow.
                    bool snowy = false;
                    for (int dz = -2; dz <= 2 && !snowy; dz++)
                        for (int dx = -2; dx <= 2; dx++)
                            if (world.Get(x + dx, z + dz) is Tile.Snow or Tile.Tundra) { snowy = true; break; }
                    DrawTree(!snowy && Hashing.Rand01(x, z, 40) < 0.5f, variant, x + ox, z + oz, size, Hashing.Rand01(x, z, 60) * MathF.Tau, snowy);
                }
        foreach (var p in map.Props)
            if (p.Sprite is "oak" or "pine" && MathF.Abs(p.X - px) <= R && MathF.Abs(p.Z - pz) <= R)
                DrawTree(p.Sprite == "oak", (int)(Hashing.Rand01((int)p.X, (int)p.Z, 51) * TreeVariants), p.X, p.Z, p.Size, Hashing.Rand01((int)p.X, (int)p.Z, 61) * MathF.Tau);
        Rlgl.EnableBackfaceCulling();
    }
}
