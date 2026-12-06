using UnityEngine;

namespace OgreFalls.World
{
    /// <summary>
    /// The crosshair: four white strokes round a gap and a centre dot, each edged in black so it shows on snow, in a
    /// dark cave and anywhere between. On a foe (Player.Aimed, which your arrows, Firebolt and fire scrolls go to) it
    /// turns red, corner brackets close round the foe, and its name, level and health show under the crosshair.
    /// </summary>
    public sealed partial class Player
    {
        static readonly Color AimWhite = new Color(1f, 1f, 1f, 0.95f), AimRed = new Color(1f, 0.25f, 0.2f, 1f), AimEdge = new Color(0f, 0f, 0f, 0.85f);
        GUIStyle aimStyle;

        /// <summary>A filled rectangle with a black edge <paramref name="e"/> pixels wide all round.</summary>
        static void EdgedBar(Rect r, Color c, float e)
        {
            GUI.color = AimEdge;
            GUI.DrawTexture(new Rect(r.x - e, r.y - e, r.width + e * 2, r.height + e * 2), Texture2D.whiteTexture);
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
        }

        void DrawCrosshair()
        {
            float u = Mathf.Max(1f, Screen.height / 540f);   // scales with the screen: 1 at 540 lines, 2 at 1080
            float len = 9f * u, gap = 5f * u, thick = Mathf.Round(2f * u), e = Mathf.Max(1f, Mathf.Round(u));
            var c = new Vector2(Mathf.Round(Screen.width / 2f), Mathf.Round(Screen.height / 2f));
            var foe = Aimed;
            var col = foe != null ? AimRed : AimWhite;
            float half = thick / 2f;

            EdgedBar(new Rect(c.x - gap - len, c.y - half, len, thick), col, e);   // left
            EdgedBar(new Rect(c.x + gap, c.y - half, len, thick), col, e);         // right
            EdgedBar(new Rect(c.x - half, c.y - gap - len, thick, len), col, e);   // up
            EdgedBar(new Rect(c.x - half, c.y + gap, thick, len), col, e);         // down
            EdgedBar(new Rect(c.x - half, c.y - half, thick, thick), col, e);      // the dot

            if (foe != null && life != null && cam != null)
            {
                // Brackets round the foe itself, wherever the aiming help found it.
                var foot = cam.WorldToScreenPoint(life.ChestOf(foe) - Vector3.up * Mathf.Max(0.2f, foe.Def.Size * 0.5f));
                var head = cam.WorldToScreenPoint(life.ChestOf(foe) + Vector3.up * Mathf.Max(0.2f, foe.Def.Size * 0.5f));
                if (foot.z > 0f && head.z > 0f)
                {
                    float h = Mathf.Clamp(Mathf.Abs(head.y - foot.y), 34f * u, Screen.height * 0.6f), w = h * 0.75f;
                    float mx = (head.x + foot.x) / 2f, my = Screen.height - (head.y + foot.y) / 2f;
                    float x0 = mx - w / 2f, x1 = mx + w / 2f, y0 = my - h / 2f, y1 = my + h / 2f, arm = Mathf.Max(6f * u, h * 0.2f);
                    foreach (var (x, sx) in new[] { (x0, 1f), (x1, -1f) })
                        foreach (var (y, sy) in new[] { (y0, 1f), (y1, -1f) })
                        {
                            EdgedBar(new Rect(sx > 0 ? x : x - arm, y - half, arm, thick), AimRed, e);
                            EdgedBar(new Rect(x - half, sy > 0 ? y : y - arm, thick, arm), AimRed, e);
                        }
                }

                // Its name, level and health, just under the crosshair.
                GUI.color = Color.white;   // GUI.color tints text too
                aimStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                aimStyle.fontSize = Mathf.Max(13, Screen.height / 55);
                float ty = c.y + gap + len + 6f * u, bw = 90f * u, bh = Mathf.Max(4f, 5f * u);
                string name = foe.Name ?? "";
                string label = $"{(name.Length > 0 ? char.ToUpperInvariant(name[0]) + name.Substring(1) : name)}  (level {foe.Level})";
                var lr = new Rect(c.x - 200f, ty, 400f, aimStyle.fontSize * 1.5f);
                aimStyle.normal.textColor = AimEdge;
                foreach (var d in new[] { new Vector2(-1, 0), new Vector2(1, 0), new Vector2(0, -1), new Vector2(0, 1) })
                    GUI.Label(new Rect(lr.x + d.x * e, lr.y + d.y * e, lr.width, lr.height), label, aimStyle);
                aimStyle.normal.textColor = Color.white;
                GUI.Label(lr, label, aimStyle);
                var bar = new Rect(c.x - bw / 2f, lr.yMax + 2f * u, bw, bh);
                EdgedBar(bar, new Color(0.25f, 0.05f, 0.05f, 0.9f), e);
                GUI.color = AimRed;
                GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(foe.Hp / (float)Mathf.Max(1, foe.MaxHp)), bar.height), Texture2D.whiteTexture);
            }
            GUI.color = Color.white;
        }
    }
}
