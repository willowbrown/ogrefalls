using System.Collections.Generic;
using System.IO;
using OgreFalls.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace OgreFalls.EditorTools
{
    /// <summary>
    /// Builds the world in the editor and saves pictures of it from a few viewpoints, for checking the look without
    /// pressing Play. Menu: OgreFalls > Take World Screenshots; also run from the command line in batch mode:
    /// Unity -batchmode -projectPath . -executeMethod OgreFalls.EditorTools.WorldShots.Run -quit
    /// Pictures go to screenshots/unity next to the project. Add "-seed N" to pick a world (default: your save's).
    /// </summary>
    static class WorldShots
    {
        const int W = 1600, H = 900;

        [MenuItem("OgreFalls/Take World Screenshots")]
        public static void Run()
        {
            var scene = EditorSceneManager.OpenScene(SetupProject.ScenePath, OpenSceneMode.Single);
            var builder = Object.FindAnyObjectByType<WorldBuilder>();
            var cam = Camera.main;
            if (builder == null || cam == null) { Debug.LogError("OgreFalls: World scene is missing its builder or camera."); return; }

            int seed = builder.ChooseSeed();
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-seed") seed = int.Parse(args[i + 1]);
            builder.Build(seed);

            var map = builder.Map;
            var shape = builder.Shape;
            var views = new List<(string name, Vector3 pos, Vector3 look)>();

            var start = builder.StartPosition;
            var fwd = Quaternion.Euler(0, builder.StartYaw, 0) * Vector3.forward;
            views.Add(("1-start", start + Vector3.up * 1.3f - fwd * 2.5f, start + fwd * 6f + Vector3.up * 0.6f));
            // Below, points are worked out in game coordinates (north is -z) and turned into Unity's by G.
            views.Add(("2-overview", G(map.W * 0.5f, 42f, map.H + 22f), G(map.W * 0.5f, 0f, map.H * 0.58f)));   // from the south

            var town = map.Places.Find(p => p.Kind == PlaceKind.Town);
            if (town != null)
            {
                float y = shape.HeightAt(town.X, town.Z);
                views.Add(("3-town", G(town.X - 1.2f, y + 1.1f, town.Z + 2.2f), G(town.X, y + 0.2f, town.Z)));
            }

            // The tallest point on the mountains, seen from the south.
            int px = 0, pz = 0; float best = float.MinValue;
            for (int x = 0; x < map.W; x++)
                for (int z = 0; z < map.H; z++)
                    if (map.T[x, z] == Tile.Mountain && shape.HeightAt(x, z) > best) { best = shape.HeightAt(x, z); px = x; pz = z; }
            if (best > float.MinValue)
                views.Add(("4-mountains", G(px - 4f, Mathf.Max(shape.HeightAt(px - 4f, pz + 12f), 0) + 2.5f, pz + 12f), G(px, best - 2f, pz)));

            // A beach: sand with the open sea to its north, seen from over the water.
            for (int z = 2; z < map.H - 2 && views.Count < 6; z++)
                for (int x = 2; x < map.W - 2; x++)
                    if (map.T[x, z] == Tile.Sand && map.T[x, z - 1] == Tile.Ocean && map.T[x, z - 2] == Tile.Ocean && map.T[x, z + 1] != Tile.Ocean)
                    {
                        float y = Mathf.Max(shape.HeightAt(x, z), 0f);
                        views.Add(("5-coast", G(x + 2.5f, y + 1.4f, z - 5f), G(x - 1f, y + 0.6f, z + 2f)));
                        break;
                    }

            // A forest's edge from the grass beside it, at eye height.
            for (int z = 2; z < map.H - 2 && views.Count < 7; z++)
                for (int x = 2; x < map.W - 2; x++)
                    if (map.T[x, z] == Tile.Forest && map.T[x, z + 1] == Tile.Forest && map.T[x, z + 2] == Tile.Forest && map.T[x, z - 2] == Tile.Grass && map.T[x, z - 3] == Tile.Grass)
                    {
                        float y = shape.HeightAt(x, z - 3);
                        views.Add(("6-forest", G(x, y + 0.9f, z - 3), G(x + 0.5f, y + 1.6f, z + 2f)));
                        break;
                    }

            // The Titan's Forge: the rock around it (tiles and ground height), then two views of it from the south-west and the south.
            var forge = map.Places.Find(p => p.Name == "the Titan's Forge");
            if (forge != null)
            {
                int rock = 0; float hf = shape.HeightAt(forge.X, forge.Z), hmax = hf;
                for (int dx = -4; dx <= 4; dx++)
                    for (int dz = -4; dz <= 4; dz++)
                    {
                        if (map.Get(forge.X + dx, forge.Z + dz) is Tile.Mountain or Tile.Volcano) rock++;
                        hmax = Mathf.Max(hmax, shape.HeightAt(forge.X + dx, forge.Z + dz));
                    }
                Debug.Log($"OgreFalls: Titan's Forge at {forge.X},{forge.Z} (seed {seed}): {rock} rock tiles within 4, ground {hf:0.0} here, up to {hmax:0.0} within 4");
                views.Add(("9-forge-close", G(forge.X - 3f, hf + 1.6f, forge.Z + 4f), G(forge.X, hf + 0.8f, forge.Z)));
                for (int zz = -5; zz <= 5; zz++) { var row = ""; for (int xx = -7; xx <= 7; xx++) row += xx == 0 && zz == 0 ? "F" : map.Get(forge.X + xx, forge.Z + zz) switch { Tile.Mountain => "M", Tile.Volcano => "V", Tile.Ash => ".", Tile.Lava => "~", Tile.Road => "=", Tile.Ocean => " ", _ => "?" }; Debug.Log("OgreFalls: forge map " + row); }
                views.Add(("9-forge-top", G(forge.X, hf + 16f, forge.Z + 0.01f), G(forge.X, hf, forge.Z)));
                views.Add(("9-forge-wide", G(forge.X, hf + 5f, forge.Z + 11f), G(forge.X, hf + 0.5f, forge.Z)));
            }

            // You at the start, seen as the player camera sees you; then the four classes side by side.
            var figures = new List<CharacterFigure>();
            var player = Object.FindAnyObjectByType<Player>();
            if (player != null && player.classModels != null)
            {
                var flat = Quaternion.Euler(0, builder.StartYaw, 0);
                var f = flat * Vector3.forward;
                var right = flat * Vector3.right;
                var foot = builder.StartPosition + f * 1.5f;
                foot.y = builder.Shape.WalkHeight(foot.x, -foot.z);
                // The other classes line up on open grass near the start, facing north (game -z).
                var meadow = builder.StartTile;
                float bestD = float.MaxValue;
                for (int x = 3; x < map.W - 3; x++)
                    for (int z = 3; z < map.H - 4; z++)
                    {
                        bool open = true;
                        for (int dx = -2; dx <= 2 && open; dx++)
                            for (int dz = -3; dz <= 3 && open; dz++) open = map.T[x + dx, z + dz] == Tile.Grass;
                        float d = (new Vector2(x, z) - builder.StartTile).sqrMagnitude;
                        if (open && d < bestD) { bestD = d; meadow = new Vector2(x, z); }
                    }
                for (int i = 0; i < player.classModels.Length; i++)
                {
                    var m = player.classModels[i];
                    if (m == null || m.prefab == null) continue;
                    var fig = new CharacterFigure(m, 0.84f, Player.Wear((PartyClass)i));
                    figures.Add(fig);
                    var at = i == 0 ? foot : G(meadow.x + (i - 2) * 0.7f, 0f, meadow.y);
                    at.y = builder.Shape.WalkHeight(at.x, -at.z);
                    fig.Root.transform.SetPositionAndRotation(at, i == 0 ? flat : Quaternion.identity);
                    fig.Animate(0f, 0.016f);
                    var rs = fig.Root.GetComponentsInChildren<Renderer>();
                    var bb = rs.Length > 0 ? rs[0].bounds : new Bounds();
                    foreach (var r in rs) bb.Encapsulate(r.bounds);
                    string shaders = string.Join(",", System.Linq.Enumerable.Distinct(System.Linq.Enumerable.Select(System.Linq.Enumerable.SelectMany(rs, r => r.sharedMaterials), mm => mm != null ? mm.shader.name : "null")));
                    Debug.Log($"OgreFalls: figure {m.key} at {at} drawn {bb.min}..{bb.max}, {m.clips?.Length ?? 0} clips [{string.Join(", ", System.Linq.Enumerable.Select(m.clips ?? new AnimationClip[0], c => c.name))}], shaders {shaders}");
                }
                if (figures.Count > 0)
                {
                    var eye = foot + Vector3.up * 0.72f + right * 0.3f - f * 2.3f;
                    views.Add(("7-player", eye, eye + f));
                    float my = builder.Shape.WalkHeight(meadow.x, meadow.y);
                    views.Add(("8-classes", G(meadow.x + 0.3f, my + 0.75f, meadow.y - 2.6f), G(meadow.x, my + 0.42f, meadow.y)));

                    // Everyone else who has a model, in rows on the grass north of the classes, facing you.
                    // A clear stretch of grass for a row: open for 6 squares either side and 6 to the north (where the
                    // camera stands), no creature within 12, and away from the rows already placed.
                    var used = new List<Vector2> { meadow };
                    Vector2 Open()
                    {
                        // The best patch: fewest squares that aren't open ground or that rise or fall from the row's
                        // height, no creature on it, then nearest the start.
                        Vector2 best = meadow; float bd = float.MaxValue; int bestBad = 0;
                        for (int x = 8; x < map.W - 8; x++)
                            for (int z = 9; z < map.H - 3; z++)
                            {
                                var p = new Vector2(x, z);
                                bool near = false;
                                foreach (var u in used) if ((u - p).sqrMagnitude < 12f * 12f) { near = true; break; }
                                if (near) continue;
                                int bad = 0;
                                float h0 = builder.Shape.WalkHeight(x, z);
                                for (int dx = -5; dx <= 5; dx++)
                                    for (int dz = -7; dz <= 1; dz++)
                                    {
                                        if (map.T[x + dx, z + dz] is not (Tile.Grass or Tile.Sand or Tile.Road or Tile.Desert or Tile.Tundra or Tile.Snow)) bad++;
                                        if (Mathf.Abs(builder.Shape.WalkHeight(x + dx, z + dz) - h0) > 0.6f) bad++;
                                    }
                                foreach (var e in map.Enemies) if (Mathf.Abs(e.X - x) <= 7 && e.Z - z >= -9 && e.Z - z <= 3) bad += 50;
                                float score = bad * 10000f + (p - builder.StartTile).sqrMagnitude;
                                if (score < bd) { bd = score; best = p; bestBad = bad; }
                            }
                        Debug.Log($"OgreFalls: line-up at {best}, {bestBad} rough squares");
                        used.Add(best);
                        return best;
                    }
                    void Row(string shot, string[] keys, Vector2 c, float spacing, float camBack, float camUp)
                    {
                        for (int i = 0; i < keys.Length; i++)
                        {
                            var look = CharacterLooks.For(keys[i]);
                            var model = look != null ? builder.ModelFile(look.File) : null;
                            if (model == null || model.prefab == null) { Debug.LogWarning("OgreFalls: no model for " + keys[i]); continue; }
                            float size = Bestiary.Defs.TryGetValue(keys[i], out var def) ? def.Size : 0.84f;
                            var fig = new CharacterFigure(model, size * look.Height, look.Colours, look.Tint, look.Long);
                            if (look.Held != null) fig.Hold(builder.ModelFile(look.Held.File), look.Held);
                            figures.Add(fig);
                            float gx = c.x + (i - (keys.Length - 1) / 2f) * spacing;
                            var at = G(gx, 0f, c.y);
                            at.y = builder.Shape.WalkHeight(gx, c.y);
                            fig.Root.transform.SetPositionAndRotation(at, Quaternion.identity);
                            fig.Animate(0f, 0.016f);
                        }
                        float h = builder.Shape.WalkHeight(c.x, c.y);
                        views.Add((shot, G(c.x, h + camUp, c.y - camBack), G(c.x, h + 0.4f, c.y)));
                    }
                    Row("8b-people", new[] { "villager", "villager2", "villager3", "innkeeper", "shopkeeper", "smith", "wizard", "priest", "captain", "ferryman" }, Open(), 0.75f, 4.2f, 1.3f);
                    Row("8c-creatures", new[] { "rat", "wolf", "goblin", "slime", "bat", "boar", "bandit", "spider" }, Open(), 0.95f, 4.2f, 1.3f);
                    Row("8d-creatures", new[] { "skeleton", "zombie", "orc", "wraith", "troll", "ogre", "golem", "wyvern" }, Open(), 1.15f, 5.2f, 1.6f);
                }
            }

            // Inside places: a town, the inn and a shop, a cave level and a dungeon level (with a door and the stairs).
            var inside = new List<(string key, string name, Vector3 pos, Vector3 look)>();
            if (town != null) AddPlaceViews(builder, town, inside);
            var cave = map.Places.Find(p => p.Kind == PlaceKind.Cave && !p.IsFinal);
            if (cave != null) AddLevelViews(builder, cave.Key + "/L1", "cave", inside);
            var dungeon = map.Places.Find(p => p.Kind == PlaceKind.Dungeon);
            if (dungeon != null) AddLevelViews(builder, dungeon.Key + "/L1", "dungeon", inside);
            var all = new List<(string key, string name, Vector3 pos, Vector3 look)>();
            foreach (var (name, pos, look) in views) all.Add(("world", name, pos, look));
            all.AddRange(inside);

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "screenshots", "unity"));
            Directory.CreateDirectory(dir);
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            // The first frame after the world is built can draw with materials not yet set up; draw one and throw it away.
            cam.transform.SetPositionAndRotation(views[0].pos, Quaternion.LookRotation(views[0].look - views[0].pos));
            Render(cam, rt);
            Render(cam, rt);
            string shownKey = "world";
            var life = new Inhabitants(builder, builder.Current, builder.CurrentShape, null);
            var hidden = new List<GameObject>();
            foreach (var (key, name, pos, look) in all)
            {
                cam.transform.position = pos;
                cam.transform.rotation = Quaternion.LookRotation(look - pos);
                if (key != shownKey)
                {
                    builder.Show(builder.Maps.Get(key));
                    shownKey = key;
                    life.Destroy();
                    life = new Inhabitants(builder, builder.Current, builder.CurrentShape, null);
                    Render(cam, rt);
                }
                // The people and creatures pose for the picture (as if you stood at the camera).
                var you = GameSpace.ToGame(pos);
                for (int i = 0; i < 3; i++) life.Update(0.02f, you);
                // The line-ups stand wherever there was room: the trees and rocks are taken away for those pictures.
                bool lineUp = name is "8b-people" or "8c-creatures" or "8d-creatures";
                if (lineUp)
                    foreach (var t in Object.FindObjectsByType<Transform>())
                        if (t.name == "Foliage") { t.gameObject.SetActive(false); hidden.Add(t.gameObject); }
                if (!lineUp) { foreach (var g in hidden) if (g != null) g.SetActive(true); hidden.Clear(); }
                // You carry a torch underground: it's at your right hand, a little in front of the camera.
                builder.Follow(pos, pos + cam.transform.right * 0.2f + cam.transform.forward * 1.6f - Vector3.up * 0.15f);
                Render(cam, rt);
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(dir, $"world-{seed}-{name}.png"), tex.EncodeToPNG());
            }
            Debug.Log($"OgreFalls: saved {all.Count} screenshots of world {seed} to {dir}");
            foreach (var fig in figures) fig.Destroy();
            life.Destroy();
            builder.Clear();
            Object.DestroyImmediate(rt);
            EditorSceneManager.OpenScene(scene.path, OpenSceneMode.Single);   // drop the built world, unsaved
        }

        static Vector3 G(float x, float y, float z) => GameSpace.ToUnity(x, y, z);

        /// <summary>A town from inside its gate and from above; its inn and a shop from their doors.</summary>
        static void AddPlaceViews(WorldBuilder builder, Place p, List<(string, string, Vector3, Vector3)> views)
        {
            var town = builder.Maps.Get(p.Key);
            var shape = new WorldShape(town, builder.Maps.SeedOf(town.Key));
            float y = shape.WalkHeight(town.StartX, town.StartZ);
            views.Add((town.Key, "9-town-gate", G(town.StartX + 0.4f, y + 1.15f, town.StartZ + 0.6f), G(town.StartX - 0.5f, y + 0.9f, town.StartZ - 7f)));
            views.Add((town.Key, "10-town-above", G(town.W * 0.5f, y + 14f, town.H + 8f), G(town.W * 0.5f, y, town.H * 0.45f)));
            // A house door seen from the street.
            var house = town.Buildings.Find(b => b.Kind != BuildingKind.Inn) ?? (town.Buildings.Count > 0 ? town.Buildings[0] : null);
            if (house != null)
                views.Add((town.Key, "11-town-house", G(house.DoorX + 1.5f, y + 1.0f, house.DoorZ + 3.2f), G(house.DoorX, y + 0.8f, house.DoorZ)));
            // A townsperson, close up.
            var folk = town.Npcs.Find(n => n.Wanders) ?? (town.Npcs.Count > 0 ? town.Npcs[0] : null);
            if (folk != null)
                views.Add((town.Key, "11b-townsfolk", G(folk.X + 0.5f, y + 0.9f, folk.Z + 1.8f), G(folk.X, y + 0.5f, folk.Z)));
            foreach (var kind in new[] { BuildingKind.Inn, BuildingKind.Weapons, BuildingKind.Magic, BuildingKind.House })
            {
                var b = town.Buildings.Find(k => k.Kind == kind);
                if (b == null) continue;
                var room = builder.Maps.Get($"{p.Key}/b{b.Index}");
                views.Add((room.Key, $"12-inside-{kind.ToString().ToLower()}", G(room.W / 2f + 0.25f, 0.95f, room.H - 1.7f), G(room.W / 2f - 0.3f, 0.45f, 0.6f)));
            }
        }

        /// <summary>A level: from the foot of the ladder down the longest passage, a door, and the way down.</summary>
        static void AddLevelViews(WorldBuilder builder, string key, string label, List<(string, string, Vector3, Vector3)> views)
        {
            var m = builder.Maps.Get(key);
            int d = GameMaps.OpenDir(m, m.UpX, m.UpZ);
            var f = new Vector2(Dirs.DX[d], Dirs.DZ[d]);
            var at = new Vector2(m.UpX, m.UpZ) - f * 0.3f;
            views.Add((key, $"13-{label}", G(at.x, 0.95f, at.y), G(at.x + f.x * 5f, 0.6f, at.y + f.y * 5f)));
            views.Add((key, $"14-{label}-ladder", G(m.UpX + f.x * 2.6f, 0.8f, m.UpZ + f.y * 2.6f), G(m.UpX, 1.1f, m.UpZ)));
            // Things lying about: a chest, and something else.
            foreach (bool chest in new[] { true, false })
            {
                bool done = false;
                foreach (var it in m.Items)
                {
                    if ((it.Kind == ItemKind.Chest) != chest || done) continue;
                    for (int k = 0; k < 4 && !done; k++)
                    {
                        int ex = it.X + Dirs.DX[k] * 2, ez = it.Z + Dirs.DZ[k] * 2;
                        if (!m.Walkable(ex, ez) || !m.Walkable(it.X + Dirs.DX[k], it.Z + Dirs.DZ[k])) continue;
                        views.Add((key, $"16-{label}-{it.Kind.ToString().ToLower()}", G(ex, 0.75f, ez), G(it.X, 0.1f, it.Z)));
                        done = true;
                    }
                }
            }
            // Something to look at two squares away along open floor: a door, else the way down.
            foreach (var want in new[] { Tile.Door, Tile.StairsDown })
            {
                bool found = false;
                for (int x = 0; x < m.W && !found; x++)
                    for (int z = 0; z < m.H && !found; z++)
                    {
                        if (m.T[x, z] != want) continue;
                        for (int k = 0; k < 4 && !found; k++)
                        {
                            int ex = x + Dirs.DX[k] * 2, ez = z + Dirs.DZ[k] * 2;
                            if (!m.Walkable(ex, ez) || !m.Walkable(x + Dirs.DX[k], z + Dirs.DZ[k])) continue;
                            views.Add((key, $"15-{label}-{want.ToString().ToLower()}", G(ex + Dirs.DX[k] * 0.3f, 0.95f, ez + Dirs.DZ[k] * 0.3f), G(x, want == Tile.Door ? 0.55f : -0.2f, z)));
                            found = true;
                        }
                    }
            }
        }

        internal static void Render(Camera cam, RenderTexture rt)
        {
            var req = new RenderPipeline.StandardRequest();
            if (RenderPipeline.SupportsRenderRequest(cam, req))
            {
                req.destination = rt;
                RenderPipeline.SubmitRenderRequest(cam, req);
            }
            else
            {
                cam.targetTexture = rt;
                cam.Render();
                cam.targetTexture = null;
            }
        }
    }
}
