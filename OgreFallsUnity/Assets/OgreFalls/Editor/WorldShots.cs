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
            Vector3 G(float x, float y, float z) => GameSpace.ToUnity(x, y, z);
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
                }
            }

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "screenshots", "unity"));
            Directory.CreateDirectory(dir);
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            // The first frame after the world is built can draw with materials not yet set up; draw one and throw it away.
            cam.transform.SetPositionAndRotation(views[0].pos, Quaternion.LookRotation(views[0].look - views[0].pos));
            Render(cam, rt);
            Render(cam, rt);
            foreach (var (name, pos, look) in views)
            {
                cam.transform.position = pos;
                cam.transform.rotation = Quaternion.LookRotation(look - pos);
                Render(cam, rt);
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(dir, $"world-{seed}-{name}.png"), tex.EncodeToPNG());
            }
            Debug.Log($"OgreFalls: saved {views.Count} screenshots of world {seed} to {dir}");
            foreach (var fig in figures) fig.Destroy();
            builder.Clear();
            Object.DestroyImmediate(rt);
            EditorSceneManager.OpenScene(scene.path, OpenSceneMode.Single);   // drop the built world, unsaved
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
