using System;
using UnityEngine;

namespace OgreFalls.World
{
    /// <summary>
    /// The ground's terrain layers, painted in code (tileable colour with smoothness in alpha, plus a normal map from
    /// the same height pattern). A stand-in until real photo-scanned textures are added: swap a layer's textures and the
    /// terrain needs no other change.
    /// </summary>
    static class GroundTextures
    {
        public const int Grass = 0, Forest = 1, Sand = 2, Rock = 3, Snow = 4, Dirt = 5, Ash = 6, Mud = 7, Desert = 8, Count = 9;

        const int Size = 512, Period = 8;   // texture size; noise cells across one tile of the texture

        public static TerrainLayer[] Make()
        {
            var layers = new TerrainLayer[Count];
            layers[Grass] = Layer("Grass", 3.5f, 0.04f, 0.35f, (u, v, s) =>
            {
                float blades = Noise.Fbm(u * Period * 6, v * Period * 1.5f, s, 3, Period * 6);
                float patch = Noise.Fbm(u * Period, v * Period, s + 5, 4, Period);
                var c = Color.Lerp(Rgb(70, 98, 38), Rgb(108, 128, 52), patch);
                c = Color.Lerp(c, Rgb(48, 70, 28), Mathf.Clamp01((0.45f - blades) * 3f));
                return (c, blades * 0.6f + patch * 0.4f);
            });
            layers[Forest] = Layer("ForestFloor", 4f, 0.03f, 0.5f, (u, v, s) =>
            {
                float leaves = Noise.Fbm(u * Period * 3, v * Period * 3, s, 4, Period * 3);
                float moss = Noise.Fbm(u * Period, v * Period, s + 9, 3, Period);
                var c = Color.Lerp(Rgb(52, 42, 26), Rgb(96, 66, 36), leaves);
                c = Color.Lerp(c, Rgb(56, 74, 32), Mathf.Clamp01((moss - 0.45f) * 3f));
                return (c, leaves);
            });
            layers[Sand] = Layer("Sand", 3f, 0.06f, 0.3f, (u, v, s) =>
            {
                float grain = Noise.Value(u * Size, v * Size, s, Size);
                float ripple = Mathf.Sin((v * Period * 2 + Noise.Fbm(u * Period, v * Period, s + 3, 3, Period) * 2.5f) * Mathf.PI * 2f) * 0.5f + 0.5f;
                var c = Color.Lerp(Rgb(196, 176, 132), Rgb(222, 204, 160), ripple * 0.6f + grain * 0.4f);
                return (c, ripple * 0.7f + grain * 0.3f);
            });
            layers[Rock] = Layer("Rock", 6f, 0.08f, 0.9f, (u, v, s) =>
            {
                float cracks = Noise.Ridged(u * Period, v * Period, s, 5, Period);
                float strata = Mathf.Sin((v * Period * 3 + Noise.Fbm(u * Period, v * Period, s + 2, 3, Period) * 3f) * Mathf.PI) * 0.5f + 0.5f;
                float tone = Noise.Fbm(u * Period * 2, v * Period * 2, s + 8, 4, Period * 2);
                var c = Color.Lerp(Rgb(92, 88, 82), Rgb(140, 134, 124), tone * 0.7f + strata * 0.3f);
                c = Color.Lerp(c, Rgb(56, 52, 48), Mathf.Clamp01((cracks - 0.62f) * 4f));
                return (c, 1f - cracks * 0.6f + tone * 0.3f);
            });
            layers[Snow] = Layer("Snow", 5f, 0.22f, 0.2f, (u, v, s) =>
            {
                float drift = Noise.Fbm(u * Period, v * Period, s, 4, Period);
                var c = Color.Lerp(Rgb(206, 216, 232), Rgb(244, 246, 250), drift);
                return (c, drift);
            });
            layers[Dirt] = Layer("Dirt", 2.5f, 0.05f, 0.45f, (u, v, s) =>
            {
                float pebbles = Noise.Value(u * Period * 10, v * Period * 10, s, Period * 10);
                float tone = Noise.Fbm(u * Period, v * Period, s + 4, 4, Period);
                var c = Color.Lerp(Rgb(104, 84, 58), Rgb(138, 114, 82), tone);
                c = Color.Lerp(c, Rgb(126, 116, 100), Mathf.Clamp01((pebbles - 0.8f) * 4f));
                return (c, tone * 0.5f + Mathf.Clamp01((pebbles - 0.7f) * 3f) * 0.5f);
            });
            layers[Ash] = Layer("Ash", 4f, 0.05f, 0.45f, (u, v, s) =>
            {
                float tone = Noise.Fbm(u * Period * 2, v * Period * 2, s, 4, Period * 2);
                float cinder = Noise.Value(u * Period * 12, v * Period * 12, s + 1, Period * 12);
                var c = Color.Lerp(Rgb(40, 38, 38), Rgb(84, 80, 78), tone);
                c = Color.Lerp(c, Rgb(120, 60, 36), Mathf.Clamp01((cinder - 0.9f) * 8f));
                return (c, tone);
            });
            layers[Mud] = Layer("Mud", 4f, 0.2f, 0.4f, (u, v, s) =>
            {
                float tone = Noise.Fbm(u * Period, v * Period, s, 4, Period);
                float wet = Noise.Fbm(u * Period * 2, v * Period * 2, s + 6, 3, Period * 2);
                var c = Color.Lerp(Rgb(58, 52, 34), Rgb(84, 82, 46), tone);
                c = Color.Lerp(c, Rgb(36, 34, 24), Mathf.Clamp01((wet - 0.55f) * 4f));
                return (c, tone);
            });
            layers[Desert] = Layer("Desert", 4f, 0.05f, 0.3f, (u, v, s) =>
            {
                float ripple = Mathf.Sin((u * Period * 2 + Noise.Fbm(u * Period, v * Period, s, 3, Period) * 3f) * Mathf.PI * 2f) * 0.5f + 0.5f;
                float tone = Noise.Fbm(u * Period, v * Period, s + 2, 4, Period);
                var c = Color.Lerp(Rgb(196, 140, 86), Rgb(226, 176, 116), tone * 0.6f + ripple * 0.4f);
                return (c, ripple);
            });
            return layers;
        }

