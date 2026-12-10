using System;
using System.Collections.Generic;
using UnityEngine;

namespace OgreFalls.World
{
    /// <summary>
    /// The map (GameUi.DrawMinimap): M shows it in the corner, M again makes it big, M again hides it; [ and ] zoom.
    /// Only what you've seen is drawn (GamePlay.UpdateExplored, saved with your game), plus the places townsfolk have
    /// told you about. The place they sent you to blinks in gold; creatures you can see are red (bosses orange), your
    /// companions green, and the yellow arrow is you, pointing where you look. The world map shows one part at a
    /// time: the two old lands, or the Shattered Isles when you're there.
    /// </summary>
    sealed class MapView
    {
        static readonly int[] Zooms = { 2, 3, 4, 5, 6, 8, 10, 12, 14, 16, 20, 24 };
        public int Mode = 1;   // 0 hidden, 1 in the corner, 2 big
        readonly int[] zoom = { 4, 4 };
        Texture2D tex;
        GameMap texFor;
        bool dirty;
        GUIStyle label, arrow, islet, taskLabel;

        bool fitBig;

        public void Cycle() { Mode = (Mode + 1) % 3; if (Mode == 2) fitBig = true; }
        public void Zoom(int steps) { int s = Mode == 2 ? 1 : 0; zoom[s] = Mathf.Clamp(zoom[s] + steps, 0, Zooms.Length - 1); }

        /// <summary>Marks what you can see from where you stand (GamePlay.UpdateExplored).</summary>
        public void Explore(GameMap map, int px, int pz, int sightBonus)
        {
            int r = map.Key == "world" ? 8 : map.Style == MapStyle.Cave || map.Style == MapStyle.Dungeon ? 6 + sightBonus : 12;
            bool needSight = map.Key != "world";
            for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    int x = px + dx, z = pz + dz;
                    if (!map.In(x, z) || map.Explored[x, z] || dx * dx + dz * dz > r * r) continue;
                    if (needSight && !map.LineOfSight(px, pz, x, z)) continue;
                    map.Explored[x, z] = true;
                    if (map == texFor && tex != null) tex.SetPixel(x, map.H - 1 - z, Colour(map.T[x, z]));
                    dirty = true;
                }
        }

        /// <summary>A square changed (a trap found): its colour on the map, if you've seen it.</summary>
        public void TileChanged(GameMap map, int x, int z)
        {
            if (map != texFor || tex == null || !map.Explored[x, z]) return;
            tex.SetPixel(x, map.H - 1 - z, Colour(map.T[x, z]));
            dirty = true;
        }

        static Color32 C(byte r, byte g, byte b) => new Color32(r, g, b, 255);

        static Color32 Colour(Tile t) => t switch
        {
            Tile.Ocean => C(28, 56, 112),
            Tile.Water => C(60, 110, 180),
            Tile.Grass => C(80, 140, 60),
            Tile.Forest => C(38, 92, 44),
            Tile.Sand => C(204, 188, 132),
            Tile.Swamp => C(78, 92, 60),
            Tile.Desert => C(214, 176, 110),
            Tile.Snow => C(232, 238, 246),
            Tile.Tundra => C(128, 130, 92),
            Tile.Jungle => C(28, 110, 48),
            Tile.Ash => C(78, 72, 70),
            Tile.Lava => C(240, 110, 30),
            Tile.Volcano => C(60, 40, 36),
            Tile.Mountain => C(124, 118, 112),
            Tile.Road => C(160, 128, 84),
            Tile.Bridge or Tile.Dock => C(130, 90, 50),
            Tile.TownSite or Tile.CaveSite or Tile.DungeonSite => C(250, 222, 90),
            Tile.Cobble => C(140, 135, 125),
            Tile.TownWall => C(96, 64, 38),
            Tile.HouseWall => C(186, 90, 62),
            Tile.HouseDoor or Tile.TownGate or Tile.ExitDoor => C(240, 200, 90),
            Tile.TownTree => C(46, 100, 50),
            Tile.WoodFloor => C(150, 105, 65),
            Tile.Plaster => C(200, 185, 160),
            Tile.CaveFloor => C(124, 108, 92),
            Tile.CaveWall => C(66, 56, 48),
            Tile.DungeonFloor or Tile.TrapHidden => C(132, 126, 118),
            Tile.Door or Tile.DoorOpen => C(185, 115, 50),
            Tile.TrapShown => C(170, 50, 45),
            Tile.StairsUp or Tile.StairsDown => C(245, 200, 70),
            _ => C(80, 70, 60),
        };

