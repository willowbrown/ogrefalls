using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OgreFalls.World
{
    /// <summary>
    /// The painted name boards over shop doors (INN, ARMS, ARMOR, MAGIC, STORE, TEMPLE), as SignBoard in the raylib
    /// game's GameRender.cs, with its 3x5 pixel lettering. The boards' wood and iron are in the town mesh (TownSites);
    /// the painted faces are quads here, all sharing one small texture with a row per kind of shop.
    /// </summary>
    static class TownSigns
    {
        public const float Height = 0.22f;
        const int Cols = 27, Rows = 9;   // the longest name (6 letters) at 4 pixels a letter, plus the border

        static readonly Dictionary<char, string[]> Font = new Dictionary<char, string[]>
        {
            ['A'] = new[] { ".x.", "x.x", "xxx", "x.x", "x.x" },
            ['C'] = new[] { "xxx", "x..", "x..", "x..", "xxx" },
            ['E'] = new[] { "xxx", "x..", "xx.", "x..", "xxx" },
            ['G'] = new[] { "xxx", "x..", "x.x", "x.x", "xxx" },
            ['I'] = new[] { "xxx", ".x.", ".x.", ".x.", "xxx" },
            ['L'] = new[] { "x..", "x..", "x..", "x..", "xxx" },
            ['M'] = new[] { "x.x", "xxx", "xxx", "x.x", "x.x" },
            ['N'] = new[] { "xx.", "x.x", "x.x", "x.x", "x.x" },
            ['O'] = new[] { "xxx", "x.x", "x.x", "x.x", "xxx" },
            ['P'] = new[] { "xxx", "x.x", "xxx", "x..", "x.." },
            ['R'] = new[] { "xx.", "x.x", "xx.", "x.x", "x.x" },
            ['S'] = new[] { "xxx", "x..", "xxx", "..x", "xxx" },
            ['T'] = new[] { "xxx", ".x.", ".x.", ".x.", ".x." },
        };

        /// <summary>A board's width for a kind of shop (its height is <see cref="Height"/>).</summary>
        public static float Width(BuildingKind k) => Height * PixelsWide(k) / Rows;

        static int PixelsWide(BuildingKind k) => Shops.Sign(k).Length * 4 + 3;
        static int KindCount => System.Enum.GetValues(typeof(BuildingKind)).Length;

        static Material mat;

        static Material Material()
        {
            if (mat != null) return mat;
            int kinds = KindCount;
            var tex = new Texture2D(Cols, Rows * kinds, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Shop signs" };
            var px = new Color32[Cols * Rows * kinds];
            var edge = new Color32(50, 32, 18, 255); var board = new Color32(110, 72, 40, 255); var paint = new Color32(245, 210, 90, 255);
            for (int k = 0; k < kinds; k++)
            {
                string text = Shops.Sign((BuildingKind)k);
                int w = text.Length * 4 + 3;
                // Pixel rows count down from the top of the board; textures count up from the bottom.
                void Set(int x, int y, Color32 c) => px[(k * Rows + (Rows - 1 - y)) * Cols + x] = c;
                for (int y = 0; y < Rows; y++)
                    for (int x = 0; x < Cols; x++)
                        Set(x, y, x >= w ? board : x == 0 || y == 0 || x == w - 1 || y == Rows - 1 ? edge : board);
                for (int i = 0; i < text.Length; i++)
                {
                    if (!Font.TryGetValue(text[i], out var g)) continue;
                    for (int gy = 0; gy < 5; gy++)
                        for (int gx = 0; gx < 3; gx++)
                            if (g[gy][gx] == 'x') Set(2 + i * 4 + gx, gy + 2, paint);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Shop signs" };
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Smoothness", 0.15f);
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Cull", 0f);
            // A little glow of their own, so the names can still be read in the shade of the eaves and at dusk.
            mat.EnableKeyword("_EMISSION");
            mat.SetTexture("_EmissionMap", tex);
            mat.SetColor("_EmissionColor", new Color(0.35f, 0.35f, 0.35f));
            return mat;
        }

        /// <summary>One painted face: the board's lower-left corner and its kind (game coordinates, facing +z).</summary>
        public struct Face { public Vector3 LowerLeft; public BuildingKind Kind; }

        /// <summary>Makes the painted faces (under the mirrored Models object, like the rest of the town).</summary>
        public static void Build(List<Face> faces, Transform parent)
        {
            if (faces.Count == 0) return;
            int kinds = KindCount;
            var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var normals = new List<Vector3>(); var tris = new List<int>();
            foreach (var f in faces)
            {
                float w = Width(f.Kind), h = Height;
                float u1 = PixelsWide(f.Kind) / (float)Cols, v0 = (int)f.Kind / (float)kinds, v1 = ((int)f.Kind + 1) / (float)kinds;
                int i = verts.Count;
                var p = f.LowerLeft;
                verts.Add(p); verts.Add(p + new Vector3(w, 0, 0)); verts.Add(p + new Vector3(w, h, 0)); verts.Add(p + new Vector3(0, h, 0));
                uvs.Add(new Vector2(0, v0)); uvs.Add(new Vector2(u1, v0)); uvs.Add(new Vector2(u1, v1)); uvs.Add(new Vector2(0, v1));
                for (int n = 0; n < 4; n++) normals.Add(Vector3.forward);
                tris.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
            }
            var mesh = new Mesh { name = "Shop signs" };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetNormals(normals); mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            var go = new GameObject("Shop signs");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = Material();
            r.shadowCastingMode = ShadowCastingMode.Off;
        }
    }
}
