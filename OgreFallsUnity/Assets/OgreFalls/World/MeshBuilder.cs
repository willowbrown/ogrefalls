using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OgreFalls.World
{
    /// <summary>Collects triangles into one mesh with a submesh per material.</summary>
    sealed class MeshBuilder
    {
        readonly List<Vector3> verts = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int>[] subs;

        public MeshBuilder(int submeshes)
        {
            subs = new List<int>[submeshes];
            for (int i = 0; i < submeshes; i++) subs[i] = new List<int>();
        }

        public bool Empty => verts.Count == 0;
        public int VertexCount => verts.Count;

        public int Vertex(Vector3 p, Vector3 n, Vector2 uv)
        {
            verts.Add(p); normals.Add(n); uvs.Add(uv);
            return verts.Count - 1;
        }

        public void Tri(int sub, int a, int b, int c) { var l = subs[sub]; l.Add(a); l.Add(b); l.Add(c); }

        // Groups: runs of triangles tagged with a key (a tile), so they can be left out later (FoliageChunk).
        public readonly List<(int key, int sub, int start, int count)> Groups = new List<(int, int, int, int)>();
        int groupKey = -1;
        int[] groupStart;

        /// <summary>Tags the triangles added from now until EndGroup with key.</summary>
        public void BeginGroup(int key)
        {
            EndGroup();
            groupKey = key;
            if (groupStart == null) groupStart = new int[subs.Length];
            for (int i = 0; i < subs.Length; i++) groupStart[i] = subs[i].Count;
        }

        /// <summary>Ends the current group; returns its key (or -1) so it can be begun again.</summary>
        public int EndGroup()
        {
            int key = groupKey;
            if (key < 0) return -1;
            for (int i = 0; i < subs.Length; i++)
                if (subs[i].Count > groupStart[i]) Groups.Add((key, i, groupStart[i], subs[i].Count - groupStart[i]));
            groupKey = -1;
            return key;
        }

        public int[][] Indices()
        {
            var a = new int[subs.Length][];
            for (int i = 0; i < subs.Length; i++) a[i] = subs[i].ToArray();
            return a;
        }

        /// <summary>A tapered, slightly bent tube from a to b (tree trunks, branches, logs).</summary>
        public void Tube(int sub, Vector3 a, Vector3 b, float ra, float rb, int sides, float bend, int seed)
        {
            const int Rings = 4;
            var axis = b - a;
            var up = axis.normalized;
            var side = Vector3.Cross(up, Mathf.Abs(up.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            var fwd = Vector3.Cross(side, up);
            var bendDir = (side * (Noise.Hash(seed, 1, 5) - 0.5f) + fwd * (Noise.Hash(seed, 2, 5) - 0.5f)).normalized;
            int start = verts.Count;
            for (int r = 0; r <= Rings; r++)
            {
                float t = r / (float)Rings;
                var c = a + axis * t + bendDir * (bend * Mathf.Sin(t * Mathf.PI) * axis.magnitude);
                float rad = Mathf.Lerp(ra, rb, t);
                for (int s = 0; s <= sides; s++)
                {
                    float ang = s / (float)sides * Mathf.PI * 2f;
                    var dir = side * Mathf.Cos(ang) + fwd * Mathf.Sin(ang);
                    float bump = 1f + (Noise.Hash(seed + r, s % sides, 9) - 0.5f) * 0.18f;
                    Vertex(c + dir * rad * bump, dir, new Vector2(s / (float)sides, t * axis.magnitude));
                }
            }
            int row = sides + 1;
            for (int r = 0; r < Rings; r++)
                for (int s = 0; s < sides; s++)
                {
                    int i0 = start + r * row + s, i1 = i0 + 1, i2 = i0 + row, i3 = i2 + 1;
                    Tri(sub, i0, i2, i1); Tri(sub, i1, i2, i3);
                }
        }

        /// <summary>A lumpy ball (tree crowns, bushes, boulders): a subdivided octahedron pushed out by noise.</summary>
        public void Blob(int sub, Vector3 centre, Vector3 radius, float lumpiness, int seed, int detail = 3, bool flatBottom = false, float skyward = 0f)
        {
            var dirs = new List<Vector3>();
            var tris = new List<int>();
            Octasphere(detail, dirs, tris);
            int start = verts.Count;
            var pts = new Vector3[dirs.Count];
            for (int i = 0; i < dirs.Count; i++)
            {
                var d = dirs[i];
                float n = Noise.Fbm(d.x * 2.1f + seed * 0.37f, d.z * 2.1f + d.y * 1.7f, seed, 3);
                float k = 1f + (n - 0.5f) * 2f * lumpiness;
                var p = Vector3.Scale(d * k, radius);
                if (flatBottom && p.y < -radius.y * 0.35f) p.y = -radius.y * 0.35f + (p.y + radius.y * 0.35f) * 0.2f;
                pts[i] = centre + p;
            }
            // Smooth normals from the faces.
            var nrm = new Vector3[pts.Length];
            for (int t = 0; t < tris.Count; t += 3)
            {
                var fn = Vector3.Cross(pts[tris[t + 1]] - pts[tris[t]], pts[tris[t + 2]] - pts[tris[t]]);
                nrm[tris[t]] += fn; nrm[tris[t + 1]] += fn; nrm[tris[t + 2]] += fn;
            }
            for (int i = 0; i < pts.Length; i++)
            {
                var n = (nrm[i].normalized + Vector3.up * skyward).normalized;
                var p = pts[i];
                Vertex(p, n, new Vector2(p.x + p.y * 0.6f, p.z - p.y * 0.4f) * 1.3f);
            }
            for (int t = 0; t < tris.Count; t += 3) Tri(sub, start + tris[t], start + tris[t + 1], start + tris[t + 2]);
        }

        /// <summary>A ragged cone (conifer tiers).</summary>
        public void Cone(int sub, Vector3 baseCentre, float radius, float height, int sides, int seed)
        {
            int tip = Vertex(baseCentre + Vector3.up * height, Vector3.up, new Vector2(0.5f, 1));
            int start = verts.Count;
            for (int s = 0; s <= sides; s++)
            {
                float ang = s / (float)sides * Mathf.PI * 2f;
                float r = radius * (0.8f + Noise.Hash(seed, s % sides, 3) * 0.4f);
                var dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
                float droop = -Noise.Hash(seed, s % sides, 4) * height * 0.12f;
                var n = (dir * height + Vector3.up * radius).normalized;
                Vertex(baseCentre + dir * r + Vector3.up * droop, n, new Vector2(s / (float)sides, 0));
            }
            for (int s = 0; s < sides; s++) Tri(sub, start + s, tip, start + s + 1);
            // Underside, so it isn't hollow seen from below.
            int under = Vertex(baseCentre + Vector3.up * height * 0.15f, Vector3.down, new Vector2(0.5f, 0.5f));
            for (int s = 0; s < sides; s++) Tri(sub, start + s + 1, under, start + s);
        }

        /// <summary>A box turned by yaw degrees about its centre (flat-shaded).</summary>
        public void Box(int sub, Vector3 centre, Vector3 size, float yaw = 0f)
        {
            var rot = Quaternion.Euler(0, yaw, 0);
            var h = size * 0.5f;
            void Face(Vector3 n, Vector3 u, Vector3 v)
            {
                var c = centre + rot * Vector3.Scale(n, h);
                var du = rot * Vector3.Scale(u, h);
                var dv = rot * Vector3.Scale(v, h);
                var nn = rot * n;
                float su = Vector3.Scale(u, size).magnitude, sv = Vector3.Scale(v, size).magnitude;
                int a = Vertex(c - du - dv, nn, new Vector2(0, 0)), b = Vertex(c - du + dv, nn, new Vector2(0, sv));
                int d = Vertex(c + du + dv, nn, new Vector2(su, sv)), e = Vertex(c + du - dv, nn, new Vector2(su, 0));
                Tri(sub, a, b, d); Tri(sub, a, d, e);
            }
            Face(Vector3.up, Vector3.right, Vector3.forward);
            Face(Vector3.down, Vector3.forward, Vector3.right);
            Face(Vector3.right, Vector3.forward, Vector3.up);
            Face(Vector3.left, Vector3.up, Vector3.forward);
            Face(Vector3.forward, Vector3.up, Vector3.right);
            Face(Vector3.back, Vector3.right, Vector3.up);
        }

        /// <summary>A pitched roof: a triangular prism with its ridge along the box's x, overhanging a little.</summary>
        public void Roof(int sub, Vector3 eaveCentre, float width, float depth, float height, float yaw = 0f)
        {
            var rot = Quaternion.Euler(0, yaw, 0);
            float hw = width * 0.5f + 0.04f, hd = depth * 0.5f + 0.06f;
            Vector3 P(float x, float y, float z) => eaveCentre + rot * new Vector3(x, y, z);
            var l0 = P(-hw, 0, -hd); var l1 = P(hw, 0, -hd); var r0 = P(-hw, 0, hd); var r1 = P(hw, 0, hd);
            var t0 = P(-hw, height, 0); var t1 = P(hw, height, 0);
            void Quad(Vector3 a, Vector3 b2, Vector3 c, Vector3 d)
            {
                var n = Vector3.Cross(b2 - a, c - a).normalized;
                float su = (d - a).magnitude, sv = (b2 - a).magnitude;   // texture in world units: rows of tiles stay tile-sized
                int i0 = Vertex(a, n, new Vector2(0, 0)), i1 = Vertex(b2, n, new Vector2(0, sv)), i2 = Vertex(c, n, new Vector2(su, sv)), i3 = Vertex(d, n, new Vector2(su, 0));
                Tri(sub, i0, i1, i2); Tri(sub, i0, i2, i3);
            }
            Quad(l0, t0, t1, l1);   // front slope
            Quad(r1, t1, t0, r0);   // back slope
            void Gable(Vector3 a, Vector3 b2, Vector3 c)
            {
                var n = Vector3.Cross(b2 - a, c - a).normalized;
                Tri(sub, Vertex(a, n, Vector2.zero), Vertex(b2, n, Vector2.up), Vertex(c, n, Vector2.right));
            }
            Gable(r0, t0, l0);
            Gable(l1, t1, r1);
        }

        static void Octasphere(int detail, List<Vector3> dirs, List<int> tris)
        {
            var cache = new Dictionary<long, int>();
            int V(Vector3 p) { dirs.Add(p.normalized); return dirs.Count - 1; }
            int Mid(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (cache.TryGetValue(key, out int m)) return m;
                m = V((dirs[a] + dirs[b]) * 0.5f);
                cache[key] = m;
                return m;
            }
            int px = V(Vector3.right), nx = V(Vector3.left), py = V(Vector3.up), ny = V(Vector3.down), pz = V(Vector3.forward), nz = V(Vector3.back);
            var faces = new List<int> { py, pz, px, py, px, nz, py, nz, nx, py, nx, pz, ny, px, pz, ny, nz, px, ny, nx, nz, ny, pz, nx };
            for (int d = 0; d < detail; d++)
            {
                var next = new List<int>();
                for (int t = 0; t < faces.Count; t += 3)
                {
                    int a = faces[t], b = faces[t + 1], c = faces[t + 2];
                    int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                faces = next;
            }
            tris.AddRange(faces);
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name, indexFormat = verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(verts);
            m.SetNormals(normals);
            m.SetUVs(0, uvs);
            m.subMeshCount = subs.Length;
            for (int i = 0; i < subs.Length; i++) m.SetTriangles(subs[i], i, false);
            m.RecalculateBounds();
            m.RecalculateTangents();
            return m;
        }
    }
}
