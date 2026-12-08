using System;
using UnityEngine;

namespace OgreFalls.World
{
    /// <summary>
    /// The materials of rooms, caves and dungeons, painted in code: colour plus a normal map from the same height
    /// pattern, so planks, bricks, flagstones and rock catch the light. One texture repeat covers one unit (a tile).
    /// Stand-ins until real photo-scanned textures are added, like GroundTextures.
    /// </summary>
    static class Surfaces
    {
        // Material slots for LevelBuilder.
        public const int Planks = 0, Plaster = 1, Beam = 2, Ceiling = 3, Hearth = 4, Fire = 5, Brass = 6, Cloth = 7,
            Linen = 8, Books = 9, Steel = 10, Rug = 11, Bricks = 12, Flagstone = 13, Rock = 14, CaveFloor = 15,
            Crystal = 16, Iron = 17, DoorWood = 18, Dark = 19, Cracked = 20, Window = 21, Bottle = 22, CaveWater = 23, Count = 24;

        const int Size = 256;

        static Material[] cache;

        /// <summary>All the level materials; cave rock comes in ice for the Icewell, dungeon stone in black for the Isles.</summary>
        public static Material[] Make(GameMap m)
        {
            bool ice = m.Style == MapStyle.Cave && m.Place != null && m.Place.Continent == 2 && m.Place.Island == WorldGen.Rimeholm;
            bool obsidian = m.Style == MapStyle.Dungeon && m.Place != null && m.Place.Continent == 2 &&
                            (m.Place.Island == WorldGen.Cinderreach || m.Place.Island == WorldGen.Kharun);
            if (cache == null) cache = Base();
            var mats = (Material[])cache.Clone();
            if (ice)
            {
                mats[Rock] = Tinted(cache[Rock], new Color(0.62f, 0.78f, 0.92f), 0.75f);
                mats[CaveFloor] = Tinted(cache[CaveFloor], new Color(0.7f, 0.82f, 0.92f), 0.6f);
            }
            if (obsidian)
            {
                mats[Bricks] = Tinted(cache[Bricks], new Color(0.22f, 0.2f, 0.22f), 0.55f);
                mats[Flagstone] = Tinted(cache[Flagstone], new Color(0.26f, 0.23f, 0.23f), 0.4f);
                mats[Cracked] = Tinted(cache[Cracked], new Color(0.22f, 0.2f, 0.22f), 0.5f);
            }
            return mats;
        }

        static Material Tinted(Material m, Color c, float smooth)
        {
            var t = new Material(m) { name = m.name + " tinted" };
            t.SetColor("_BaseColor", c);
            t.SetFloat("_Smoothness", smooth);
            return t;
        }