        void Build(GameMap map)
        {
            if (tex == null || tex.width != map.W || tex.height != map.H)
            {
                if (tex != null) UnityEngine.Object.Destroy(tex);
                tex = new Texture2D(map.W, map.H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            }
            var px = new Color32[map.W * map.H];
            for (int z = 0; z < map.H; z++)
                for (int x = 0; x < map.W; x++)
                    px[(map.H - 1 - z) * map.W + x] = map.Explored[x, z] ? Colour(map.T[x, z]) : new Color32(0, 0, 0, 0);
            tex.SetPixels32(px);
            tex.Apply();
            texFor = map;
            dirty = false;
        }

        /// <summary>For tests: the map of what you've seen, as a picture (one pixel a square).</summary>
        internal Texture2D Picture(GameMap map) { if (map != texFor) Build(map); else if (dirty) { tex.Apply(); dirty = false; } return tex; }

        public struct Marks
        {
            public IEnumerable<Place> Places;   // the world's places you know
            public Place Goal;                  // the one townsfolk sent you to, or null
            public List<(int x, int z)> Hunt;   // the creatures your open hunting tasks name, wherever they are on the land
            public List<(Place Where, string Line, bool Ready)> Tasks;  // your open tasks: where to go (null in the wilds), and what to do
            public IEnumerable<(int x, int z, bool boss)> Foes;
            public IEnumerable<(int x, int z)> Party;
        }

        /// <summary>Draws the map (call from OnGUI). You stand at <paramref name="you"/>, looking along <paramref name="yaw"/>.</summary>
        public void Draw(GameMap map, Vector2 you, float yaw, Marks marks, float scale)
        {
            if (Mode == 0 || map == null || map.Explored == null) return;
            if (map != texFor) Build(map);
            else if (dirty) { tex.Apply(); dirty = false; }
            bool big = Mode == 2;
            int px = Mathf.RoundToInt(you.x), pz = Mathf.RoundToInt(you.y);
            int xs = 0, xe = map.W;
            bool world = map.Key == "world";
            if (world) { bool isles = WorldGen.ContinentOf(px) == 2; xs = isles ? WorldGen.MainW : 0; xe = isles ? map.W : WorldGen.MainW; }

            float maxW = big ? Screen.width - 120 * scale : 420 * scale, maxH = big ? Screen.height - 186 * scale : 300 * scale;
            // Opening the big map zooms it so the whole land fills the window (zoom with [ and ] after that).
            if (big && fitBig)
            {
                fitBig = false;
                int best = 0;
                for (int i = 0; i < Zooms.Length; i++)
                    if (Zooms[i] * scale * (xe - xs) <= maxW && Zooms[i] * scale * map.H <= maxH) best = i;
                zoom[1] = best;
            }
            float cs = Zooms[zoom[big ? 1 : 0]] * scale;
            float vw = Mathf.Min(maxW, (xe - xs) * cs), vh = Mathf.Min(maxH, map.H * cs);
            float wx = big ? (Screen.width - vw) / 2f : Screen.width - vw - 14 * scale, wy = big ? 60 * scale : 54 * scale;
            float camX = Mathf.Clamp(you.x + 0.5f - vw / 2f / cs, xs, xe - vw / cs);
            float camZ = Mathf.Clamp(you.y + 0.5f - vh / 2f / cs, 0, map.H - vh / cs);

            var frame = new Rect(wx - 5, wy - 5, vw + 10, vh + 10);
            Fill(frame, new Color(0f, 0f, 0f, big ? 0.78f : 0.66f));
            Fill(new Rect(frame.x, frame.y, frame.width, 1), new Color(0.55f, 0.43f, 0.27f, 0.8f));
            Fill(new Rect(frame.x, frame.yMax - 1, frame.width, 1), new Color(0.55f, 0.43f, 0.27f, 0.8f));
            var uv = new Rect(camX / map.W, 1f - (camZ + vh / cs) / map.H, vw / cs / map.W, vh / cs / map.H);
            GUI.DrawTextureWithTexCoords(new Rect(wx, wy, vw, vh), tex, uv);

            Rect Cell(float x, float z, float grow = 0f) => new Rect(wx + (x - camX) * cs - grow, wy + (z - camZ) * cs - grow, cs + grow * 2, cs + grow * 2);
            bool InView(float x, float z) => x + 1 >= camX && x <= camX + vw / cs && z + 1 >= camZ && z <= camZ + vh / cs;
            void Dot(float x, float z, Color c, float grow = 0f)
            {
                if (!InView(x, z)) return;
                var r = Cell(x, z, grow);
                r = Rect.MinMaxRect(Mathf.Max(r.xMin, wx), Mathf.Max(r.yMin, wy), Mathf.Min(r.xMax, wx + vw), Mathf.Min(r.yMax, wy + vh));
                if (r.width > 0 && r.height > 0) Fill(r, c);
            }

            float mark = Mathf.Max(1f, cs / 3f);
            if (world && marks.Places != null)
                foreach (var p in marks.Places)
                    if (p.X >= xs && p.X < xe) Dot(p.X, p.Z, p.Kind == PlaceKind.Town ? Color.white : new Color(1f, 0.6f, 0.2f), mark);
            if (world && marks.Goal is Place goal && goal.X >= xs && goal.X < xe && InView(goal.X, goal.Z) && (int)(Time.unscaledTime * 2.5f) % 2 == 0)
            {
                var r = Cell(goal.X, goal.Z, 5f);
                var gold = new Color(1f, 0.82f, 0.3f);
                Fill(new Rect(r.x, r.y, r.width, 2), gold); Fill(new Rect(r.x, r.yMax - 2, r.width, 2), gold);
                Fill(new Rect(r.x, r.y, 2, r.height), gold); Fill(new Rect(r.xMax - 2, r.y, 2, r.height), gold);
            }
            // Each open task: a cyan ring on the place to go to (green once it's done and you should go back), named on the big map.
            if (world && marks.Tasks != null)
                foreach (var (at, line, ready) in marks.Tasks)
                {
                    if (at == null || at.X < xs || at.X >= xe || !InView(at.X, at.Z)) continue;
                    var r = Cell(at.X, at.Z, mark + 3f);
                    var ring = ready ? new Color(0.45f, 0.95f, 0.4f) : new Color(0.3f, 0.9f, 1f);
                    Fill(new Rect(r.x, r.y, r.width, 2), ring); Fill(new Rect(r.x, r.yMax - 2, r.width, 2), ring);
                    Fill(new Rect(r.x, r.y, 2, r.height), ring); Fill(new Rect(r.xMax - 2, r.y, 2, r.height), ring);
                    if (big)
                    {
                        taskLabel ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter };
                        taskLabel.fontSize = Mathf.RoundToInt(13 * scale);
                        string title = (ready ? "Return: " : "") + line.Split(':')[0];
                        var lr = new Rect(r.center.x - 150, r.yMax + 1, 300, taskLabel.fontSize * 1.5f);
                        taskLabel.normal.textColor = new Color(0, 0, 0, 0.9f);
                        GUI.Label(new Rect(lr.x + 1, lr.y + 1, lr.width, lr.height), title, taskLabel);
                        taskLabel.normal.textColor = ring;
                        GUI.Label(lr, title, taskLabel);
                    }
                }
            if (big && world && marks.Tasks != null && marks.Tasks.Count > 0)
            {
                // And a list of every task along the bottom of the map, including those in the wilds, which have no one place.
                taskLabel ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter };
                var listStyle = new GUIStyle(taskLabel) { alignment = TextAnchor.LowerLeft, fontSize = Mathf.RoundToInt(13 * scale) };
                float lh = listStyle.fontSize * 1.45f, ly0 = wy + vh - lh * marks.Tasks.Count - 6;
                Fill(new Rect(wx, ly0 - 4, Mathf.Min(vw, 560 * scale), lh * marks.Tasks.Count + 10), new Color(0f, 0f, 0f, 0.6f));
                for (int i = 0; i < marks.Tasks.Count; i++)
                {
                    var (at, line, ready) = marks.Tasks[i];
                    string text = $"{(at == null ? "In the wilds" : at.Name)}: {line}";
                    var lr = new Rect(wx + 6, ly0 + i * lh, vw - 12, lh);
                    listStyle.normal.textColor = new Color(0, 0, 0, 0.9f);
                    GUI.Label(new Rect(lr.x + 1, lr.y + 1, lr.width, lr.height), text, listStyle);
                    listStyle.normal.textColor = ready ? new Color(0.45f, 0.95f, 0.4f) : new Color(0.3f, 0.9f, 1f);
                    GUI.Label(lr, text, listStyle);
                }
            }
            // The creatures a hunting task is after: a cyan square on each, so you can see where to go (red dots show over them once seen).
            if (world && marks.Hunt != null)
                foreach (var (x, z) in marks.Hunt)
                    if (x >= xs && x < xe) Dot(x, z, new Color(0.3f, 0.9f, 1f), mark * 1.4f);
            if (marks.Foes != null) foreach (var (x, z, boss) in marks.Foes) Dot(x, z, boss ? new Color(1f, 0.6f, 0.2f) : new Color(0.9f, 0.2f, 0.2f));
            if (marks.Party != null) foreach (var (x, z) in marks.Party) Dot(x, z, new Color(0.47f, 0.9f, 0.47f));

