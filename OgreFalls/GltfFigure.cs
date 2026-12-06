using System.Numerics;
using System.Text.Json;
using Raylib_cs;

namespace OgreFalls;

/// <summary>
/// An animated 3D character loaded from a .glb (binary glTF) file, such as the free CC0 models by Quaternius
/// (see Assets/Characters/CREDITS.md). Raylib's own glTF loader handles only one skeleton per model and can crash
/// animating some of these, so this reads the file itself: every mesh, every skeleton, the material colours
/// (and texture colours, sampled per vertex) baked into vertex colours, and the animations.
/// Each frame <see cref="Pose"/> bends the vertices on the CPU for one animation at one moment and sends them to
/// the graphics card, so the same model can be drawn many times in different poses.
/// </summary>
sealed class GltfFigure
{
    /// <summary>One merged mesh: positions and normals change with the pose, colours are fixed.</summary>
    public Mesh Mesh;
    public readonly string[] AnimNames;
    /// <summary>Bounds of the model standing in its first idle pose (model units, before scaling).</summary>
    public readonly Vector3 Min, Max;

    sealed class Node
    {
        public int Parent = -1;
        public Vector3 T; public Quaternion R = Quaternion.Identity; public Vector3 S = Vector3.One;
        public Matrix4x4? Fixed; // a node given as a matrix rather than translation/rotation/scale
    }
    sealed class Channel { public int Node; public int Path; public float[] Times = null!; public float[] Values = null!; public bool Step; }
    sealed class Anim { public string Name = ""; public float Duration; public List<Channel> Channels = new(); }

    readonly Node[] nodes;
    readonly string[] nodeNames;
    readonly int[] order;           // nodes sorted parents first
    readonly List<Anim> anims = new();
    // The "bones" vertices follow: a node and the inverse bind matrix taking a vertex into that node's space.
    readonly int[] boneNode;
    readonly Matrix4x4[] boneInvBind;
    // Per vertex: rest position and normal, up to four bones and their weights.
    readonly Vector3[] restP, restN;
    readonly int[] vBone;           // 4 per vertex
    readonly float[] vWeight;       // 4 per vertex
    readonly Vector3[] outP, outN;
    readonly Matrix4x4[] global, bone;

    public float Duration(int anim) => anim >= 0 && anim < anims.Count ? anims[anim].Duration : 0f;

    /// <summary>The first animation whose name contains one of the given words (in order of preference), or -1.</summary>
    public int FindAnim(params string[] words)
    {
        foreach (var w in words)
        {
            // Prefer an exact last part ("CharacterArmature|Idle" for "Idle"), then any name containing the word.
            for (int i = 0; i < AnimNames.Length; i++)
                if (AnimNames[i].Split('|')[^1].Equals(w, StringComparison.OrdinalIgnoreCase)) return i;
            for (int i = 0; i < AnimNames.Length; i++)
                if (AnimNames[i].Contains(w, StringComparison.OrdinalIgnoreCase)) return i;
        }
        return -1;
    }

