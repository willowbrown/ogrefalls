using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace OgreFalls.EditorTools
{
    /// <summary>
    /// OgreFalls › Build Players: the Windows player (and the Mac one, when Unity's Mac Build Support module is
    /// installed) into Builds/. In batch mode: <c>-executeMethod OgreFalls.EditorTools.BuildPlayers.Run -quit</c>.
    /// </summary>
    static class BuildPlayers
    {
        [MenuItem("OgreFalls/Build Players")]
        public static void Run()
        {
            SetupProject.MakeMaterials();   // keeps the shaders the game finds by name
            AssetDatabase.SaveAssets();
            bool ok = Build(BuildTarget.StandaloneWindows64, "Builds/Windows/OgreFalls.exe");
            if (BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneOSX))
            {
                // One app for Apple Silicon and Intel Macs.
                EditorUserBuildSettings.SetPlatformSettings("Standalone", "OSXUniversal", "Architecture", "x64ARM64");
                ok &= Build(BuildTarget.StandaloneOSX, "Builds/Mac/OgreFalls.app");
            }
            else Debug.Log("OgreFalls build: no Mac Build Support module installed, so no Mac player.");
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        static bool Build(BuildTarget target, string path)
        {
            var dir = Path.GetDirectoryName(path);
            if (Directory.Exists(dir))   // empty it (the folder itself may be open in a window)
            {
                foreach (var f in Directory.GetFiles(dir)) File.Delete(f);
                foreach (var d in Directory.GetDirectories(dir)) Directory.Delete(d, true);
            }
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { SetupProject.ScenePath },
                locationPathName = path,
                target = target,
                options = BuildOptions.None,
            });
            var s = report.summary;
            Debug.Log($"OgreFalls build: {target} {s.result}, {s.totalSize / (1024 * 1024)} MB, {s.totalErrors} errors, in {s.totalTime.TotalSeconds:0} s -> {path}");
            return s.result == BuildResult.Succeeded;
        }
    }
}
