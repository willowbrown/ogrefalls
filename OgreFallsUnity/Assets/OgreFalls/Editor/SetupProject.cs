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
            // Indoors and underground there are many small lights (torches, fires, candles), and the fire and the torch
            // you carry cast shadows: Forward+ (no per-object light limit) and point-light shadows.
            var ps = new SerializedObject(pipeline);
            var limit = ps.FindProperty("m_AdditionalLightsPerObjectLimit");
            if (limit != null) limit.intValue = 8;
            var addShadows = ps.FindProperty("m_AdditionalLightShadowsSupported");
            if (addShadows != null) addShadows.boolValue = true;
            ps.ApplyModifiedPropertiesWithoutUndo();
            var rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (rendererData != null && rendererData.renderingMode != RenderingMode.ForwardPlus)
            {
                rendererData.renderingMode = RenderingMode.ForwardPlus;
                EditorUtility.SetDirty(rendererData);
            }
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
            ReimportModelsForUrp();
            if (!File.Exists(ScenePath)) MakeScene();
            AddPlayer();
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

        /// <summary>
        /// Materials kept in Resources so their shaders ship in builds. The game makes its URP Lit materials in code
        /// (Shader.Find), so three Lit ones (plain, glowing, bumpy) keep Lit and the variants it uses, and one keeps Unlit (the glowing
        /// shots).
        /// </summary>
        internal static void MakeMaterials()
        {
            Mat("Lit", "Universal Render Pipeline/Lit", null);
            Mat("LitGlow", "Universal Render Pipeline/Lit", m => { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.red); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; });
            Mat("LitBumpy", "Universal Render Pipeline/Lit", m => { m.EnableKeyword("_NORMALMAP"); m.SetTexture("_BumpMap", Texture2D.normalTexture); });
            Mat("Unlit", "Universal Render Pipeline/Unlit", null);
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

        /// <summary>
        /// glTFast picks its shaders for the render pipeline active when a model is imported. Models imported before URP
        /// was switched on have built-in pipeline shaders (they draw magenta); import those again.
        /// </summary>
        static void ReimportModelsForUrp()
        {
            int n = 0;
            foreach (var guid in AssetDatabase.FindAssets("", new[] { Characters.TrimEnd('/') }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".glb")) continue;
                bool stale = false;
                foreach (var a in AssetDatabase.LoadAllAssetsAtPath(path))
                    if (a is Material m && m.shader != null && !m.shader.name.StartsWith("Shader Graphs/")) stale = true;
                if (!stale) continue;
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                n++;
            }
            if (n > 0) Debug.Log($"OgreFalls: imported {n} character models again for URP.");
        }

        const string Characters = "Assets/OgreFalls/Characters/";
        // The model for each class, in PartyClass order (as CharacterModels.cs in the raylib game).
        static readonly string[] ClassModelFiles = { "king", "adventurer-woman", "woman-green-dress", "adventurer-man" };

        /// <summary>Puts the player in the World scene (if it isn't there yet) and gives it the class models.</summary>
        static void AddPlayer()
        {
            var active = SceneManager.GetActiveScene();
            Scene scene;
            if (active.path == ScenePath) scene = active;
            else
            {
                if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            var player = Object.FindAnyObjectByType<Player>();
            if (player == null) player = new GameObject("Player").AddComponent<Player>();
            player.world = Object.FindAnyObjectByType<WorldBuilder>();
            player.cam = Camera.main;
            var models = new CharacterModel[ClassModelFiles.Length];
            for (int i = 0; i < models.Length; i++)
            {
                string path = Characters + ClassModelFiles[i] + ".glb";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) Debug.LogWarning("OgreFalls: missing model " + path);
                var clips = new System.Collections.Generic.List<AnimationClip>();
                foreach (var a in AssetDatabase.LoadAllAssetsAtPath(path))
                    if (a is AnimationClip c && !c.name.StartsWith("__preview__")) clips.Add(c);
                models[i] = new CharacterModel { key = ClassModelFiles[i], prefab = prefab, clips = clips.ToArray() };
            }
            player.classModels = models;
            EditorUtility.SetDirty(player);

            // Every model, for the people and creatures of each map and what they hold.
            if (player.world != null)
            {
                var all = new System.Collections.Generic.List<CharacterModel>();
                foreach (var guid in AssetDatabase.FindAssets("t:GameObject", new[] { Characters.TrimEnd('/') }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!path.EndsWith(".glb")) continue;
                    var clips = new System.Collections.Generic.List<AnimationClip>();
                    foreach (var a in AssetDatabase.LoadAllAssetsAtPath(path))
                        if (a is AnimationClip c && !c.name.StartsWith("__preview__")) clips.Add(c);
                    all.Add(new CharacterModel
                    {
                        key = System.IO.Path.GetFileNameWithoutExtension(path),
                        prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path),
                        clips = clips.ToArray(),
                    });
                }
                player.world.characterModels = all.ToArray();
                EditorUtility.SetDirty(player.world);
                Debug.Log($"OgreFalls: {all.Count} character models for people and creatures.");
            }

            // The free camera stays on the camera, switched off until F1.
            if (player.cam != null && player.cam.TryGetComponent<FlyCamera>(out var fly) && fly.enabled)
            {
                fly.enabled = false;
                EditorUtility.SetDirty(fly);
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
