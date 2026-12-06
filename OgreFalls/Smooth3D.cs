using System.Numerics;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// Smooth, rounded 3D: a lit shader that shades by surface normals (so curves look curved),
/// a builder for indexed meshes with normals, a few shape primitives (tapered cylinders,
/// lumpy blobs, folded strips), and Surface Nets, which turns a density field into a smooth
/// surface. Used for people, creatures and trees in place of blocky voxels.
/// </summary>
partial class Game
{
    Shader litShader;
    Material litMat;
    int lCam, lFogColor, lFogNear, lFogFar, lLightDir, lAmbient;

    const string LitVs = @"#version 330
in vec3 vertexPosition;
in vec2 vertexTexCoord;
in vec3 vertexNormal;
in vec4 vertexColor;
uniform mat4 mvp;
uniform mat4 matModel;
uniform mat4 matNormal;
out vec2 fragTexCoord;
out vec4 fragColor;
out vec3 fragPos;
out vec3 fragNormal;
void main()
{
    fragTexCoord = vertexTexCoord;
    fragColor = vertexColor;
    fragPos = (matModel * vec4(vertexPosition, 1.0)).xyz;
    fragNormal = normalize((matNormal * vec4(vertexNormal, 0.0)).xyz);
    gl_Position = mvp * vec4(vertexPosition, 1.0);
}";

    const string LitFs = @"#version 330
in vec2 fragTexCoord;
in vec4 fragColor;
in vec3 fragPos;
in vec3 fragNormal;
uniform sampler2D texture0;
uniform vec4 colDiffuse;
uniform vec3 camPos;
uniform vec3 fogColor;
uniform float fogNear;
uniform float fogFar;
uniform vec3 lightDir;
uniform float ambient;
out vec4 finalColor;
void main()
{
    vec4 c = texture(texture0, fragTexCoord) * fragColor * colDiffuse;
    if (c.a < 0.5) discard;
    vec3 n = normalize(fragNormal);
    // Soft, wrapped lighting: lit side bright, shadow side falls off gently rather than going black.
    float d = dot(n, lightDir) * 0.5 + 0.5;
    float l = ambient + (1.25 - ambient) * d * d;
    c.rgb *= l;
    float f = clamp((distance(fragPos, camPos) - fogNear) / (fogFar - fogNear), 0.0, 1.0);
    finalColor = vec4(mix(c.rgb, fogColor, f), 1.0);
}";

    void LoadSmooth3D()
    {
        litShader = Raylib.LoadShaderFromMemory(LitVs, LitFs);
        int L(string n) => Raylib.GetShaderLocation(litShader, n);
        lCam = L("camPos"); lFogColor = L("fogColor"); lFogNear = L("fogNear"); lFogFar = L("fogFar"); lLightDir = L("lightDir"); lAmbient = L("ambient");
        litMat = Raylib.LoadMaterialDefault();
        litMat.Shader = litShader;
        SetLitLight(Vector3.Normalize(new Vector3(-0.35f, 0.85f, 0.4f)), 0.45f);
    }

    void UnloadSmooth3D() => Raylib.UnloadShader(litShader);

