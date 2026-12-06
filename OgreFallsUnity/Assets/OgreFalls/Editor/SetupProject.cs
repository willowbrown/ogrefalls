using System.IO;
using OgreFalls.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace OgreFalls.EditorTools
{
    /// <summary>
    /// Project setup (the project was written by hand, not from a Unity template). Safe to run again; it runs by itself
    /// the first time the project opens, and is on the menu as OgreFalls > Set Up Project.
    /// Makes the URP pipeline asset and switches to it, turns on the camera depth texture (the water needs it), switches
    /// input to the Input System, makes the materials kept in Resources (so their shaders ship in builds), and makes
    /// the World scene.
    /// </summary>
    [InitializeOnLoad]
    static class SetupProject
    {
        const string Settings = "Assets/OgreFalls/Settings";
        const string PipelinePath = Settings + "/OgreFallsURP.asset";
        const string RendererPath = Settings + "/OgreFallsURP_Renderer.asset";
        const string ResourcesDir = "Assets/OgreFalls/Resources/OgreFalls";
        public const string ScenePath = "Assets/OgreFalls/Scenes/World.unity";

        static SetupProject() => EditorApplication.delayCall += () =>
        {
            if (GraphicsSettings.defaultRenderPipeline == null || !File.Exists(ScenePath)) Run();
        };

        [MenuItem("OgreFalls/Set Up Project")]
        public static void Run()
        {
            Folder("Assets/OgreFalls", "Settings");
            Folder("Assets/OgreFalls", "Resources");
            Folder("Assets/OgreFalls/Resources", "OgreFalls");
            Folder("Assets/OgreFalls", "Scenes");

            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (pipeline == null)
            {
                var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, RendererPath);
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, PipelinePath);
            }
            pipeline.supportsHDR = true;
            pipeline.msaaSampleCount = 4;
            pipeline.shadowDistance = 90f;
            pipeline.shadowCascadeCount = 4;
            pipeline.supportsCameraDepthTexture = true;   // water depth and shore foam
            EditorUtility.SetDirty(pipeline);

            GraphicsSettings.defaultRenderPipeline = pipeline;
            int quality = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = pipeline;
            }
            QualitySettings.SetQualityLevel(quality, false);

            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.companyName = "OgreFalls";
            PlayerSettings.productName = "Ogre Falls";
            PlayerSettings.bundleVersion = "7.0.0-unity";
            SetInputSystemOnly();

            MakeMaterials();
            if (!File.Exists(ScenePath)) MakeScene();
            AssetDatabase.SaveAssets();
            Debug.Log("OgreFalls: project set up (URP, depth texture, Input System, materials, World scene).");
        }

        static void Folder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
        }

        static void SetInputSystemOnly()
        {
            var settings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (settings.Length == 0) return;
            var so = new SerializedObject(settings[0]);
            var p = so.FindProperty("activeInputHandler");
            if (p != null && p.intValue != 1)
            {
                p.intValue = 1;   // 0 = old Input Manager, 1 = Input System, 2 = both
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        static void MakeMaterials()
        {
            Mat("Water", "OgreFalls/Water", null);
            Mat("Terrain", "Universal Render Pipeline/Terrain/Lit", null);
            Mat("Sky", "Skybox/Procedural", m =>
            {
                m.SetFloat("_SunSize", 0.035f);
                m.SetFloat("_SunSizeConvergence", 6f);
                m.SetFloat("_AtmosphereThickness", 0.9f);
                m.SetColor("_SkyTint", new Color(0.52f, 0.55f, 0.6f));
                m.SetColor("_GroundColor", new Color(0.4f, 0.42f, 0.44f));
                m.SetFloat("_Exposure", 1.25f);
            });
        }

        static void Mat(string name, string shader, System.Action<Material> init)
        {
            string path = $"{ResourcesDir}/{name}.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return;
            var s = Shader.Find(shader);
            if (s == null) { Debug.LogError($"OgreFalls: shader {shader} not found"); return; }
            var m = new Material(s) { name = name };
            init?.Invoke(m);
            AssetDatabase.CreateAsset(m, path);
        }

        static void MakeScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(36f, -38f, 0f);

            var world = new GameObject("World Builder").AddComponent<WorldBuilder>();

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 60f;
            camGo.AddComponent<UniversalAdditionalCameraData>();
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<FlyCamera>().world = world;

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }
    }
}