            // Names: every place on the big map, just the towns on the small one.
            if (world && (!big || cs >= 4) && marks.Places != null)
            {
                label ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
                label.fontSize = Mathf.RoundToInt((big ? 14 : 12) * scale);
                foreach (var p in marks.Places)
                {
                    if (p.X < xs || p.X >= xe || !InView(p.X, p.Z) || (!big && p.Kind != PlaceKind.Town)) continue;
                    float lx = wx + (p.X - camX) * cs + cs + 4, ly = wy + (p.Z - camZ) * cs + cs / 2f - label.fontSize * 0.6f;
                    if (lx > wx + vw - 20 || ly < wy || ly > wy + vh - label.fontSize) continue;
                    label.normal.textColor = new Color(0, 0, 0, 0.8f);
                    GUI.Label(new Rect(lx + 1, ly + 1, 300, label.fontSize * 1.5f), p.Name, label);
                    label.normal.textColor = p.Kind == PlaceKind.Town ? Color.white : new Color(1f, 0.6f, 0.2f);
                    GUI.Label(new Rect(lx, ly, 300, label.fontSize * 1.5f), p.Name, label);
                }
            }

            // On the big map of the Shattered Isles, each island's name hangs above it, so you can tell where to sail for a task.
            if (big && world && xs == WorldGen.MainW)
            {
                islet ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                islet.fontSize = Mathf.RoundToInt(18 * scale);
                float h = islet.fontSize * 1.5f;
                foreach (var (name, ix, iz, half) in WorldGen.IsleLabels)
                {
                    float cx = wx + (ix + 0.5f - camX) * cs;
                    float ly = Mathf.Clamp(wy + (iz - half - 1.5f - camZ) * cs - h, wy, wy + vh - h);
                    if (cx < wx + 60 || cx > wx + vw - 60) continue;
                    var r = new Rect(cx - 150, ly, 300, h);
                    islet.normal.textColor = new Color(0, 0, 0, 0.9f);
                    GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), name, islet);
                    GUI.Label(new Rect(r.x - 1, r.y + 1, r.width, r.height), name, islet);
                    islet.normal.textColor = new Color(1f, 0.9f, 0.55f);
                    GUI.Label(r, name, islet);
                }
            }

            // You: a yellow arrow pointing where you look.
            var centre = new Vector2(wx + (you.x - camX) * cs + cs / 2f, wy + (you.y - camZ) * cs + cs / 2f);
            arrow ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            arrow.fontSize = Mathf.RoundToInt(Mathf.Clamp(cs * 1.8f, 12f * scale, 22f * scale));
            arrow.normal.textColor = new Color(1f, 0.94f, 0.47f);
            var keep = GUI.matrix;
            GUIUtility.RotateAroundPivot(yaw, centre);
            GUI.Label(new Rect(centre.x - 20, centre.y - 20, 40, 40), "▲", arrow);
            GUI.matrix = keep;
        }

        static void Fill(Rect r, Color c)
        {
            var was = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = was;
        }
    }
}
