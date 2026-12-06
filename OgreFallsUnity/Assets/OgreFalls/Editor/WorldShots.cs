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
            var builder = Object.FindFirstObjectByType<WorldBuilder>();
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
            views.Add(("2-overview", new Vector3(map.W * 0.5f, 42f, -22f), new Vector3(map.W * 0.5f, 0f, map.H * 0.42f)));

            var town = map.Places.Find(p => p.Kind == PlaceKind.Town);
            if (town != null)
            {
                var t = new Vector3(town.X, shape.HeightAt(town.X, town.Z), town.Z);
                views.Add(("3-town", t + new Vector3(-1.2f, 1.1f, -2.2f), t + Vector3.up * 0.2f));
            }

            // The tallest point on the mountains, seen from the south.
            Vector3 peak = Vector3.zero; float best = float.MinValue;
            for (int x = 0; x < map.W; x++)
                for (int z = 0; z < map.H; z++)
                    if (map.T[x, z] == Tile.Mountain && shape.HeightAt(x, z) > best) { best = shape.HeightAt(x, z); peak = new Vector3(x, best, z); }
            if (best > float.MinValue) views.Add(("4-mountains", peak + new Vector3(-4f, -best + Mathf.Max(shape.HeightAt(peak.x - 4f, peak.z - 12f), 0) + 2.5f, -12f), peak + Vector3.down * 2f));

            // A beach: sand next to the open sea, looking out to sea.
            for (int z = 2; z < map.H - 2 && views.Count < 6; z++)
                for (int x = 2; x < map.W - 2; x++)
                    if (map.T[x, z] == Tile.Sand && map.T[x, z - 1] == Tile.Ocean && map.T[x, z - 2] == Tile.Ocean && map.T[x, z + 1] != Tile.Ocean)
                    {
                        var s = new Vector3(x, Mathf.Max(shape.HeightAt(x, z), 0f), z);
                        views.Add(("5-coast", s + new Vector3(2.5f, 1.4f, -5f), s + new Vector3(-1f, 0.6f, 2f)));
                        break;
                    }

            // Inside a forest at eye height.
            for (int z = 2; z < map.H - 2 && views.Count < 7; z++)
                for (int x = 2; x < map.W - 2; x++)
                    if (map.T[x, z] == Tile.Forest && map.T[x, z + 1] == Tile.Forest && map.T[x, z + 2] == Tile.Forest && map.T[x, z - 2] == Tile.Grass && map.T[x, z - 3] == Tile.Grass)
                    {
                        var f = new Vector3(x, shape.HeightAt(x, z - 3), z - 3);
                        views.Add(("6-forest", f + Vector3.up * 0.9f, f + new Vector3(0.5f, 1.6f, 5f)));
                        break;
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
            builder.Clear();
            Object.DestroyImmediate(rt);
            EditorSceneManager.OpenScene(scene.path, OpenSceneMode.Single);   // drop the built world, unsaved
        }

        static void Render(Camera cam, RenderTexture rt)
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