    void SetLitFog(Vector3 fogColor, float near, float far)
    {
        Raylib.SetShaderValue(litShader, lCam, camPos, ShaderUniformDataType.Vec3);
        Raylib.SetShaderValue(litShader, lFogColor, fogColor, ShaderUniformDataType.Vec3);
        Raylib.SetShaderValue(litShader, lFogNear, near, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(litShader, lFogFar, far, ShaderUniformDataType.Float);
    }

    void SetLitLight(Vector3 dir, float ambient)
    {
        Raylib.SetShaderValue(litShader, lLightDir, dir, ShaderUniformDataType.Vec3);
        Raylib.SetShaderValue(litShader, lAmbient, ambient, ShaderUniformDataType.Float);
    }

    unsafe void DrawLit(Mesh mesh, Matrix4x4 transform, Color tint)
    {
        litMat.Maps[(int)MaterialMapIndex.Albedo].Color = tint;
        Raylib.DrawMesh(mesh, litMat, transform);
    }

    /// <summary>Indexed triangles with smooth normals and per-vertex colour.</summary>
    internal sealed class SmoothBuilder
    {
        public readonly List<Vector3> P = new(), N = new();
        public readonly List<Color> Col = new();
        public readonly List<int> Tri = new();

        public int Vert(Vector3 p, Vector3 n, Color c) { P.Add(p); N.Add(n); Col.Add(c); return P.Count - 1; }
        public void Triangle(int a, int b, int c) { Tri.Add(a); Tri.Add(b); Tri.Add(c); }

        public unsafe Mesh Upload()
        {
            if (P.Count == 0) return default;
            if (P.Count > 65535) throw new InvalidOperationException($"mesh too big: {P.Count} vertices");
            var mesh = new Mesh(P.Count, Tri.Count / 3);
            mesh.AllocVertices(); mesh.AllocNormals(); mesh.AllocColors(); mesh.AllocTexCoords(); mesh.AllocIndices();
            var vs = mesh.VerticesAs<Vector3>(); var ns = mesh.NormalsAs<Vector3>(); var cs = mesh.ColorsAs<Color>(); var ix = mesh.IndicesAs<ushort>();
            for (int i = 0; i < P.Count; i++) { vs[i] = P[i]; ns[i] = N[i]; cs[i] = Col[i]; }
            for (int i = 0; i < Tri.Count; i++) ix[i] = (ushort)Tri[i];
            Raylib.UploadMesh(ref mesh, false);
            return mesh;
        }

        /// <summary>A tapered tube from a to b with smooth sides and a closed top.</summary>
        public void Tube(Vector3 a, Vector3 b, float ra, float rb, int sides, Func<float, float, Color> colour)
        {
            var axis = Vector3.Normalize(b - a);
            var side = Vector3.Normalize(Vector3.Cross(axis, MathF.Abs(axis.Y) < 0.95f ? Vector3.UnitY : Vector3.UnitX));
            var up = Vector3.Cross(side, axis);
            int start = P.Count;
            for (int ring = 0; ring <= 1; ring++)
            {
                var c = ring == 0 ? a : b; float r = ring == 0 ? ra : rb;
                for (int s = 0; s <= sides; s++)
                {
                    float ang = s * MathF.Tau / sides;
                    var dir = side * MathF.Cos(ang) + up * MathF.Sin(ang);
                    Vert(c + dir * r, Vector3.Normalize(dir + axis * (ra - rb) / Math.Max(0.001f, Vector3.Distance(a, b))), colour(ring, s / (float)sides));
                }
            }
            for (int s = 0; s < sides; s++)
            {
                int i0 = start + s, i1 = i0 + 1, j0 = start + sides + 1 + s, j1 = j0 + 1;
                Triangle(i0, j0, i1); Triangle(i1, j0, j1);
            }
            if (rb > 0.0001f)
            {
                int cap = Vert(b, axis, colour(1, 0));
                for (int s = 0; s < sides; s++) Triangle(start + sides + 1 + s, cap, start + sides + 2 + s);
            }
        }

        /// <summary>
        /// A rounded lump (a subdivided icosahedron) with its radius roughened by noise, coloured
        /// by a function of the outward normal: good for clumps of leaves, rocks and fruit.
        /// </summary>
        public void Blob(Vector3 centre, Vector3 radii, float lumpiness, int seed, Func<Vector3, Vector3, Color> colour, int detail = 2, float square = 0f)
        {
            var (verts, tris) = Ico(detail);
            int start = P.Count;
            var pos = new Vector3[verts.Count];
            // Squareness pushes the sphere out towards a rounded box (a superellipsoid), for blocky stone.
            float k = 2f + square * 6f;
            for (int i = 0; i < verts.Count; i++)
            {
                var d = verts[i];
                if (square > 0f) d /= MathF.Pow(MathF.Pow(MathF.Abs(d.X), k) + MathF.Pow(MathF.Abs(d.Y), k) + MathF.Pow(MathF.Abs(d.Z), k), 1f / k);
                float bump = 1f + (ValueNoise(d * 2.2f + new Vector3(seed * 3.1f, seed * 1.7f, 0), 3100) - 0.5f) * lumpiness
                                + (ValueNoise(d * 5f + new Vector3(0, seed, seed * 2f), 3101) - 0.5f) * lumpiness * 0.4f;
                pos[i] = centre + d * radii * bump;
            }
            // Normals from the actual lumpy surface.
            var nrm = new Vector3[verts.Count];
            for (int t = 0; t < tris.Count; t += 3)
            {
                var fn = Vector3.Cross(pos[tris[t + 1]] - pos[tris[t]], pos[tris[t + 2]] - pos[tris[t]]);
                nrm[tris[t]] += fn; nrm[tris[t + 1]] += fn; nrm[tris[t + 2]] += fn;
            }
            for (int i = 0; i < verts.Count; i++)
            {
                var n = Vector3.Normalize(nrm[i]);
                if (Vector3.Dot(n, verts[i]) < 0) n = -n;
                Vert(pos[i], n, colour(pos[i], n));
            }
            for (int t = 0; t < tris.Count; t += 3) Triangle(start + tris[t], start + tris[t + 1], start + tris[t + 2]);
        }

        /// <summary>
        /// A box from <paramref name="min"/> to <paramref name="max"/> with its edges and corners
        /// rounded to radius <paramref name="r"/>: a sphere split into octants pushed out to the corners.
        /// </summary>
        public void RoundBox(Vector3 min, Vector3 max, float r, Func<Vector3, Vector3, Color> colour, int detail = 2)
        {
            var c = (min + max) / 2f;
            var h = (max - min) / 2f;
            r = Math.Clamp(r, 0.0005f, MathF.Min(h.X, MathF.Min(h.Y, h.Z)) * 0.98f);
            var core = h - new Vector3(r);
            var (verts, tris) = Ico(detail);
            int start = P.Count;
            foreach (var d in verts)
            {
                var p = c + new Vector3(MathF.Sign(d.X) * core.X, MathF.Sign(d.Y) * core.Y, MathF.Sign(d.Z) * core.Z) + d * r;
                Vert(p, d, colour(p, d));
            }
            for (int t = 0; t < tris.Count; t += 3) Triangle(start + tris[t], start + tris[t + 1], start + tris[t + 2]);
        }

        /// <summary>
        /// A turned shape around a vertical axis through <paramref name="centre"/>: each profile point is
        /// (radius, height). Repeat a point to make a sharp edge there; start or end at radius 0 to close it.
        /// </summary>
        public void Lathe(Vector3 centre, IReadOnlyList<Vector2> profile, int sides, Func<Vector3, Vector3, Color> colour)
        {
            int start = P.Count, n = profile.Count;
            for (int i = 0; i < n; i++)
            {
                var prev = i > 0 && profile[i - 1] != profile[i] ? profile[i - 1] : profile[i];
                var next = i < n - 1 && profile[i + 1] != profile[i] ? profile[i + 1] : profile[i];
                var t = next - prev;
                var nr = t.LengthSquared() > 0 ? Vector2.Normalize(new Vector2(t.Y, -t.X)) : new Vector2(1, 0);
                for (int s = 0; s <= sides; s++)
                {
                    float a = s * MathF.Tau / sides, cs = MathF.Cos(a), sn = MathF.Sin(a);
                    var p = centre + new Vector3(cs * profile[i].X, profile[i].Y, sn * profile[i].X);
                    var nn = Vector3.Normalize(new Vector3(cs * nr.X, nr.Y, sn * nr.X));
                    Vert(p, nn, colour(p, nn));
                }
            }
            for (int i = 0; i < n - 1; i++)
                for (int s = 0; s < sides; s++)
                {
                    int a = start + i * (sides + 1) + s, b = a + sides + 1;
                    Triangle(a, b, a + 1); Triangle(a + 1, b, b + 1);
                }
        }

        /// <summary>Moves, turns or stretches everything added since vertex <paramref name="from"/>.</summary>
        public void Transform(int from, Matrix4x4 m)
        {
            Matrix4x4.Invert(m, out var inv);
            var nm = Matrix4x4.Transpose(inv);
            for (int i = from; i < P.Count; i++)
            {
                P[i] = Vector3.Transform(P[i], m);
                N[i] = Vector3.Normalize(Vector3.TransformNormal(N[i], nm));
            }
        }

        static readonly Dictionary<int, (List<Vector3>, List<int>)> icoCache = new();

        static (List<Vector3>, List<int>) Ico(int detail)
        {
            if (icoCache.TryGetValue(detail, out var cached)) return cached;
            float t = (1f + MathF.Sqrt(5f)) / 2f;
            var v = new List<Vector3>
            {
                new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0), new(0, -1, t), new(0, 1, t),
                new(0, -1, -t), new(0, 1, -t), new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
            };
            for (int i = 0; i < v.Count; i++) v[i] = Vector3.Normalize(v[i]);
            var f = new List<int> { 0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                                    3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1 };
            for (int d = 0; d < detail; d++)
            {
                var mid = new Dictionary<(int, int), int>();
                int Mid(int a, int b)
                {
                    var key = a < b ? (a, b) : (b, a);
                    if (!mid.TryGetValue(key, out int m)) { v.Add(Vector3.Normalize(v[a] + v[b])); m = v.Count - 1; mid[key] = m; }
                    return m;
                }
                var nf = new List<int>();
                for (int i = 0; i < f.Count; i += 3)
                {
                    int a = f[i], b = f[i + 1], c = f[i + 2], ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    nf.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                f = nf;
            }
            return icoCache[detail] = (v, f);
        }

        /// <summary>
        /// Surface Nets: one vertex per grid cell the surface passes through (at the average of
        /// the edge crossings), joined into quads, with normals from the density gradient.
        /// The density is positive inside.
        /// </summary>
        public void SurfaceNets(float[,,] v, Func<Vector3, Vector3> toModel, Func<Vector3, Color> colour)
        {
            int nx = v.GetLength(0), ny = v.GetLength(1), nz = v.GetLength(2);
            var cell = new int[nx, ny, nz];
            for (int x = 0; x < nx; x++) for (int y = 0; y < ny; y++) for (int z = 0; z < nz; z++) cell[x, y, z] = -1;
            int[,] corner = { { 0, 0, 0 }, { 1, 0, 0 }, { 0, 1, 0 }, { 1, 1, 0 }, { 0, 0, 1 }, { 1, 0, 1 }, { 0, 1, 1 }, { 1, 1, 1 } };
            int[,] edges = { { 0, 1 }, { 2, 3 }, { 4, 5 }, { 6, 7 }, { 0, 2 }, { 1, 3 }, { 4, 6 }, { 5, 7 }, { 0, 4 }, { 1, 5 }, { 2, 6 }, { 3, 7 } };
            var val = new float[8];
            for (int z = 0; z < nz - 1; z++)
                for (int y = 0; y < ny - 1; y++)
                    for (int x = 0; x < nx - 1; x++)
                    {
                        int inside = 0;
                        for (int c = 0; c < 8; c++)
                        {
                            val[c] = v[x + corner[c, 0], y + corner[c, 1], z + corner[c, 2]];
                            if (val[c] > 0) inside++;
                        }
                        if (inside == 0 || inside == 8) continue;
                        var sum = Vector3.Zero; int count = 0;
                        for (int e = 0; e < 12; e++)
                        {
                            int a = edges[e, 0], b = edges[e, 1];
                            if (val[a] > 0 == val[b] > 0) continue;
                            float t = val[a] / (val[a] - val[b]);
                            var pa = new Vector3(corner[a, 0], corner[a, 1], corner[a, 2]);
                            var pb = new Vector3(corner[b, 0], corner[b, 1], corner[b, 2]);
                            sum += pa + (pb - pa) * t; count++;
                        }
                        var gp = new Vector3(x, y, z) + sum / count;
                        // Gradient across the cell; density rises inwards, so the outward normal is minus the gradient.
                        var g = new Vector3(
                            val[1] + val[3] + val[5] + val[7] - val[0] - val[2] - val[4] - val[6],
                            val[2] + val[3] + val[6] + val[7] - val[0] - val[1] - val[4] - val[5],
                            val[4] + val[5] + val[6] + val[7] - val[0] - val[1] - val[2] - val[3]);
                        var mp = toModel(gp);
                        var mn = toModel(gp - Vector3.Normalize(g + new Vector3(0, 0, 1e-5f))) - mp;
                        cell[x, y, z] = Vert(mp, Vector3.Normalize(mn), colour(gp));
                    }
            for (int z = 1; z < nz - 1; z++)
                for (int y = 1; y < ny - 1; y++)
                    for (int x = 1; x < nx - 1; x++)
                    {
                        bool here = v[x, y, z] > 0;
                        if (x < nx - 1 && here != v[x + 1, y, z] > 0) Quad(cell[x, y - 1, z - 1], cell[x, y, z - 1], cell[x, y, z], cell[x, y - 1, z]);
                        if (y < ny - 1 && here != v[x, y + 1, z] > 0) Quad(cell[x - 1, y, z - 1], cell[x, y, z - 1], cell[x, y, z], cell[x - 1, y, z]);
                        if (z < nz - 1 && here != v[x, y, z + 1] > 0) Quad(cell[x - 1, y - 1, z], cell[x, y - 1, z], cell[x, y, z], cell[x - 1, y, z]);
                    }
            void Quad(int a, int b, int c, int d)
            {
                if (a < 0 || b < 0 || c < 0 || d < 0) return;
                Triangle(a, b, c); Triangle(a, c, d);
            }
        }
    }
}
