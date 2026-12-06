using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OgreFalls.World
{
    /// <summary>A box of text with numbered choices (the raylib game's Dialog): the inn, shops, the bag.</summary>
    sealed class Dialog
    {
        public string Title = "";
        /// <summary>The world stands still while this is open (the title, pause and death screens).</summary>
        public bool Pauses;
        /// <summary>A full-screen box with a big title (the victory screens). Esc doesn't close it.</summary>
        public bool Big;
        public readonly List<string> Lines = new List<string>();
        /// <summary>Each choice and what it does; a null action just closes the box.</summary>
        public readonly List<(string Label, Action Act)> Options = new List<(string, Action)>();
        /// <summary>The bag's slots, drawn as a grid of icons above the choices (GameBag.cs). Click one to use it.</summary>
        public readonly List<GridCell> Grid = new List<GridCell>();
        public int GridCols = 16;
    }

    /// <summary>One bag slot: what's in it, how many, what clicking it does, and a glow (null: none) or a
    /// part-filled shade (a scroll still recovering, 0-1).</summary>
    sealed class GridCell
    {
        public string Name, Info; public Texture2D Icon; public int Count; public Action Act; public Color? Glow; public float Shade;
        public GridCell(string name, string info, Texture2D icon, int count = 1, Action act = null, Color? glow = null, float shade = 0f)
        { Name = name; Info = info; Icon = icon; Count = count; Act = act; Glow = glow; Shade = shade; }
    }

    /// <summary>
    /// Shows one dialog at a time in the middle of the screen and takes the choice: 1-9 and 0, a click, or the
    /// controller (d-pad and south; east closes). Esc always closes.
    /// </summary>
    sealed class DialogBox
    {
        public Dialog Open;
        int cursor;
        GUIStyle title, line, button;

        public void Show(Dialog d) { Open = d; cursor = 0; }
        public void Close() => Open = null;

        /// <summary>Takes the keys and buttons for this frame; true if a dialog is open.</summary>
        public bool Input(Keyboard kb, Gamepad pad)
        {
            var d = Open;
            if (d == null) return false;
            if (!d.Big && ((kb != null && kb.escapeKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame))) { Close(); return true; }
            if (kb != null)
                for (int i = 0; i < 10 && i < d.Options.Count; i++)
                {
                    var key = i < 9 ? Key.Digit1 + i : Key.Digit0;
                    var pkey = i < 9 ? Key.Numpad1 + i : Key.Numpad0;
                    if (kb[key].wasPressedThisFrame || kb[pkey].wasPressedThisFrame) { Choose(i); return true; }
                }
            if (pad != null)
            {
                if (pad.dpad.down.wasPressedThisFrame) cursor = (cursor + 1) % Math.Max(1, d.Options.Count);
                if (pad.dpad.up.wasPressedThisFrame) cursor = (cursor + d.Options.Count - 1) % Math.Max(1, d.Options.Count);
                if (pad.buttonSouth.wasPressedThisFrame && d.Options.Count > 0) { Choose(cursor); return true; }
            }
            if (kb != null && (kb.downArrowKey.wasPressedThisFrame)) cursor = (cursor + 1) % Math.Max(1, d.Options.Count);
            if (kb != null && (kb.upArrowKey.wasPressedThisFrame)) cursor = (cursor + d.Options.Count - 1) % Math.Max(1, d.Options.Count);
            if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) && d.Options.Count > 0) { Choose(cursor); return true; }
            return true;
        }

        /// <summary>Picks a choice: the box closes, then the choice runs (and may open the next box).</summary>
        public void Choose(int i)
        {
            var d = Open;
            if (d == null || i < 0 || i >= d.Options.Count) return;
            Open = null;
            d.Options[i].Act?.Invoke();
        }


        /// <summary>The bag's grid: one square per slot, the icon and its count; hovering shows what it is. True if a
        /// click ran a slot's action (the box may have changed).</summary>
        bool DrawGrid(Dialog d, float x0, ref float y, float cell, float inner, int fontSize)
        {
            GridCell hover = null;
            var mouse = Event.current.mousePosition;
            count ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.LowerRight, fontStyle = FontStyle.Bold };
            count.fontSize = Mathf.Max(9, Mathf.RoundToInt(cell * 0.32f));
            for (int i = 0; i < d.Grid.Count; i++)
            {
                var c = d.Grid[i];
                var r = new Rect(x0 + (i % d.GridCols) * (cell + 3f), y + (i / d.GridCols) * (cell + 3f), cell, cell);
                bool over = r.Contains(mouse);
                if (over) hover = c;
                GUI.color = c.Glow is Color g ? new Color(g.r, g.g, g.b, 0.45f) : over ? new Color(0.35f, 0.3f, 0.22f, 1f) : new Color(0.16f, 0.13f, 0.1f, 1f);
                GUI.DrawTexture(r, Texture2D.whiteTexture);
                GUI.color = Color.white;
                if (c.Icon != null) GUI.DrawTexture(new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4), c.Icon, ScaleMode.ScaleToFit);
                if (c.Shade > 0f)
                {
                    GUI.color = new Color(0f, 0f, 0f, 0.6f);
                    GUI.DrawTexture(new Rect(r.x, r.y, r.width, r.height * c.Shade), Texture2D.whiteTexture);
                    GUI.color = Color.white;
                }
                if (c.Count > 1)
                {
                    count.normal.textColor = Color.black;
                    GUI.Label(new Rect(r.x + 1, r.y + 1, r.width - 2, r.height - 1), c.Count.ToString(), count);
                    count.normal.textColor = Color.white;
                    GUI.Label(new Rect(r.x, r.y, r.width - 3, r.height - 2), c.Count.ToString(), count);
                }
                if (c.Act != null && Event.current.type == EventType.MouseDown && Event.current.button == 0 && over)
                {
                    Event.current.Use();
                    Open = null;
                    c.Act();
                    return true;
                }
            }
            int rows = (d.Grid.Count + d.GridCols - 1) / d.GridCols;
            y += rows * (cell + 3f) + 4f;
            string tip = hover == null ? "Point at a slot to see what's in it; click to use it." : hover.Info == "" ? hover.Name : $"{hover.Name}:  {hover.Info}";
            float th = line.CalcHeight(new GUIContent(tip), inner);
            var was = line.normal.textColor;
            line.normal.textColor = hover == null ? new Color(0.6f, 0.58f, 0.52f) : new Color(1f, 0.88f, 0.55f);
            GUI.Label(new Rect(x0, y, inner, th), tip, line);
            line.normal.textColor = was;
            y += fontSize * 2.6f - 4f;
            return false;
        }
        GUIStyle count;

        public void Draw(int fontSize)
        {
            var d = Open;
            if (d == null) return;
            if (d.Big)
            {
                GUI.color = new Color(0f, 0f, 0f, 0.7f);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
            if (title == null)
            {
                title = new GUIStyle(GUI.skin.label) { fontSize = fontSize + 4, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter, wordWrap = true };
                title.normal.textColor = new Color(1f, 0.85f, 0.45f);
                line = new GUIStyle(GUI.skin.label) { fontSize = fontSize, wordWrap = true };
                line.normal.textColor = new Color(0.93f, 0.9f, 0.82f);
                button = new GUIStyle(GUI.skin.button) { fontSize = fontSize, alignment = TextAnchor.MiddleLeft, wordWrap = false };
                button.padding.left = fontSize;
            }
            float w = Mathf.Min(Screen.width * 0.86f, fontSize * 44f), pad = fontSize;
            title.fontSize = d.Big ? fontSize * 2 + 8 : fontSize + 4;
            float inner = w - pad * 2f;
            float h = pad + title.CalcHeight(new GUIContent(d.Title), inner) + pad * 0.5f;
            foreach (var l in d.Lines) h += line.CalcHeight(new GUIContent(l), inner) + 2f;
            float bh = fontSize * 1.9f;
            float cell = 0f; int rows = 0;
            if (d.Grid.Count > 0)
            {
                cell = Mathf.Floor((inner - (d.GridCols - 1) * 3f) / d.GridCols);
                rows = (d.Grid.Count + d.GridCols - 1) / d.GridCols;
                h += rows * (cell + 3f) + fontSize * 2.6f;
            }
            h += pad * 0.5f + d.Options.Count * (bh + 4f) + pad;
            var box = new Rect((Screen.width - w) / 2f, Mathf.Max(8f, (Screen.height - h) / 2f), w, h);

            GUI.color = new Color(0.07f, 0.05f, 0.04f, 0.92f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = new Color(0.65f, 0.5f, 0.25f, 1f);
            GUI.DrawTexture(new Rect(box.x, box.y, box.width, 2), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(box.x, box.yMax - 2, box.width, 2), Texture2D.whiteTexture);
            GUI.color = Color.white;

            float y = box.y + pad;
            float th = title.CalcHeight(new GUIContent(d.Title), inner);
            GUI.Label(new Rect(box.x + pad, y, inner, th), d.Title, title);
            y += th + pad * 0.5f;
            foreach (var l in d.Lines)
            {
                float lh = line.CalcHeight(new GUIContent(l), inner);
                GUI.Label(new Rect(box.x + pad, y, inner, lh), l, line);
                y += lh + 2f;
            }
            if (d.Grid.Count > 0 && DrawGrid(d, box.x + pad, ref y, cell, inner, fontSize)) return;
            y += pad * 0.5f;
            for (int i = 0; i < d.Options.Count; i++)
            {
                string key = i < 9 ? (i + 1).ToString() : i == 9 ? "0" : " ";
                if (i == cursor) GUI.color = new Color(1f, 0.92f, 0.7f);
                if (GUI.Button(new Rect(box.x + pad, y, inner, bh), $"{key}.  {d.Options[i].Label}", button)) { GUI.color = Color.white; Choose(i); return; }
                GUI.color = Color.white;
                y += bh + 4f;
            }
        }
    }
}
