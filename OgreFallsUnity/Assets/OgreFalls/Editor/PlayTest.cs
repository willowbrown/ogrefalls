using System.IO;
using OgreFalls.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace OgreFalls.EditorTools
{
    /// <summary>
    /// A scripted walk in Play mode, for checking the player without anyone at the keys: presses keys on a virtual
    /// keyboard (walk, turn, jump, then a long walk that should end at a coast or a mountain), logs what happened and
    /// saves pictures to screenshots/unity. Menu: OgreFalls > Play Test; or in batch mode (no -quit, it exits itself):
    /// Unity -batchmode -projectPath . -executeMethod OgreFalls.EditorTools.PlayTest.Run
    /// </summary>
    static class PlayTest
    {
        const string SessionKey = "OgreFalls.PlayTest";

        [MenuItem("OgreFalls/Play Test")]
        public static void Run()
        {
            EditorSceneManager.OpenScene(SetupProject.ScenePath, OpenSceneMode.Single);
            SessionState.SetInt(SessionKey, 1);
            EditorApplication.EnterPlaymode();
        }

        // Entering Play mode reloads the scripts, so the test picks itself up again here.
        [InitializeOnLoadMethod]
        static void Resume()
        {
            if (SessionState.GetInt(SessionKey, 0) == 0) return;
            EditorApplication.update += Tick;
        }

        static int step, offTiles;
        static float began;
        static float stepStart;
        static Keyboard kb;
        static Vector2 mark;
        static float markYaw, highest;

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            if (began == 0) began = Time.realtimeSinceStartup;
            var player = Object.FindAnyObjectByType<Player>();
            var world = Object.FindAnyObjectByType<WorldBuilder>();
            if (Time.realtimeSinceStartup - began > 240f) { Finish("timed out at step " + step, 1); return; }
            if (player == null || world == null || world.Map == null || player.transform.childCount == 0) return;

            if (kb == null)
            {
                var s = ScriptableObject.CreateInstance<InputSettings>();   // just for this run, not saved
                s.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                s.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;   // batch mode never has focus
                InputSystem.settings = s;
                kb = InputSystem.AddDevice<Keyboard>("PlayTestKeyboard");
                kb.MakeCurrent();
            }

            var map = world.Map;
            var pos = player.GamePosition;
            if (!map.Walkable(Mathf.RoundToInt(pos.x), Mathf.RoundToInt(pos.y))) offTiles++;
            float t = Time.time - stepStart;
            float footY = player.transform.GetChild(0).position.y;

            switch (step)
            {
                case 0:   // arrived; settle for a moment
                    if (t < 1f) return;
                    Log($"start at {pos} yaw {player.Yaw:0} on {map.Get(Mathf.RoundToInt(pos.x), Mathf.RoundToInt(pos.y))}, feet at y {footY:0.00}");
                    Shot("play-1-start");
                    mark = pos;
                    Next(Keys(UnityEngine.InputSystem.Key.W));
                    return;
                case 1:   // walk forward 1.5 s
                    if (t < 1.5f) return;
                    Log($"walked W 1.5 s: moved {Vector2.Distance(mark, pos):0.00} (raylib speed 3.3/s => ~5 on open grass) to {pos}");
                    Shot("play-2-walked");
                    markYaw = player.Yaw;
                    Next(Keys(UnityEngine.InputSystem.Key.RightArrow));
                    return;
                case 2:   // turn right 0.6 s
                    if (t < 0.6f) return;
                    Log($"turned right 0.6 s: yaw {markYaw:0} -> {player.Yaw:0} (150 deg/s => ~90)");
                    highest = footY;
                    mark = pos;
                    Next(Keys(UnityEngine.InputSystem.Key.Space));
                    return;
                case 3:   // jump
                    if (t < 0.05f) return;
                    Next(Keys());
                    return;
                case 4:
                    highest = Mathf.Max(highest, footY);
                    if (t < 0.25f) return;
                    if (t < 0.3f) { Shot("play-3-jump"); return; }
                    if (t < 0.7f) return;
                    Log($"jumped: feet rose to {highest - footY:0.00} above where they landed (raylib: 0.39)");
                    mark = pos;
                    Next(Keys(UnityEngine.InputSystem.Key.W, UnityEngine.InputSystem.Key.A));
                    return;
                case 5:   // a long walk forward-left; should stop at water or mountains and slide along
                    if (t < 12f) return;
                    Log($"long walk 12 s: from {mark} to {pos} on {map.Get(Mathf.RoundToInt(pos.x), Mathf.RoundToInt(pos.y))}; frames standing on an unwalkable tile: {offTiles}");
                    Shot("play-4-end");
                    Next(Keys());
                    Finish("done", offTiles == 0 ? 0 : 2);
                    return;
            }
        }

        static KeyboardState Keys(params Key[] keys) => new KeyboardState(keys);

        static void Next(KeyboardState state)
        {
            InputSystem.QueueStateEvent(kb, state);
            step++;
            stepStart = Time.time;
        }

        static void Log(string s) => Debug.Log("OgreFalls play test: " + s);

        static void Shot(string name)
        {
            var cam = Camera.main;
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "screenshots", "unity"));
            Directory.CreateDirectory(dir);
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            WorldShots.Render(cam, rt);
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
        }

        static void Finish(string why, int code)
        {
            Log(why);
            EditorApplication.update -= Tick;
            SessionState.SetInt(SessionKey, 0);
            if (kb != null) InputSystem.RemoveDevice(kb);
            if (Application.isBatchMode) EditorApplication.Exit(code);
            else EditorApplication.ExitPlaymode();
        }
    }
}