        static Color Rgb(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);

        static TerrainLayer Layer(string name, float tile, float smoothness, float bump, Func<float, float, int, (Color col, float height)> paint)
        {
            int seed = name.GetHashCode() & 0xffff;   // only picks the look of the texture
            var height = new float[Size * Size];
            var albedo = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    var (c, h) = paint(x / (float)Size, y / (float)Size, seed);
                    height[y * Size + x] = h;
                    c.a = Mathf.Clamp01(0.5f + h * 0.6f);   // URP's terrain multiplies this by the layer's smoothness
                    albedo[y * Size + x] = c;
                }

            var col = new Texture2D(Size, Size, TextureFormat.RGBA32, true, false) { name = name, wrapMode = TextureWrapMode.Repeat, anisoLevel = 8 };
            col.SetPixels32(albedo);
            col.Apply(true, true);

            var nrm = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float hl = height[y * Size + (x + Size - 1) % Size], hr = height[y * Size + (x + 1) % Size];
                    float hd = height[((y + Size - 1) % Size) * Size + x], hu = height[((y + 1) % Size) * Size + x];
                    var n = new Vector3((hl - hr) * bump * 8f, (hd - hu) * bump * 8f, 1f).normalized;
                    nrm[y * Size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            var normal = new Texture2D(Size, Size, TextureFormat.RGBA32, true, true) { name = name + "_N", wrapMode = TextureWrapMode.Repeat, anisoLevel = 8 };
            normal.SetPixels32(nrm);
            normal.Apply(true, true);

            return new TerrainLayer
            {
                name = name,
                diffuseTexture = col,
                normalMapTexture = normal,
                normalScale = 1f,
                tileSize = new Vector2(tile, tile),
                smoothness = smoothness,
                smoothnessSource = TerrainLayerSmoothnessSource.ConstantOnly,
                metallic = 0f,
            };
        }
    }
}
