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
        public readonly List<string> Lines = new List<string>();
        /// <summary>Each choice and what it does; a null action just closes the box.</summary>
        public readonly List<(string Label, Action Act)> Options = new List<(string, Action)>();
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
            if ((kb != null && kb.escapeKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame)) { Close(); return true; }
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

        public void Draw(int fontSize)
        {
            var d = Open;
            if (d == null) return;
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
            float inner = w - pad * 2f;
            float h = pad + title.CalcHeight(new GUIContent(d.Title), inner) + pad * 0.5f;
            foreach (var l in d.Lines) h += line.CalcHeight(new GUIContent(l), inner) + 2f;
            float bh = fontSize * 1.9f;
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
