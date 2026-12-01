using System.Linq;
using FinalProject.Anchoring;
using FinalProject.Board;
using FinalProject.DebugTools;
using FinalProject.Networking;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Meta;
using VelNet;

namespace FinalProject.Editor
{
    /// <summary>
    /// Builds Assets/Scenes/FinalProject.unity from scratch so the scene setup is reproducible and
    /// reviewable as code. Re-running it overwrites the scene, so make lasting scene edits either here
    /// or by hand after the last run (and then stop re-running it).
    ///
    /// The rig follows Assets/Scenes/PassthroughTest.unity (the minimal setup known to give
    /// passthrough over Link), not the MR template's SampleScene.
    /// </summary>
    public static class FinalProjectSceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/FinalProject.unity";
        // Meta Interaction SDK, Unity XR integration (Task 19). Loaded by GUID, as the SDK's own
        // "Add UnityXR Comprehensive Interaction Rig" wizard does (UnityXRComprehensiveInteractionRigWizard).
        const string k_XROriginCameraRigGuid = "f9f107e8ecae49048bda9d4fd7e1d1ec";       // XROriginCameraRig.prefab
        const string k_InteractionRigGuid = "5c149baf016750b42ac7e9cdbc905b96";          // UnityXRComprehensiveInteractionRig.prefab
        const string k_DebugMaterialPath = "Assets/FinalProject/Materials/DebugUnlitVertexColor.mat";
        const string k_DebugShaderName = "FinalProject/Debug/Unlit Vertex Color";

        // Simulated tag layout for Editor testing: opposite corners of a 0.6 m square board on a 75 cm
        // high table ahead of the player. With the yaw offset below, the board's edges line up with
        // the world axes in the Editor.
        static readonly Vector3 k_SimTagAPosition = new Vector3(-0.3f, 0.75f, 0.7f);
        static readonly Vector3 k_SimTagBPosition = new Vector3(0.3f, 0.75f, 1.3f);

        // The tags sit on opposite corners of a square board, so the A-to-B line is the board's
        // diagonal. Turning the anchor by -45 degrees lines its axes up with the board's edges, with
        // tag A at the board's (-X, -Z) corner and tag B at (+X, +Z). Assumes a square mat; for a
        // rectangular one use -atan(width / depth) in degrees instead.
        const float k_YawOffsetDegrees = -45f;

        // VelNet server. The lab's public test server for now; for the demo, switch these to the local
        // server on the travel router (Task 8, Step 7) and rebuild the scene.
        const string k_VelNetHost = "velnet-server.invalid";
        const int k_VelNetPort = 5002;

