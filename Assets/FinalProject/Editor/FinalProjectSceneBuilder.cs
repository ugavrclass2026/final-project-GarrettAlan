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
        // XRI's hands rig: a prefab variant of the Starter Assets "XR Origin (XR Rig)" that adds Left/Right
        // Hand objects (pinch-grab Near-Far and Poke interactors) wired into its XRInputModalityManager,
        // so giants can use bare hands or controllers, switched automatically (design §5.4, Task 18).
        // Being a variant, it keeps the starter rig's names (Camera Offset/Left Controller, Locomotion).
        const string k_XROriginPrefabPath = "Assets/Samples/XR Interaction Toolkit/3.5.1/Hands Interaction Demo/Prefabs/XR Origin Hands (XR Rig).prefab";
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

            // XR rig: XRI hands rig (controllers + tracked hands, switched automatically by its modality manager).
            var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(k_XROriginPrefabPath);
            if (rigPrefab == null)
            {
                Debug.LogError($"[FinalProjectSceneBuilder] Missing {k_XROriginPrefabPath}. Import the XRI 'Hands Interaction Demo' sample.");
                return;
            }
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab, scene);
            rig.name = "XR Origin (XR Rig)"; // other code and the plan refer to the rig by this name
            ConfigureHandInteractors(rig);
            HideLocalControllerModels(rig);
            var xrOrigin = rig.GetComponent<XROrigin>();
            xrOrigin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor; // world Y = 0 at the real floor
            rig.AddComponent<ARAnchorManager>(); // for pinning the shared anchor to a spatial anchor
            BoardBuilder.AddGiantOnlyLayerToInteractors(rig); // so giants' hands and controllers can lift roofs

            // In MR the rig must never move: moving it slides every virtual object relative to the real
            // room, which breaks co-location with the table. The starter rig's locomotion (move, turn,
            // teleport, grab-move, climb, jump, and gravity, which makes the rig fall forever with no
            // floor collider) is therefore off. Tiny (VR) mode will turn on only what it needs.
            var locomotion = rig.transform.Find("Locomotion");
            if (locomotion != null)
                locomotion.gameObject.SetActive(false);
            else
                Debug.LogWarning("[FinalProjectSceneBuilder] Couldn't find the rig's Locomotion object to disable.");

            var camera = xrOrigin.Camera;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0f, 0f, 0f, 0f); // alpha 0 = passthrough shows through
            camera.gameObject.AddComponent<ARCameraManager>();  // enables Meta passthrough + camera images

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
        /// Bare hands interact by touch only (design §5.4): reach the object and pinch it. Each hand's
        /// Near-Far interactor keeps near casting but loses far casting, which also hides its ray line
        /// (XRI only shows the curve while far casting is on). Each hand's Poke interactor is turned off
        /// as well, since nothing is meant to be pressed by touch; turn it back on if hand UI is added.
        /// Controllers keep their interactors.
        /// </summary>
        static void ConfigureHandInteractors(GameObject rig)
        {
            var nearFar = 0;
            var poke = 0;
            var gestureDetectorsDisabled = 0;
            var removedListeners = 0;
            foreach (var handName in new[] { "Left Hand", "Right Hand" })
            {
                var hand = rig.transform.Find("Camera Offset/" + handName);
                if (hand == null)
                {
                    Debug.LogWarning($"[FinalProjectSceneBuilder] Couldn't find the rig's '{handName}'; bare hands keep their default interactors.");
                    continue;
                }

                foreach (var interactor in hand.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Interactors.NearFarInteractor>(true))
                {
                    interactor.enableFarCasting = false;
                    interactor.enableNearCasting = true;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(interactor);
                    nearFar++;
                }

                var pokeObjects = new System.Collections.Generic.List<Object>();
                foreach (var interactor in hand.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Interactors.XRPokeInteractor>(true))
                {
                    interactor.gameObject.SetActive(false);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(interactor.gameObject);
                    pokeObjects.Add(interactor.gameObject);
                    poke++;
                }

                // The hands rig's gesture scripts would undo the two settings above at runtime:
                // - PokeGestureDetector turns far casting off while the index finger points and back ON
                //   when it relaxes (so poke and rays don't fight). With poke off and far casting off for
                //   good it has no job, so its calls are removed and it is disabled.
                // - MetaSystemGestureDetector hides the hand's Poke and Near-Far interactors during the Meta
                //   system gesture (palm toward the face) and re-activates them afterwards, which would turn
                //   Poke back on. Only its Poke calls are removed; hiding Near-Far during the gesture stays,
                //   so opening the Meta menu never grabs a roof.
                foreach (var behaviour in hand.GetComponents<MonoBehaviour>())
                {
                    if (behaviour == null)
                        continue;
                    var typeName = behaviour.GetType().Name;
                    if (typeName == "PokeGestureDetector")
                    {
                        removedListeners += RemovePersistentCalls(behaviour, new[] { "m_PokeGestureStarted", "m_PokeGestureEnded" },
                            call => call.FindPropertyRelative("m_MethodName").stringValue == "set_enableFarCasting");
                        behaviour.enabled = false;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(behaviour);
                        gestureDetectorsDisabled++;
                    }
                    else if (typeName == "MetaSystemGestureDetector")
                    {
                        removedListeners += RemovePersistentCalls(behaviour, new[] { "m_SystemGestureStarted", "m_SystemGestureEnded" },
                            call => pokeObjects.Contains(call.FindPropertyRelative("m_Target").objectReferenceValue));
                    }
                }
            }
            Debug.Log($"[FinalProjectSceneBuilder] Hands are touch-only: far casting off on {nearFar} Near-Far interactors, {poke} Poke interactors disabled, " +
                      $"{gestureDetectorsDisabled} poke gesture detectors disabled, {removedListeners} gesture listeners removed.");
        }

        /// <summary>
        /// The real controllers are visible in passthrough, so a virtual model on top only doubles them
        /// (design §5.4). Hide each controller's model and the small pointer mesh on its Poke interactor;
        /// the interaction rays stay.
        /// </summary>
        static void HideLocalControllerModels(GameObject rig)
        {
            var hidden = 0;
            foreach (var side in new[] { "Left", "Right" })
            {
                var controller = rig.transform.Find($"Camera Offset/{side} Controller");
                if (controller == null)
                {
                    Debug.LogWarning($"[FinalProjectSceneBuilder] Couldn't find the rig's '{side} Controller'; its model stays visible.");
                    continue;
                }
                var model = controller.Find($"{side} Controller Visual");
                if (model != null)
                {
                    model.gameObject.SetActive(false);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(model.gameObject);
                    hidden++;
                }
                var poke = controller.Find("Poke Interactor");
                if (poke != null)
                {
                    foreach (var pointer in poke.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        pointer.enabled = false;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(pointer);
                        hidden++;
                    }
                }
            }
            Debug.Log($"[FinalProjectSceneBuilder] Hid {hidden} local controller meshes (models and poke pointers); rays stay.");
        }

        /// <summary>Deletes the persistent (Inspector-assigned) calls matching <paramref name="shouldRemove"/> from UnityEvent fields.</summary>
        static int RemovePersistentCalls(MonoBehaviour behaviour, string[] eventFields, System.Func<SerializedProperty, bool> shouldRemove)
        {
            var so = new SerializedObject(behaviour);
            var removed = 0;
            foreach (var field in eventFields)
            {
                var calls = so.FindProperty(field + ".m_PersistentCalls.m_Calls");
                if (calls == null)
                {
                    Debug.LogWarning($"[FinalProjectSceneBuilder] {behaviour.GetType().Name} has no event '{field}'; the hands rig may have changed.");
                    continue;
                }
                for (var i = calls.arraySize - 1; i >= 0; i--)
                {
                    if (!shouldRemove(calls.GetArrayElementAtIndex(i)))
                        continue;
                    calls.DeleteArrayElementAtIndex(i);
                    removed++;
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.RecordPrefabInstancePropertyModifications(behaviour);
            return removed;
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
