using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace OgreFalls.EditorTools
{
    /// <summary>
    /// One-time project setup, run the first time the project is opened (the project was written by hand, not from
    /// a Unity template): makes the URP pipeline asset and switches the project to it. Safe to run again.
    /// Also on the menu: OgreFalls > Set Up Project.
    /// </summary>
    [InitializeOnLoad]
    static class SetupProject
    {
        const string PipelinePath = "Assets/OgreFalls/Settings/OgreFallsURP.asset";
        const string RendererPath = "Assets/OgreFalls/Settings/OgreFallsURP_Renderer.asset";

        static SetupProject() => EditorApplication.delayCall += () =>
        {
            if (GraphicsSettings.defaultRenderPipeline == null) Run();
        };

        [MenuItem("OgreFalls/Set Up Project")]
        public static void Run()
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (pipeline == null)
            {
                if (!AssetDatabase.IsValidFolder("Assets/OgreFalls/Settings"))
                    AssetDatabase.CreateFolder("Assets/OgreFalls", "Settings");

                var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, RendererPath);

                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                pipeline.supportsHDR = true;
                pipeline.msaaSampleCount = 4;
                pipeline.shadowDistance = 120f;
                pipeline.shadowCascadeCount = 4;
                AssetDatabase.CreateAsset(pipeline, PipelinePath);
                AssetDatabase.SaveAssets();
            }

            GraphicsSettings.defaultRenderPipeline = pipeline;
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = pipeline;
            }
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.companyName = "OgreFalls";
            PlayerSettings.productName = "Ogre Falls";
            PlayerSettings.bundleVersion = "7.0.0-unity";
            AssetDatabase.SaveAssets();
            Debug.Log("OgreFalls: project set up for URP.");
        }
    }
}
