using UnityEngine;

namespace OgreFalls.World
{
    /// <summary>Deterministic value noise for the look of the world (not for game rules: those live in Core).</summary>
    static class Noise
    {
        public static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + seed * 1442695041;
                h = (h ^ (h >> 13)) * 1274126177;
                h ^= h >> 16;
                return (h & 0xffffff) / 16777215f;
            }
        }

        static float Smooth(float t) => t * t * (3f - 2f * t);

        /// <summary>Value noise, 0..1. With period > 0 it wraps every period units (for tileable textures).</summary>
        public static float Value(float x, float y, int seed, int period = 0)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = Smooth(x - x0), fy = Smooth(y - y0);
            int x1 = x0 + 1, y1 = y0 + 1;
            if (period > 0)
            {
                x0 = Mod(x0, period); x1 = Mod(x1, period); y0 = Mod(y0, period); y1 = Mod(y1, period);
            }
            float a = Hash(x0, y0, seed), b = Hash(x1, y0, seed), c = Hash(x0, y1, seed), d = Hash(x1, y1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        static int Mod(int a, int m) { int r = a % m; return r < 0 ? r + m : r; }

        /// <summary>Fractal noise, 0..1.</summary>
        public static float Fbm(float x, float y, int seed, int octaves = 4, int period = 0)
        {
            float sum = 0, amp = 0.5f, norm = 0;
            for (int i = 0; i < octaves; i++)
            {
                sum += Value(x, y, seed + i * 31, period) * amp;
                norm += amp;
                x *= 2; y *= 2; if (period > 0) period *= 2;
                amp *= 0.5f;
            }
            return sum / norm;
        }

        /// <summary>Ridged fractal noise, 0..1: sharp crests, for mountain ridges and rock cracks.</summary>
        public static float Ridged(float x, float y, int seed, int octaves = 4, int period = 0)
        {
            float sum = 0, amp = 0.5f, norm = 0;
            for (int i = 0; i < octaves; i++)
            {
                float n = 1f - Mathf.Abs(Value(x, y, seed + i * 57, period) * 2f - 1f);
                sum += n * n * amp;
                norm += amp;
                x *= 2; y *= 2; if (period > 0) period *= 2;
                amp *= 0.5f;
            }
            return sum / norm;
        }
    }
}
