using System.IO;
using System.Linq;
using FinalProject.Anchoring;
using FinalProject.Spectator;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace FinalProject.Editor
{
    /// <summary>
    /// The spectator screen (Task 35, design §5.11). <see cref="AddToScene"/> (called by
    /// FinalProjectSceneBuilder.Build) adds the "Spectator" root with SpectatorMode and its inactive
    /// "Spectator Camera". <see cref="BuildWindows"/> (menu Final Project > Build Spectator (Windows))
    /// builds the same scenes as a Windows player, which always starts as the spectator.
    /// </summary>
    public static class SpectatorBuilder
    {
        const string k_MaterialFolder = "Assets/FinalProject/Materials/Spectator";
        const string k_MarkerMaterialPath = k_MaterialFolder + "/SpectatorMarker.mat";
        const string k_MarkerShaderName = "FinalProject/SpectatorMarker";
        public const string WindowsBuildPath = "Builds/Spectator/HideAndShrinkSpectator.exe";

        static readonly Color k_Background = new Color(0.06f, 0.07f, 0.09f, 1f);

        /// <param name="disableWhenSpectating">Headset-only objects: XR rig, alignment, tiny mode, AR session, debug visuals.</param>
        public static void AddToScene(SharedWorldAnchor anchor, params GameObject[] disableWhenSpectating)
        {
            var root = new GameObject("Spectator");
            var mode = root.AddComponent<SpectatorMode>();

            var cameraObject = new GameObject("Spectator Camera");
            cameraObject.transform.SetParent(root.transform, false);
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = k_Background;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 30f;
            cameraObject.AddComponent<AudioListener>();
            var spectatorCamera = cameraObject.AddComponent<SpectatorCamera>();
            var markers = cameraObject.AddComponent<SpectatorHiderMarkers>();
            cameraObject.AddComponent<SpectatorOverlay>();
            cameraObject.SetActive(false); // SpectatorMode turns it on only when spectating

            var cameraSO = new SerializedObject(spectatorCamera);
            cameraSO.FindProperty("m_Anchor").objectReferenceValue = anchor;
            cameraSO.ApplyModifiedPropertiesWithoutUndo();

            var markersSO = new SerializedObject(markers);
            markersSO.FindProperty("m_Material").objectReferenceValue = EnsureMarkerMaterial();
            markersSO.ApplyModifiedPropertiesWithoutUndo();

            var modeSO = new SerializedObject(mode);
            modeSO.FindProperty("m_Anchor").objectReferenceValue = anchor;
            modeSO.FindProperty("m_SpectatorCamera").objectReferenceValue = cameraObject;
            var list = modeSO.FindProperty("m_DisableWhenSpectating");
            var objects = disableWhenSpectating.Where(o => o != null).ToArray();
            list.arraySize = objects.Length;
            for (var i = 0; i < objects.Length; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = objects[i];
            modeSO.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Saved as an asset so the shader is always in the build.</summary>
        static Material EnsureMarkerMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(k_MarkerMaterialPath);
            if (material != null)
                return material;
            var shader = Shader.Find(k_MarkerShaderName);
            if (shader == null)
            {
                Debug.LogError($"[SpectatorBuilder] Shader '{k_MarkerShaderName}' not found; no hider circles.");
                return null;
            }
            if (!AssetDatabase.IsValidFolder(k_MaterialFolder))
                AssetDatabase.CreateFolder("Assets/FinalProject/Materials", "Spectator");
            material = new Material(shader) { name = "SpectatorMarker" };
            AssetDatabase.CreateAsset(material, k_MarkerMaterialPath);
            return material;
        }

        /// <summary>
        /// Builds the enabled build-settings scenes for Windows 64-bit into <see cref="WindowsBuildPath"/>,
        /// then puts the Editor back on the build target it was on (Android for the headsets). Built with
        /// Mono: the project's Windows backend is IL2CPP, whose Windows module isn't installed, and the
        /// spectator doesn't need it. Resizable window on for this build. Both settings are put back afterwards.
        /// </summary>
        [MenuItem("Final Project/Build Spectator (Windows)")]
        public static void BuildWindows()
        {
            var previousTarget = EditorUserBuildSettings.activeBuildTarget;
            var previousGroup = BuildPipeline.GetBuildTargetGroup(previousTarget);
            var standalone = UnityEditor.Build.NamedBuildTarget.Standalone;
            var previousBackend = PlayerSettings.GetScriptingBackend(standalone);
            var previousResizable = PlayerSettings.resizableWindow;
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            Directory.CreateDirectory(Path.GetDirectoryName(WindowsBuildPath));
            BuildReport report;
            try
            {
                PlayerSettings.SetScriptingBackend(standalone, ScriptingImplementation.Mono2x);
                PlayerSettings.resizableWindow = true; // after F11 the window can be dragged to any size
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = scenes,
                    locationPathName = WindowsBuildPath,
                    target = BuildTarget.StandaloneWindows64,
                    targetGroup = BuildTargetGroup.Standalone,
                    options = BuildOptions.None,
                });
            }
            finally
            {
                PlayerSettings.SetScriptingBackend(standalone, previousBackend);
                PlayerSettings.resizableWindow = previousResizable;
                AssetDatabase.SaveAssets(); // write them back to ProjectSettings.asset, or the file keeps the build's values
            }
            var summary = report.summary;
            if (summary.result == BuildResult.Succeeded)
                Debug.Log($"[SpectatorBuilder] Built {WindowsBuildPath} ({summary.totalSize / (1024 * 1024)} MB, {summary.totalTime.TotalSeconds:F0} s).");
            else
                Debug.LogError($"[SpectatorBuilder] Spectator build {summary.result}: {summary.totalErrors} error(s). See the Console.");

            if (EditorUserBuildSettings.activeBuildTarget != previousTarget)
                EditorUserBuildSettings.SwitchActiveBuildTarget(previousGroup, previousTarget);
        }
    }
}