    /// <param name="recolour">Optional: given a material's name and colour, returns the colour to use instead.</param>
    public unsafe GltfFigure(byte[] glb, Func<string, Color, Color>? recolour = null)
    {
        if (glb.Length < 20 || BitConverter.ToUInt32(glb, 0) != 0x46546C67) throw new InvalidDataException("not a .glb file");
        int jsonLen = BitConverter.ToInt32(glb, 12);
        using var doc = JsonDocument.Parse(new ReadOnlyMemory<byte>(glb, 20, jsonLen));
        var root = doc.RootElement;
        int binStart = 20 + jsonLen + 8;

        JsonElement Arr(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v : default;
        int Count(JsonElement e) => e.ValueKind == JsonValueKind.Array ? e.GetArrayLength() : 0;
        var accessors = Arr(root, "accessors"); var views = Arr(root, "bufferViews");

        // Reads an accessor as floats (integers scaled to 0-1 when "normalized"), comps values per element.
        float[] Floats(int idx, out int comps)
        {
            var a = accessors[idx];
            int count = a.GetProperty("count").GetInt32();
            comps = a.GetProperty("type").GetString() switch { "SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, "VEC4" => 4, "MAT4" => 16, _ => 1 };
            int ct = a.GetProperty("componentType").GetInt32();
            bool norm = a.TryGetProperty("normalized", out var nv) && nv.GetBoolean();
            var res = new float[count * comps];
            if (!a.TryGetProperty("bufferView", out var bvi)) return res;
            var bv = views[bvi.GetInt32()];
            int size = ct switch { 5120 or 5121 => 1, 5122 or 5123 => 2, _ => 4 };
            int start = binStart + (bv.TryGetProperty("byteOffset", out var bo) ? bo.GetInt32() : 0) + (a.TryGetProperty("byteOffset", out var ao) ? ao.GetInt32() : 0);
            int stride = bv.TryGetProperty("byteStride", out var bs) ? bs.GetInt32() : size * comps;
            for (int i = 0; i < count; i++)
                for (int c = 0; c < comps; c++)
                {
                    int o = start + i * stride + c * size;
                    res[i * comps + c] = ct switch
                    {
                        5126 => BitConverter.ToSingle(glb, o),
                        5121 => norm ? glb[o] / 255f : glb[o],
                        5120 => norm ? MathF.Max((sbyte)glb[o] / 127f, -1f) : (sbyte)glb[o],
                        5123 => norm ? BitConverter.ToUInt16(glb, o) / 65535f : BitConverter.ToUInt16(glb, o),
                        5122 => norm ? MathF.Max(BitConverter.ToInt16(glb, o) / 32767f, -1f) : BitConverter.ToInt16(glb, o),
                        _ => BitConverter.ToUInt32(glb, o),
                    };
                }
            return res;
        }

        // ---- nodes
        var jn = Arr(root, "nodes");
        nodes = new Node[Count(jn)];
        nodeNames = new string[nodes.Length];
        for (int i = 0; i < nodes.Length; i++)
        {
            var e = jn[i]; var n = nodes[i] = new Node();
            nodeNames[i] = e.TryGetProperty("name", out var nn) ? nn.GetString() ?? "" : "";
            if (e.TryGetProperty("translation", out var t)) n.T = new Vector3(t[0].GetSingle(), t[1].GetSingle(), t[2].GetSingle());
            if (e.TryGetProperty("rotation", out var r)) n.R = new Quaternion(r[0].GetSingle(), r[1].GetSingle(), r[2].GetSingle(), r[3].GetSingle());
            if (e.TryGetProperty("scale", out var s)) n.S = new Vector3(s[0].GetSingle(), s[1].GetSingle(), s[2].GetSingle());
            if (e.TryGetProperty("matrix", out var m))
            {
                var f = m.EnumerateArray().Select(x => x.GetSingle()).ToArray();
                // glTF matrices are column-major for column vectors: read in order they are System.Numerics' row-vector form.
                n.Fixed = new Matrix4x4(f[0], f[1], f[2], f[3], f[4], f[5], f[6], f[7], f[8], f[9], f[10], f[11], f[12], f[13], f[14], f[15]);
            }
        }
        for (int i = 0; i < nodes.Length; i++)
            if (jn[i].TryGetProperty("children", out var ch))
                foreach (var c in ch.EnumerateArray()) nodes[c.GetInt32()].Parent = i;
        var ord = new List<int>(); var done = new bool[nodes.Length];
        void Visit(int i) { if (done[i]) return; if (nodes[i].Parent >= 0) Visit(nodes[i].Parent); done[i] = true; ord.Add(i); }
        for (int i = 0; i < nodes.Length; i++) Visit(i);
        order = ord.ToArray();
        global = new Matrix4x4[nodes.Length];

        // ---- materials: base colour (the factor is linear light, so turn it into screen colour) and texture
        var images = new Dictionary<int, (Color[] px, int w, int h)>();
        (Color[] px, int w, int h)? Image(int texIdx)
        {
            var tex = Arr(root, "textures")[texIdx];
            if (!tex.TryGetProperty("source", out var src)) return null;
            int ii = src.GetInt32();
            if (images.TryGetValue(ii, out var got)) return got;
            var im = Arr(root, "images")[ii];
            if (!im.TryGetProperty("bufferView", out var ib)) return null;
            var bv = views[ib.GetInt32()];
            int off = binStart + (bv.TryGetProperty("byteOffset", out var bo) ? bo.GetInt32() : 0), len = bv.GetProperty("byteLength").GetInt32();
            string mime = im.TryGetProperty("mimeType", out var mt) ? mt.GetString()! : "image/png";
            var bytes = new byte[len]; Array.Copy(glb, off, bytes, 0, len);
            var img = Raylib.LoadImageFromMemory(mime.Contains("jpeg") ? ".jpg" : ".png", bytes);
            if (img.Width == 0) return null;
            var px = new Color[img.Width * img.Height];
            Color* cols = Raylib.LoadImageColors(img);
            for (int i = 0; i < px.Length; i++) px[i] = cols[i];
            Raylib.UnloadImageColors(cols);
            var res = (px, img.Width, img.Height);
            Raylib.UnloadImage(img);
            images[ii] = res;
            return res;
        }
        static byte ToScreen(float lin) => (byte)Math.Clamp((int)MathF.Round(MathF.Pow(Math.Clamp(lin, 0f, 1f), 1f / 2.2f) * 255f), 0, 255);
        var jm = Arr(root, "materials");
        var matColour = new Color[Count(jm)];
        var matTex = new int[Count(jm)];
        for (int i = 0; i < matColour.Length; i++)
        {
            var m = jm[i];
            var col = new Color(255, 255, 255, 255); matTex[i] = -1;
            if (m.TryGetProperty("pbrMetallicRoughness", out var pbr))
            {
                if (pbr.TryGetProperty("baseColorFactor", out var f))
                    col = new Color(ToScreen(f[0].GetSingle()), ToScreen(f[1].GetSingle()), ToScreen(f[2].GetSingle()), (byte)255);
                if (pbr.TryGetProperty("baseColorTexture", out var bt)) matTex[i] = bt.GetProperty("index").GetInt32();
            }
            string name = m.TryGetProperty("name", out var nm) ? nm.GetString() ?? "" : "";
            matColour[i] = recolour != null ? recolour(name, col) : col;
        }

        // ---- skins become bones; meshes that are not skinned follow their own node as a single bone
        var bNode = new List<int>(); var bInv = new List<Matrix4x4>();
        var skinBase = new List<int>();
        var js = Arr(root, "skins");
        for (int s = 0; s < Count(js); s++)
        {
            skinBase.Add(bNode.Count);
            var joints = js[s].GetProperty("joints").EnumerateArray().Select(j => j.GetInt32()).ToArray();
            float[]? ibm = js[s].TryGetProperty("inverseBindMatrices", out var ib) ? Floats(ib.GetInt32(), out _) : null;
            for (int j = 0; j < joints.Length; j++)
            {
                bNode.Add(joints[j]);
                bInv.Add(ibm == null ? Matrix4x4.Identity : new Matrix4x4(
                    ibm[j * 16], ibm[j * 16 + 1], ibm[j * 16 + 2], ibm[j * 16 + 3], ibm[j * 16 + 4], ibm[j * 16 + 5], ibm[j * 16 + 6], ibm[j * 16 + 7],
                    ibm[j * 16 + 8], ibm[j * 16 + 9], ibm[j * 16 + 10], ibm[j * 16 + 11], ibm[j * 16 + 12], ibm[j * 16 + 13], ibm[j * 16 + 14], ibm[j * 16 + 15]));
            }
        }

        var P = new List<Vector3>(); var N = new List<Vector3>(); var Col = new List<Color>();
        var VB = new List<int>(); var VW = new List<float>(); var Tri = new List<int>();
        var jmesh = Arr(root, "meshes");
        for (int ni = 0; ni < nodes.Length; ni++)
        {
            if (!jn[ni].TryGetProperty("mesh", out var mi)) continue;
            int skin = jn[ni].TryGetProperty("skin", out var si) ? si.GetInt32() : -1;
            int rigidBone = -1;
            if (skin < 0) { rigidBone = bNode.Count; bNode.Add(ni); bInv.Add(Matrix4x4.Identity); }
            foreach (var prim in jmesh[mi.GetInt32()].GetProperty("primitives").EnumerateArray())
            {
                if (prim.TryGetProperty("mode", out var mode) && mode.GetInt32() != 4) continue; // triangles only
                var at = prim.GetProperty("attributes");
                var pos = Floats(at.GetProperty("POSITION").GetInt32(), out _);
                int vc = pos.Length / 3, start = P.Count;
                float[]? nor = at.TryGetProperty("NORMAL", out var na) ? Floats(na.GetInt32(), out _) : null;
                float[]? uv = at.TryGetProperty("TEXCOORD_0", out var ua) ? Floats(ua.GetInt32(), out _) : null;
                int ccomp = 0; float[]? vcol = at.TryGetProperty("COLOR_0", out var ca) ? Floats(ca.GetInt32(), out ccomp) : null;
                float[]? jo = skin >= 0 && at.TryGetProperty("JOINTS_0", out var ja) ? Floats(ja.GetInt32(), out _) : null;
                float[]? we = skin >= 0 && at.TryGetProperty("WEIGHTS_0", out var wa) ? Floats(wa.GetInt32(), out _) : null;
                int mat = prim.TryGetProperty("material", out var pm) ? pm.GetInt32() : -1;
                var baseCol = mat >= 0 ? matColour[mat] : new Color(200, 200, 200, 255);
                var img = mat >= 0 && matTex[mat] >= 0 && uv != null ? Image(matTex[mat]) : null;
                for (int v = 0; v < vc; v++)
                {
                    P.Add(new Vector3(pos[v * 3], pos[v * 3 + 1], pos[v * 3 + 2]));
                    N.Add(nor != null ? new Vector3(nor[v * 3], nor[v * 3 + 1], nor[v * 3 + 2]) : Vector3.UnitY);
                    float r = baseCol.R, g = baseCol.G, b = baseCol.B;
                    if (img is { } im)
                    {
                        float u = uv![v * 2] - MathF.Floor(uv[v * 2]), w = uv[v * 2 + 1] - MathF.Floor(uv[v * 2 + 1]);
                        var t = im.px[Math.Clamp((int)(w * im.h), 0, im.h - 1) * im.w + Math.Clamp((int)(u * im.w), 0, im.w - 1)];
                        r *= t.R / 255f; g *= t.G / 255f; b *= t.B / 255f;
                    }
                    if (vcol != null)
                    {
                        r *= MathF.Pow(vcol[v * ccomp], 1f / 2.2f); g *= MathF.Pow(vcol[v * ccomp + 1], 1f / 2.2f); b *= MathF.Pow(vcol[v * ccomp + 2], 1f / 2.2f);
                    }
                    Col.Add(new Color((byte)r, (byte)g, (byte)b, (byte)255));
                    for (int k = 0; k < 4; k++)
                    {
                        if (jo != null && we != null) { VB.Add(skinBase[skin] + (int)jo[v * 4 + k]); VW.Add(we[v * 4 + k]); }
                        else { VB.Add(rigidBone >= 0 ? rigidBone : 0); VW.Add(k == 0 ? 1f : 0f); }
                    }
                }
                if (prim.TryGetProperty("indices", out var ix))
                    foreach (var i in Floats(ix.GetInt32(), out _)) Tri.Add(start + (int)i);
                else
                    for (int i = 0; i < vc; i++) Tri.Add(start + i);
            }
        }
        if (P.Count > 65535) throw new InvalidDataException($"model too big: {P.Count} vertices");
        boneNode = bNode.ToArray(); boneInvBind = bInv.ToArray(); bone = new Matrix4x4[boneNode.Length];
        restP = P.ToArray(); restN = N.ToArray(); vBone = VB.ToArray(); vWeight = VW.ToArray();
        // Weights should add to one; some exporters leave them a little off.
        for (int v = 0; v < restP.Length; v++)
        {
            // A few files have broken (not-a-number) weights on some vertices: treat those as zero.
            for (int k = 0; k < 4; k++) if (!float.IsFinite(vWeight[v * 4 + k]) || vWeight[v * 4 + k] < 0f) vWeight[v * 4 + k] = 0f;
            float sum = vWeight[v * 4] + vWeight[v * 4 + 1] + vWeight[v * 4 + 2] + vWeight[v * 4 + 3];
            if (sum > 1e-6f) for (int k = 0; k < 4; k++) vWeight[v * 4 + k] /= sum;
            else { vWeight[v * 4] = 1f; }
        }
        outP = new Vector3[restP.Length]; outN = new Vector3[restP.Length];
        tA = new Vector3[nodes.Length]; sA = new Vector3[nodes.Length]; tB = new Vector3[nodes.Length]; sB = new Vector3[nodes.Length];
        rA = new Quaternion[nodes.Length]; rB = new Quaternion[nodes.Length];

        // ---- animations
        var ja2 = Arr(root, "animations");
        for (int a = 0; a < Count(ja2); a++)
        {
            var e = ja2[a];
            var anim = new Anim { Name = e.TryGetProperty("name", out var an) ? an.GetString() ?? "" : "" };
            var samplers = e.GetProperty("samplers");
            foreach (var c in e.GetProperty("channels").EnumerateArray())
            {
                var target = c.GetProperty("target");
                if (!target.TryGetProperty("node", out var tn)) continue;
                int path = target.GetProperty("path").GetString() switch { "translation" => 0, "rotation" => 1, "scale" => 2, _ => -1 };
                if (path < 0) continue;
                var sm = samplers[c.GetProperty("sampler").GetInt32()];
                string interp = sm.TryGetProperty("interpolation", out var ip) ? ip.GetString()! : "LINEAR";
                var times = Floats(sm.GetProperty("input").GetInt32(), out _);
                var vals = Floats(sm.GetProperty("output").GetInt32(), out int comps);
                if (interp == "CUBICSPLINE")
                {
                    // Keep just the values (each key stores in-tangent, value, out-tangent) and blend them in straight lines.
                    var v2 = new float[times.Length * comps];
                    for (int k = 0; k < times.Length; k++) Array.Copy(vals, (k * 3 + 1) * comps, v2, k * comps, comps);
                    vals = v2;
                }
                if (times.Length == 0) continue;
                anim.Channels.Add(new Channel { Node = tn.GetInt32(), Path = path, Times = times, Values = vals, Step = interp == "STEP" });
                anim.Duration = MathF.Max(anim.Duration, times[^1]);
            }
            anims.Add(anim);
        }
        AnimNames = anims.Select(x => x.Name).ToArray();

        // ---- the GPU mesh
        Mesh = new Mesh(restP.Length, Tri.Count / 3);
        Mesh.AllocVertices(); Mesh.AllocNormals(); Mesh.AllocColors(); Mesh.AllocTexCoords(); Mesh.AllocIndices();
        var cs = Mesh.ColorsAs<Color>(); var ixs = Mesh.IndicesAs<ushort>();
        for (int i = 0; i < restP.Length; i++) cs[i] = Col[i];
        for (int i = 0; i < Tri.Count; i++) ixs[i] = (ushort)Tri[i];
        int idle = FindAnim("Idle", "Flying_Idle", "Flying", "Walk");
        Pose(idle, 0f, upload: false);
        Min = new Vector3(float.MaxValue); Max = new Vector3(float.MinValue);
        foreach (var p in outP) { Min = Vector3.Min(Min, p); Max = Vector3.Max(Max, p); }
        Raylib.UploadMesh(ref Mesh, true);
    }

    static int Key(float[] times, float t)
    {
        int lo = 0, hi = times.Length - 1;
        if (t <= times[0]) return 0;
        if (t >= times[hi]) return hi;
        while (hi - lo > 1) { int mid = (lo + hi) / 2; if (times[mid] <= t) lo = mid; else hi = mid; }
        return lo;
    }

    readonly Vector3[] tA = null!, sA = null!, tB = null!, sB = null!;
    readonly Quaternion[] rA = null!, rB = null!;

    /// <summary>Each node's translation, rotation and scale in animation <paramref name="anim"/> at <paramref name="time"/> (wrapping round).</summary>
    void Sample(int anim, float time, Vector3[] T, Quaternion[] R, Vector3[] S)
    {
        for (int i = 0; i < nodes.Length; i++) { T[i] = nodes[i].T; R[i] = nodes[i].R; S[i] = nodes[i].S; }
        if (anim < 0 || anim >= anims.Count) return;
        var a = anims[anim];
        float t = a.Duration > 0 ? time % a.Duration : 0f;
        if (t < 0) t += a.Duration;
        foreach (var c in a.Channels)
        {
            int k = Key(c.Times, t), k2 = Math.Min(k + 1, c.Times.Length - 1);
            float f = c.Step || k2 == k ? 0f : Math.Clamp((t - c.Times[k]) / MathF.Max(c.Times[k2] - c.Times[k], 1e-6f), 0f, 1f);
            if (c.Path == 1)
            {
                var q0 = new Quaternion(c.Values[k * 4], c.Values[k * 4 + 1], c.Values[k * 4 + 2], c.Values[k * 4 + 3]);
                var q1 = new Quaternion(c.Values[k2 * 4], c.Values[k2 * 4 + 1], c.Values[k2 * 4 + 2], c.Values[k2 * 4 + 3]);
                var q = Quaternion.Slerp(q0, q1, f);
                if (q.LengthSquared() > 1e-8f && float.IsFinite(q.W)) R[c.Node] = Quaternion.Normalize(q);
            }
            else
            {
                var v0 = new Vector3(c.Values[k * 3], c.Values[k * 3 + 1], c.Values[k * 3 + 2]);
                var v1 = new Vector3(c.Values[k2 * 3], c.Values[k2 * 3 + 1], c.Values[k2 * 3 + 2]);
                if (c.Path == 0) T[c.Node] = Vector3.Lerp(v0, v1, f); else S[c.Node] = Vector3.Lerp(v0, v1, f);
            }
        }
    }

    /// <summary>
    /// Bends the model into animation <paramref name="anim"/> at <paramref name="time"/> seconds (wrapping round),
    /// or its resting shape when anim is -1, and sends the new shape to the graphics card.
    /// </summary>
    public void Pose(int anim, float time, bool upload = true) => Pose(anim, time, -1, 0f, 0f, upload);

    /// <summary>
    /// Like <see cref="Pose(int, float, bool)"/>, but mixes in a second animation by <paramref name="blend"/> (0-1),
    /// so a walker eases into standing and a strike eases in and out.
    /// </summary>
    public unsafe void Pose(int anim, float time, int anim2, float time2, float blend, bool upload = true)
    {
        var T = tA; var R = rA; var S = sA;
        Sample(anim, time, T, R, S);
        if (blend > 0.001f && anim2 >= 0)
        {
            Sample(anim2, time2, tB, rB, sB);
            for (int i = 0; i < nodes.Length; i++)
            {
                T[i] = Vector3.Lerp(T[i], tB[i], blend);
                S[i] = Vector3.Lerp(S[i], sB[i], blend);
                var q = Quaternion.Slerp(R[i], rB[i], blend);
                if (q.LengthSquared() > 1e-8f && float.IsFinite(q.W)) R[i] = Quaternion.Normalize(q);
            }
        }
        foreach (int i in order)
        {
            var local = nodes[i].Fixed ?? Matrix4x4.CreateScale(S[i]) * Matrix4x4.CreateFromQuaternion(R[i]) * Matrix4x4.CreateTranslation(T[i]);
            global[i] = nodes[i].Parent >= 0 ? local * global[nodes[i].Parent] : local;
        }
        for (int b = 0; b < bone.Length; b++) bone[b] = boneInvBind[b] * global[boneNode[b]];
        for (int v = 0; v < restP.Length; v++)
        {
            Vector3 p = default, n = default;
            for (int k = 0; k < 4; k++)
            {
                float w = vWeight[v * 4 + k];
                if (w <= 0f) continue;
                ref var m = ref bone[vBone[v * 4 + k]];
                p += Vector3.Transform(restP[v], m) * w;
                n += Vector3.TransformNormal(restN[v], m) * w;
            }
            outP[v] = p;
            float len = n.Length();
            outN[v] = len > 1e-6f ? n / len : Vector3.UnitY;
        }
        if (!upload)
        {
            var vs = Mesh.VerticesAs<Vector3>(); var ns = Mesh.NormalsAs<Vector3>();
            outP.CopyTo(vs); outN.CopyTo(ns);
            return;
        }
        fixed (Vector3* pp = outP) Raylib.UpdateMeshBuffer(Mesh, 0, pp, outP.Length * 12, 0);
        fixed (Vector3* pn = outN) Raylib.UpdateMeshBuffer(Mesh, 2, pn, outN.Length * 12, 0);
    }

    /// <summary>The index of the node (bone) with this name, or -1.</summary>
    public int FindNode(string name) => Array.IndexOf(nodeNames, name);

    /// <summary>Where a node (such as a hand bone) is in the last pose, in model space (System.Numerics row-vector form).</summary>
    public Matrix4x4 NodeTransform(int node) => global[node];

    public void Unload() => Raylib.UnloadMesh(Mesh);
}