        static Material[] Base()
        {
            var m = new Material[Count];
            m[Planks] = Make("Floor planks", Color.white, 0.25f, 1.5f, (u, v) =>
            {
                // Boards a fifth of a tile wide, butted end to end at random.
                float row = v * 5f, fr = row - Mathf.Floor(row);
                int r = Mathf.FloorToInt(row);
                float along = u * 2f + Noise.Hash(r, 0, 3), fa = along - Mathf.Floor(along);
                float grain = Noise.Fbm(u * 40f, v * 4f + r * 3f, 4, 3, 40);
                float tone = 0.75f + 0.3f * Noise.Hash(r, Mathf.FloorToInt(along), 4);
                float gap = Mathf.Min(Mathf.Min(fr, 1f - fr) * 30f, Mathf.Min(fa, 1f - fa) * 60f, 1f);
                var c = Color.Lerp(Rgb(98, 66, 40), Rgb(150, 106, 66), grain * 0.6f + 0.4f * tone - 0.2f) * Mathf.Lerp(0.35f, 1f, gap);
                return (c, gap * 0.8f + grain * 0.2f);
            });
            m[Plaster] = Make("Inside plaster", Color.white, 0.05f, 0.4f, (u, v) =>
            {
                float n = Noise.Fbm(u * 10f, v * 10f, 5, 4, 10);
                return (Color.Lerp(Rgb(200, 188, 164), Rgb(228, 218, 196), n), n);
            });
            m[Beam] = Make("Beams", Color.white, 0.15f, 0.8f, (u, v) =>
            {
                float g = Noise.Fbm(u * 3f, v * 36f, 6, 4, 3);
                return (Color.Lerp(Rgb(54, 36, 22), Rgb(92, 62, 38), g), g);
            });
            m[Ceiling] = Make("Ceiling boards", Color.white, 0.1f, 1f, (u, v) =>
            {
                float row = u * 4f, fr = row - Mathf.Floor(row);
                float g = Noise.Fbm(u * 4f, v * 30f, 7, 3, 4);
                float gap = Mathf.Min(Mathf.Min(fr, 1f - fr) * 25f, 1f);
                return (Color.Lerp(Rgb(70, 48, 30), Rgb(104, 72, 44), g) * Mathf.Lerp(0.4f, 1f, gap), gap);
            });
            m[Hearth] = Stones("Hearth stone", Rgb(122, 116, 108), Rgb(160, 152, 140), 3f, 0.2f, 8);
            m[Fire] = Lit("Fire", new Color(1f, 0.55f, 0.15f), 0f, new Color(8f, 3f, 0.6f));
            m[Brass] = Lit("Brass", new Color(0.8f, 0.62f, 0.25f), 0.7f, null, 0.9f);
            m[Cloth] = Make("Blanket", Color.white, 0.05f, 0.5f, (u, v) =>
            {
                float check = (Mathf.Floor(u * 8f) + Mathf.Floor(v * 8f)) % 2f;
                float weave = Noise.Value(u * 128f, v * 128f, 9, 128);
                return (Color.Lerp(Rgb(120, 34, 30), Rgb(150, 52, 40), check) * (0.85f + 0.15f * weave), weave);
            });
            m[Linen] = Make("Linen", Color.white, 0.05f, 0.3f, (u, v) =>
            {
                float n = Noise.Fbm(u * 16f, v * 16f, 10, 3, 16);
                return (Color.Lerp(Rgb(214, 208, 192), Rgb(236, 232, 220), n), n);
            });
            m[Books] = Make("Book spines", Color.white, 0.2f, 0.6f, (u, v) =>
            {
                int book = Mathf.FloorToInt(u * 24f);
                float h = Noise.Hash(book, 0, 11);
                var c = Color.HSVToRGB(h, 0.55f, 0.35f + 0.25f * Noise.Hash(book, 1, 11));
                float band = Mathf.Abs(v * 2f % 1f - 0.5f) < 0.04f ? 1f : 0f;   // gilt bands
                return (Color.Lerp(c, Rgb(200, 160, 70), band), 1f - Mathf.Abs(u * 24f % 1f - 0.5f));
            });
            m[Steel] = Lit("Steel", new Color(0.62f, 0.64f, 0.68f), 0.75f, null, 1f);
            m[Rug] = Make("Rug", Color.white, 0.02f, 0.4f, (u, v) =>
            {
                float bx = Mathf.Abs(u - 0.5f) * 2f, by = Mathf.Abs(v - 0.5f) * 2f, edge = Mathf.Max(bx, by);
                float pattern = Mathf.Sin(u * 40f) * Mathf.Sin(v * 40f) > 0.2f ? 1f : 0f;
                var c = edge > 0.85f ? Rgb(170, 130, 60) : edge > 0.75f ? Rgb(90, 30, 30) : Color.Lerp(Rgb(120, 40, 36), Rgb(150, 110, 60), pattern * 0.5f);
                return (c, Noise.Value(u * 128f, v * 128f, 12, 128));
            });
            m[Bricks] = Make("Dungeon bricks", Color.white, 0.12f, 2.2f, (u, v) =>
            {
                // Courses of rough blocks, three to a tile high and two across, the joints staggered.
                float row = v * 3f, fr = row - Mathf.Floor(row);
                int r = Mathf.FloorToInt(row);
                float col = u * 2f + (r % 2) * 0.5f, fc = col - Mathf.Floor(col);
                float mortar = Mathf.Min(Mathf.Min(fr, 1f - fr) * 14f, Mathf.Min(fc, 1f - fc) * 20f, 1f);
                float rough = Noise.Fbm(u * 24f, v * 24f, 13, 4, 24);
                float tone = Noise.Hash(Mathf.FloorToInt(col), r, 14);
                var c = Color.Lerp(Rgb(84, 80, 74), Rgb(128, 122, 112), tone * 0.6f + rough * 0.4f);
                c = Color.Lerp(Rgb(48, 44, 40), c, mortar);
                return (c, mortar * (0.75f + 0.25f * rough));
            });
            m[Flagstone] = Stones("Flagstones", Rgb(88, 84, 78), Rgb(126, 120, 110), 2f, 0.15f, 15);
            m[Rock] = Make("Cave rock", Color.white, 0.2f, 1.6f, (u, v) =>
            {
                float n = Noise.Fbm(u * 6f, v * 6f, 16, 5, 6), cracks = Noise.Ridged(u * 5f, v * 5f, 17, 4, 5);
                var c = Color.Lerp(Rgb(70, 64, 58), Rgb(118, 108, 96), n);
                c = Color.Lerp(c, Rgb(40, 36, 32), Mathf.Clamp01((cracks - 0.7f) * 3f));
                return (c, n * 0.7f + (1f - cracks) * 0.3f);
            });
            m[CaveFloor] = Make("Cave floor", Color.white, 0.15f, 0.6f, (u, v) =>
            {
                float n = Noise.Fbm(u * 8f, v * 8f, 18, 5, 8), grit = Noise.Value(u * 96f, v * 96f, 19, 96);
                var c = Color.Lerp(Rgb(66, 58, 50), Rgb(104, 94, 80), n * 0.8f + grit * 0.2f);
                return (c, n * 0.6f + grit * 0.4f);
            });
            m[Crystal] = Lit("Crystal", new Color(0.5f, 0.8f, 1f), 0.9f, new Color(0.6f, 1.6f, 3f));
            m[Iron] = Lit("Iron", new Color(0.2f, 0.2f, 0.21f), 0.45f, null, 0.8f);
            m[DoorWood] = Make("Door planks", Color.white, 0.15f, 1.2f, (u, v) =>
            {
                float col = u * 5f, fc = col - Mathf.Floor(col);
                float g = Noise.Fbm(u * 5f, v * 30f, 20, 3, 5);
                float gap = Mathf.Min(Mathf.Min(fc, 1f - fc) * 25f, 1f);
                return (Color.Lerp(Rgb(74, 48, 28), Rgb(112, 76, 44), g) * Mathf.Lerp(0.4f, 1f, gap), gap);
            });
            m[Dark] = Lit("Darkness", new Color(0.005f, 0.005f, 0.005f), 0f);
            m[Window] = Lit("Daylight", new Color(0.8f, 0.88f, 1f), 0.9f, new Color(1.3f, 1.45f, 1.7f));
            m[Bottle] = Lit("Bottle glass", new Color(0.12f, 0.3f, 0.14f), 0.92f);
            m[CaveWater] = Lit("Cave water", new Color(0.1f, 0.27f, 0.42f), 0.95f, new Color(0.02f, 0.06f, 0.1f));
            m[Cracked] = Make("Cracked wall", Color.white, 0.12f, 2.2f, (u, v) =>
            {
                // The dungeon bricks, with a crack running through them.
                float row = v * 3f, fr = row - Mathf.Floor(row);
                int r = Mathf.FloorToInt(row);
                float col = u * 2f + (r % 2) * 0.5f, fc = col - Mathf.Floor(col);
                float mortar = Mathf.Min(Mathf.Min(fr, 1f - fr) * 14f, Mathf.Min(fc, 1f - fc) * 20f, 1f);
                float crack = Mathf.Abs(u - 0.5f - (Noise.Fbm(v * 6f, 0.5f, 21, 3) - 0.5f) * 0.5f);
                var c = Color.Lerp(Rgb(48, 44, 40), Rgb(110, 104, 96), mortar);
                c = Color.Lerp(Rgb(20, 18, 16), c, Mathf.Clamp01(crack * 40f));
                return (c, mortar * Mathf.Clamp01(crack * 40f));
            });
            return m;
        }

