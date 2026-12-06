using UnityEngine;

namespace OgreFalls.World
{
    /// <summary>Makes a light waver like a flame (torches, the fireplace, candles).</summary>
    public sealed class Flicker : MonoBehaviour
    {
        public float baseIntensity = 1f;
        [Range(0f, 1f)] public float amount = 0.18f;
        public float speed = 8f;
        float seed;
        Light lamp;

        void Awake()
        {
            lamp = GetComponent<Light>();
            seed = Random.Range(0f, 500f);
        }

        void Update()
        {
            if (lamp == null) return;
            float t = Time.time * speed;
            float n = Mathf.PerlinNoise(t, seed) * 0.65f + Mathf.PerlinNoise(t * 2.7f, seed + 31f) * 0.35f;
            lamp.intensity = baseIntensity * (1f + amount * (n * 2f - 1f));
        }
    }
}