        [MenuItem("Final Project/Rebuild FinalProject Scene")]
        static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            if (System.IO.File.Exists(ScenePath) &&
                !EditorUtility.DisplayDialog("Rebuild FinalProject scene?",
                    $"This overwrites {ScenePath}. Hand edits to that scene will be lost.", "Rebuild", "Cancel"))
                return;
            Build();
        }

        /// <summary>Builds and saves the scene without prompts (for scripted use).</summary>
        public static void Build()
        {
            EnableCameraImageSupport();
            PlayerSettings.Android.forceInternetPermission = true; // Internet Access = Require, so Quest builds can reach VelNet
            EnsureSettingsAsset();
            var debugMaterial = EnsureDebugMaterial();
            var boardPrefab = BoardBuilder.Build(); // regenerate the city so the scene always uses the current layout
            PlayerPrefabBuilder.Build(); // networked avatar, spawned once per headset (loaded by path below)

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Light for future virtual content (debug geometry is unlit).
            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1f;
            light.shadows = LightShadows.None;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            // AR Session: drives the AR Foundation subsystems (camera/passthrough, anchors).
            new GameObject("AR Session").AddComponent<ARSession>();

            // XR rig: Unity's XR Origin (AR Foundation needs it for passthrough, camera images and
            // anchors) with Meta Interaction SDK's Unity XR interaction rig under it: hands and
            // controllers, merged, with Meta's grab interactors and hand visuals (Task 19).
            var rig = CreateRig(scene);
            if (rig == null)
                return;
            var xrOrigin = rig.GetComponent<XROrigin>();
            xrOrigin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor; // world Y = 0 at the real floor
            rig.AddComponent<ARAnchorManager>(); // for pinning the shared anchor to a spatial anchor

            var camera = xrOrigin.Camera;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0f, 0f, 0f, 0f); // alpha 0 = passthrough shows through
            camera.gameObject.AddComponent<ARCameraManager>();  // enables Meta passthrough + camera images
            camera.nearClipPlane = 0.01f; // hands and roofs come close to the eyes at the table

            // Shared world anchor: everything multiuser hangs off this.
            var anchorObject = new GameObject("Shared World Anchor");
            var anchor = anchorObject.AddComponent<SharedWorldAnchor>();

            // The city board lives in the anchor's frame: centered between the tags, street level at y = 0.
            // It stays hidden until this headset is aligned (BoardVisibility).
            if (boardPrefab != null)
            {
                var board = (GameObject)PrefabUtility.InstantiatePrefab(boardPrefab, scene);
                board.transform.SetParent(anchorObject.transform, false);
                var visibilitySO = new SerializedObject(board.GetComponent<BoardVisibility>());
                visibilitySO.FindProperty("m_Anchor").objectReferenceValue = anchor;
                visibilitySO.ApplyModifiedPropertiesWithoutUndo();
            }

            // Alignment: camera detector on the headset, simulated tags in the Editor.
            var alignmentObject = new GameObject("Anchor Alignment");
            var aligner = alignmentObject.AddComponent<AprilTagAnchorAligner>();
            var detector = alignmentObject.AddComponent<PassthroughAprilTagDetector>();
            var simulated = alignmentObject.AddComponent<SimulatedTagSource>();

            var simTagA = CreateSimulatedTag(alignmentObject.transform, "Simulated Tag 0", k_SimTagAPosition);
            var simTagB = CreateSimulatedTag(alignmentObject.transform, "Simulated Tag 1", k_SimTagBPosition);

            var detectorSO = new SerializedObject(detector);
            detectorSO.FindProperty("m_CameraManager").objectReferenceValue = camera.GetComponent<ARCameraManager>();
            detectorSO.FindProperty("m_Head").objectReferenceValue = camera.transform;
            detectorSO.ApplyModifiedPropertiesWithoutUndo();

            var simulatedSO = new SerializedObject(simulated);
            var tags = simulatedSO.FindProperty("m_Tags");
            tags.arraySize = 2;
            SetSimulatedTag(tags.GetArrayElementAtIndex(0), 0, simTagA);
            SetSimulatedTag(tags.GetArrayElementAtIndex(1), 1, simTagB);
            simulatedSO.ApplyModifiedPropertiesWithoutUndo();

            var alignerSO = new SerializedObject(aligner);
            alignerSO.FindProperty("m_Anchor").objectReferenceValue = anchor;
            alignerSO.FindProperty("m_Head").objectReferenceValue = camera.transform;
            alignerSO.FindProperty("m_YawOffsetDegrees").floatValue = k_YawOffsetDegrees;
            var sources = alignerSO.FindProperty("m_Sources");
            sources.arraySize = 2;
            sources.GetArrayElementAtIndex(0).objectReferenceValue = detector;
            sources.GetArrayElementAtIndex(1).objectReferenceValue = simulated;
            alignerSO.ApplyModifiedPropertiesWithoutUndo();

            // Networking: VelNetManager connects and logs in by itself; NetworkBootstrap joins the room
            // and spawns this player's avatar. A root object, since VelNet network objects can't nest.
            var velNetObject = new GameObject("VelNet");
            var velNetManager = velNetObject.AddComponent<VelNetManager>();
            velNetManager.host = k_VelNetHost;
            velNetManager.port = k_VelNetPort;
            velNetManager.autoLogin = true;
            velNetManager.autoReconnect = true;
            velNetManager.debugMessages = true; // join/leave logs while bringing networking up; revisit in Task 8
            var bootstrap = velNetObject.AddComponent<NetworkBootstrap>();
            // Loaded here rather than kept from Build(): creating the new scene can unload the asset
            // and leave a stale (null) reference.
            var playerPrefab = AssetDatabase.LoadAssetAtPath<NetworkObject>(PlayerPrefabBuilder.PrefabPath);
            if (playerPrefab != null)
            {
                // Every build must list the same prefabs, in the same order (VelNet spawns by name).
                velNetManager.prefabs.Add(playerPrefab);
                var bootstrapSO = new SerializedObject(bootstrap);
                bootstrapSO.FindProperty("m_PlayerPrefab").objectReferenceValue = playerPrefab;
                bootstrapSO.ApplyModifiedPropertiesWithoutUndo();
            }
            else
            {
                Debug.LogError("[FinalProjectSceneBuilder] No player prefab; avatars won't spawn.");
            }

            // TEMPORARY debug visuals.
            var debugObject = new GameObject("DEBUG Anchor Visuals");
            var debugView = debugObject.AddComponent<AnchorAlignmentDebugView>();
            var debugSO = new SerializedObject(debugView);
            debugSO.FindProperty("m_Aligner").objectReferenceValue = aligner;
            debugSO.FindProperty("m_Material").objectReferenceValue = debugMaterial;
            debugSO.FindProperty("m_Head").objectReferenceValue = camera.transform;
            debugSO.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuildSettingsFirst(ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[FinalProjectSceneBuilder] Built {ScenePath}.");
        }

        /// <summary>
        /// Builds the XR rig the way Meta's rig wizard does: its XR Origin camera rig, the Unity XR
        /// comprehensive interaction rig as a child, then the SDK's auto-wiring (which connects the
        /// rig's data sources to the origin, tracking space and camera). Then switches off what giant
        /// mode must not have (design §5.4): locomotion, and for bare hands everything but grabbing.
        /// </summary>
        static GameObject CreateRig(UnityEngine.SceneManagement.Scene scene)
        {
            var originPrefab = LoadByGuid<GameObject>(k_XROriginCameraRigGuid);
            var interactionPrefab = LoadByGuid<GameObject>(k_InteractionRigGuid);
            if (originPrefab == null || interactionPrefab == null)
            {
                Debug.LogError("[FinalProjectSceneBuilder] Meta Interaction SDK Unity XR prefabs not found. Is com.meta.xr.sdk.interaction installed?");
                return null;
            }

            var rig = (GameObject)PrefabUtility.InstantiatePrefab(originPrefab, scene);
            rig.name = "XR Origin (XR Rig)"; // other code and the plan refer to the rig by this name
            var interactionRig = (GameObject)PrefabUtility.InstantiatePrefab(interactionPrefab, rig.transform);
            Oculus.Interaction.Editor.UnityObjectAddedBroadcaster.HandleObjectWasAdded(interactionRig);
            ConfigureInteractionRig(interactionRig);
            return rig;
        }

        /// <summary>
        /// Giant mode (MR) has no locomotion: moving the rig slides every virtual object relative to the
        /// real room and breaks co-location with the table. Bare hands interact by touch only: they
        /// keep Meta's hand grab (pinch and palm) and lose the hand ray, distance grab, poke and the
        /// locomotion hand gestures. Controllers keep Meta's defaults (controller-driven hand grab,
        /// grip grab, ray) apart from locomotion.
        /// </summary>
        static void ConfigureInteractionRig(GameObject interactionRig)
        {
            var disabled = 0;
            void Disable(Transform root, string path)
            {
                var target = root.Find(path);
                if (target == null)
                {
                    Debug.LogWarning($"[FinalProjectSceneBuilder] Interaction rig has no '{root.name}/{path}'; it stays as the SDK set it.");
                    return;
                }
                target.gameObject.SetActive(false);
                PrefabUtility.RecordPrefabInstancePropertyModifications(target.gameObject);
                disabled++;
            }

            Disable(interactionRig.transform, "Locomotor");
            foreach (var side in new[] { "ComprehensiveInteractorsLeft", "ComprehensiveInteractorsRight" })
            {
                var interactors = interactionRig.transform.Find(side);
                if (interactors == null)
                {
                    Debug.LogWarning($"[FinalProjectSceneBuilder] Interaction rig has no '{side}'.");
                    continue;
                }
                Disable(interactors, "Interactors/Hand/HandPokeInteractor");
                Disable(interactors, "Interactors/Hand and No Controller/HandRayInteractor");
                Disable(interactors, "Interactors/Hand and No Controller/DistanceHandGrabInteractor");
                Disable(interactors, "Interactors/Hand and No Controller/LocomotionHandInteractorGroup");
                Disable(interactors, "Interactors/Controller/LocomotionControllerInteractorGroup");
            }
            Debug.Log($"[FinalProjectSceneBuilder] Interaction rig: disabled {disabled} objects (locomotion; hand ray, distance grab and poke).");
        }

        static T LoadByGuid<T>(string guid) where T : Object
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<T>(path);
        }

        static Transform CreateSimulatedTag(Transform parent, string name, Vector3 position)
        {
            var tag = new GameObject(name).transform;
            tag.SetParent(parent, false);
            tag.SetPositionAndRotation(position, Quaternion.identity); // flat on a level table
            return tag;
        }

        static void SetSimulatedTag(SerializedProperty element, int id, Transform transform)
        {
            element.FindPropertyRelative("id").intValue = id;
            element.FindPropertyRelative("transform").objectReferenceValue = transform;
        }

        /// <summary>Meta OpenXR only grants CPU camera images (and adds the camera permissions to the manifest) with this on.</summary>
        static void EnableCameraImageSupport()
        {
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            var feature = settings != null ? settings.GetFeature<ARCameraFeature>() : null;
            if (feature == null)
            {
                Debug.LogWarning("[FinalProjectSceneBuilder] Meta Quest Camera feature not found for Android; enable 'Camera Image Support' by hand.");
                return;
            }
            if (!feature.enabled || !feature.cameraImageSupportEnabled)
            {
                feature.enabled = true;
                feature.cameraImageSupportEnabled = true;
                EditorUtility.SetDirty(feature);
                Debug.Log("[FinalProjectSceneBuilder] Enabled Meta Quest Camera 'Camera Image Support' (Android).");
            }
        }

        public const string SettingsAssetPath = "Assets/FinalProject/Resources/" + TableTopSettings.ResourceName + ".asset";

        /// <summary>
        /// Creates the shared TableTopSettings asset with default values if it doesn't exist yet. Never
        /// overwrites an existing one, so values tuned on a headset survive scene rebuilds.
        /// </summary>
        public static TableTopSettings EnsureSettingsAsset()
        {
            var settings = AssetDatabase.LoadAssetAtPath<TableTopSettings>(SettingsAssetPath);
            if (settings != null)
                return settings;

            var folder = System.IO.Path.GetDirectoryName(SettingsAssetPath)?.Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(folder))
                AssetDatabase.CreateFolder("Assets/FinalProject", "Resources");

            settings = ScriptableObject.CreateInstance<TableTopSettings>();
            AssetDatabase.CreateAsset(settings, SettingsAssetPath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[FinalProjectSceneBuilder] Created {SettingsAssetPath} with default values.");
            return settings;
        }

        static Material EnsureDebugMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(k_DebugMaterialPath);
            if (material != null)
                return material;
            var shader = Shader.Find(k_DebugShaderName);
            if (shader == null)
            {
                Debug.LogError($"[FinalProjectSceneBuilder] Shader '{k_DebugShaderName}' not found.");
                return null;
            }
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(k_DebugMaterialPath));
            material = new Material(shader) { name = "DebugUnlitVertexColor" };
            AssetDatabase.CreateAsset(material, k_DebugMaterialPath);
            return material;
        }

        static void AddSceneToBuildSettingsFirst(string path)
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != path).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