        /// <summary>Irregular fitted stones (flagstones, a hearth): a cell pattern with mortar between.</summary>
        static Material Stones(string name, Color dark, Color light, float cells, float smooth, int seed) =>
            Make(name, Color.white, smooth, 1.8f, (u, v) =>
            {
                float d1 = float.MaxValue, d2 = float.MaxValue; int id = 0;
                float px = u * cells, pz = v * cells;
                int cx = Mathf.FloorToInt(px), cz = Mathf.FloorToInt(pz);
                for (int ox = -1; ox <= 1; ox++)
                    for (int oz = -1; oz <= 1; oz++)
                    {
                        int gx = cx + ox, gz = cz + oz;
                        int wx = ((gx % (int)cells) + (int)cells) % (int)cells, wz = ((gz % (int)cells) + (int)cells) % (int)cells;
                        float fx = gx + 0.2f + 0.6f * Noise.Hash(wx, wz, seed), fz = gz + 0.2f + 0.6f * Noise.Hash(wx, wz, seed + 1);
                        float d = (px - fx) * (px - fx) + (pz - fz) * (pz - fz);
                        if (d < d1) { d2 = d1; d1 = d; id = wx * 31 + wz; }
                        else if (d < d2) d2 = d;
                    }
                float edge = Mathf.Clamp01((Mathf.Sqrt(d2) - Mathf.Sqrt(d1)) * 7f);
                float rough = Noise.Fbm(u * 20f, v * 20f, seed + 2, 3, 20);
                var c = Color.Lerp(dark, light, Noise.Hash(id, 0, seed + 3) * 0.7f + rough * 0.3f);
                return (Color.Lerp(dark * 0.45f, c, edge), edge * (0.8f + 0.2f * rough));
            });

        static Color Rgb(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);

        static Material Lit(string name, Color c, float smooth, Color? emission = null, float metallic = 0f)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metallic);
            if (emission != null)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            return m;
        }

        /// <summary>A material from a painted tile: colour (sRGB) and a height for the normal map.</summary>
        static Material Make(string name, Color tint, float smooth, float bump, Func<float, float, (Color col, float height)> paint)
        {
            var height = new float[Size * Size];
            var albedo = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    var (c, h) = paint(x / (float)Size, y / (float)Size);
                    height[y * Size + x] = h;
                    c.a = 1f;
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
                    var n = new Vector3((hl - hr) * bump * 4f, (hd - hu) * bump * 4f, 1f).normalized;
                    nrm[y * Size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            var normal = new Texture2D(Size, Size, TextureFormat.RGBA32, true, true) { name = name + "_N", wrapMode = TextureWrapMode.Repeat, anisoLevel = 8 };
            normal.SetPixels32(nrm);
            normal.Apply(true, true);

            var m = Lit(name, tint, smooth);
            m.SetTexture("_BaseMap", col);
            m.SetTexture("_BumpMap", normal);
            m.SetFloat("_BumpScale", 1f);
            m.EnableKeyword("_NORMALMAP");
            return m;
        }
    }
}
