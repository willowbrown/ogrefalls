using System.Collections.Generic;
using UnityEngine;

namespace OgreFalls.World
{
    /// <summary>
    /// How creatures take a blow and how they die: a hit makes them flinch back and flash red; a killing blow topples
    /// them over, and after a moment they sink into the ground and are gone (the raylib game's death fade, in 3D).
    /// </summary>
    sealed partial class Inhabitants
    {
        sealed class Falling { public CharacterFigure Fig; public GameObject Stand; public float Age, Side, Size; public Vector3 Foot, Scale; public Quaternion Rot; }
        readonly List<Falling> falls = new List<Falling>();
        const float FallSecs = 0.55f, LieSecs = 1.4f, SinkSecs = 1.1f;

        /// <summary>For tests: how many slain creatures are still falling or sinking.</summary>
        internal int Falls => falls.Count;

        /// <summary>A hit: leans the figure back and tints it red for a moment. k runs from 1 (just hit) to 0.</summary>
        static void Flinch(CharacterFigure fig, GameObject stand, float k, float yaw)
        {
            if (k <= 0f) { fig?.Flash(0f); return; }
            float kick = Mathf.Sin(k * Mathf.PI) * (0.5f + 0.5f * k);   // snaps back, then settles
            var t = fig != null ? fig.Root.transform : stand != null ? stand.transform : null;
            if (t != null)
            {
                var back = Quaternion.Euler(0f, yaw, 0f) * Vector3.back;
                t.position += back * 0.08f * kick;
                t.rotation = Quaternion.AngleAxis(-12f * kick, Quaternion.Euler(0f, yaw, 0f) * Vector3.right) * t.rotation;
            }
            fig?.Flash(k);
        }

        /// <summary>Starts a slain creature's fall; its figure is no longer the foe's.</summary>
        void Fall(Foe f)
        {
            if (f.Fig == null && f.Stand == null) return;
            var t = f.Fig != null ? f.Fig.Root.transform : f.Stand.transform;
            falls.Add(new Falling
            {
                Fig = f.Fig, Stand = f.Stand, Foot = t.position, Rot = t.rotation, Size = f.E.Def.Size,
                Side = (f.Seed & 1) == 0 ? 1f : -1f,
                Scale = f.Stand != null ? f.Stand.transform.localScale : Vector3.one,
            });
            f.Fig?.Flash(1f);
            f.Fig = null; f.Stand = null;
        }

        void UpdateFalls(float dt)
        {
            for (int i = falls.Count - 1; i >= 0; i--)
            {
                var d = falls[i];
                d.Age += dt;
                if (d.Age >= FallSecs + LieSecs + SinkSecs)
                {
                    d.Fig?.Destroy();
                    if (d.Stand != null) { if (Application.isPlaying) Object.Destroy(d.Stand); else Object.DestroyImmediate(d.Stand); }
                    falls.RemoveAt(i);
                    continue;
                }
                float k = Mathf.Clamp01(d.Age / FallSecs);
                float fall = k * k;   // gathers speed as it goes over
                float bounce = d.Age > FallSecs && d.Age < FallSecs + 0.25f ? Mathf.Sin((d.Age - FallSecs) / 0.25f * Mathf.PI) * 4f : 0f;
                float sink = Mathf.Clamp01((d.Age - FallSecs - LieSecs) / SinkSecs);
                if (d.Fig != null)
                {
                    var side = d.Rot * Vector3.forward;
                    var rot = Quaternion.AngleAxis((86f * fall - bounce) * d.Side, side) * d.Rot;
                    float lift = d.Size * 0.12f * Mathf.Sin(k * Mathf.PI) * (1f - k);
                    d.Fig.Root.transform.SetPositionAndRotation(d.Foot + Vector3.up * (lift - sink * d.Size * 0.7f), rot);
                    d.Fig.Flash(Mathf.Max(0f, 1f - d.Age / 0.35f));
                    d.Fig.Animate(0f, dt);
                }
                if (d.Stand != null)   // a still thing (a crystal, a totem): it crumbles and shrinks away
                    d.Stand.transform.localScale = d.Scale * Mathf.Max(0.01f, 1f - Mathf.Max(k * 0.3f, sink));
            }
        }
    }
}
