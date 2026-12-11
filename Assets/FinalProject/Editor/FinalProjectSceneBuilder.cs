using System.Linq;
using FinalProject.Anchoring;
using FinalProject.Board;
using FinalProject.DebugTools;
using FinalProject.Networking;
using Meta.XR;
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
        // The XR rig is a hand-configured prefab (Task 19): a variant of Meta's OVRCameraRig with the
        // Interaction SDK's OVR comprehensive interaction rig, a Unity XR Origin, AR Foundation's
        // ARCameraManager (passthrough only) and ARAnchorManager, RigInteractionModes,
        // touch-only hands and locomotion off. Edit it in Prefab Mode; this builder only places it.
        public const string RigPrefabPath = "Assets/FinalProject/Prefabs/XRCameraRig.prefab";
        const string k_DebugMaterialPath = "Assets/FinalProject/Materials/DebugUnlitVertexColor.mat";
        const string k_DebugShaderName = "FinalProject/Debug/Unlit Vertex Color";

        // Simulated tag layout for Editor testing: opposite corners of the 0.6 m square tag mat on a
        // 75 cm high table ahead of the player. The 1.25 x 0.85 m city board (Task 23) is centered on
        // the mat and overhangs it, long side along anchor X. With the yaw offset below, the board's
        // edges line up with the world axes in the Editor.
        static readonly Vector3 k_SimTagAPosition = new Vector3(-0.3f, 0.75f, 0.7f);
        static readonly Vector3 k_SimTagBPosition = new Vector3(0.3f, 0.75f, 1.3f);

        // The tags sit on opposite corners of a square board, so the A-to-B line is the board's
        // diagonal. Turning the anchor by -45 degrees lines its axes up with the board's edges, with
        // tag A at the board's (-X, -Z) corner and tag B at (+X, +Z). Assumes a square mat; for a
        // rectangular one use -atan(width / depth) in degrees instead.
        const float k_YawOffsetDegrees = -45f;

        // AprilTag alignment tuning, set in the Inspector on 3 Dec 2026 while testing Passthrough Camera
        // Access on the headset (Task 22), and kept here so a rebuild doesn't reset them to the
        // components' defaults (30 samples, 15 detections per second).
        const int k_SamplesPerTag = 20;
        const int k_MaxDetectionsPerSecond = 10;

        // VelNet server placeholder. The repo is public and must not name the lab's server (Task 40):
        // the real "host:port" lives in the git-ignored Assets/FinalProject/Resources/VelNetServer.txt,
        // which NetworkBootstrap applies at startup, before VelNet connects.
        const string k_VelNetHost = "velnet-server.invalid";
        const int k_VelNetPort = 5000;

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
            ConfigurePassthroughCameraAccess();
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
            var arSession = new GameObject("AR Session").AddComponent<ARSession>().gameObject;

            // XR rig: the hand-configured rig prefab (see RigPrefabPath). The builder doesn't change it;
            // it checks the pieces the rest of the scene depends on and wires them below.
            var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RigPrefabPath);
            if (rigPrefab == null)
            {
                Debug.LogError($"[FinalProjectSceneBuilder] Missing {RigPrefabPath}. The scene needs the XR rig prefab.");
                return;
            }
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab, scene);
            if (!ValidateRig(rig, out var xrOrigin, out var camera, out var cameraManager, out var anchorManager))
                return;

            // Shared world anchor: everything multiuser hangs off this.
            var anchorObject = new GameObject("Shared World Anchor");
            var anchor = anchorObject.AddComponent<SharedWorldAnchor>();
            var anchorSO = new SerializedObject(anchor);
            anchorSO.FindProperty("m_AnchorManager").objectReferenceValue = anchorManager;
            anchorSO.ApplyModifiedPropertiesWithoutUndo();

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

            // The detector's camera images: Meta Passthrough Camera Access (MR Utility Kit). Disabled here;
            // the detector turns it on while it looks for the tags and off when alignment stops.
            var cameraAccess = CreatePassthroughCameraAccess(alignmentObject.transform);
            var detectorSO = new SerializedObject(detector);
            detectorSO.FindProperty("m_CameraAccess").objectReferenceValue = cameraAccess;
            detectorSO.FindProperty("m_TrackingSpace").objectReferenceValue = FindChild(rig, "TrackingSpace");
            detectorSO.FindProperty("m_MaxDetectionsPerSecond").intValue = k_MaxDetectionsPerSecond;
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
            alignerSO.FindProperty("m_SamplesPerTag").intValue = k_SamplesPerTag;
            var sources = alignerSO.FindProperty("m_Sources");
            sources.arraySize = 2;
            sources.GetArrayElementAtIndex(0).objectReferenceValue = detector;
            sources.GetArrayElementAtIndex(1).objectReferenceValue = simulated;
            alignerSO.ApplyModifiedPropertiesWithoutUndo();

            // Manual fallback (Task 2): touch tag A then tag B with the right controller, trigger at each.
            var manualAligner = alignmentObject.AddComponent<ManualTwoPointAligner>();
            var manualSO = new SerializedObject(manualAligner);
            manualSO.FindProperty("m_Anchor").objectReferenceValue = anchor;
            manualSO.FindProperty("m_Aligner").objectReferenceValue = aligner;
            manualSO.FindProperty("m_Head").objectReferenceValue = camera.transform;
            manualSO.FindProperty("m_Tip").objectReferenceValue = FindRightHandAnchor(rig);
            manualSO.ApplyModifiedPropertiesWithoutUndo();

            // Instructions for the fallback: shown when the camera can't find the tags, or with Y (Task 2 Step 2b).
            var helpPanel = alignmentObject.AddComponent<AlignmentHelpPanel>();
            var helpSO = new SerializedObject(helpPanel);
            helpSO.FindProperty("m_Aligner").objectReferenceValue = aligner;
            helpSO.FindProperty("m_ManualAligner").objectReferenceValue = manualAligner;
            helpSO.FindProperty("m_Anchor").objectReferenceValue = anchor;
            helpSO.FindProperty("m_Head").objectReferenceValue = camera.transform;
            helpSO.FindProperty("m_BackgroundMaterial").objectReferenceValue = debugMaterial;
            helpSO.ApplyModifiedPropertiesWithoutUndo();

            // Tiny mode (Task 7): shrinking into the board and growing out, plus the fade that hides the jump.
            // On its own object rather than on the rig, because the builder never changes the rig prefab.
            var tinyModeObject = new GameObject("Tiny Mode");
            var fader = tinyModeObject.AddComponent<FinalProject.Players.ScreenFader>();
            var faderSO = new SerializedObject(fader);
            faderSO.FindProperty("m_Camera").objectReferenceValue = camera;
            faderSO.FindProperty("m_Material").objectReferenceValue = EnsureScreenFadeMaterial();
            faderSO.ApplyModifiedPropertiesWithoutUndo();
            var modeController = tinyModeObject.AddComponent<FinalProject.Players.LocalModeController>();
            var modeSO = new SerializedObject(modeController);
            modeSO.FindProperty("m_Anchor").objectReferenceValue = anchor;
            modeSO.FindProperty("m_Rig").objectReferenceValue = rig.transform;
            modeSO.FindProperty("m_Camera").objectReferenceValue = camera;
            modeSO.FindProperty("m_CameraManager").objectReferenceValue = cameraManager;
            modeSO.FindProperty("m_RigModes").objectReferenceValue = rig.GetComponentInChildren<FinalProject.Players.RigInteractionModes>(true);
            modeSO.FindProperty("m_Fader").objectReferenceValue = fader;
            var disableWhileTiny = modeSO.FindProperty("m_DisableWhileTiny");
            disableWhileTiny.arraySize = 3;
            disableWhileTiny.GetArrayElementAtIndex(0).objectReferenceValue = aligner;
            disableWhileTiny.GetArrayElementAtIndex(1).objectReferenceValue = manualAligner;
            disableWhileTiny.GetArrayElementAtIndex(2).objectReferenceValue = helpPanel;
            modeSO.ApplyModifiedPropertiesWithoutUndo();

            // Point-and-shrink (Task 7): hold A, point at a street, let go. The figure marks the spot. Built at runtime under the anchor.
            var figure = tinyModeObject.AddComponent<FinalProject.Players.ShrinkFigure>();
            var figureSO = new SerializedObject(figure);
            figureSO.FindProperty("m_Anchor").objectReferenceValue = anchor;
            figureSO.FindProperty("m_ModeController").objectReferenceValue = modeController;
            figureSO.FindProperty("m_Head").objectReferenceValue = camera.transform;
            figureSO.FindProperty("m_Material").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<Material>("Assets/FinalProject/Materials/Avatar/AvatarTinted.mat");
            figureSO.FindProperty("m_LineMaterial").objectReferenceValue = debugMaterial;
            figureSO.ApplyModifiedPropertiesWithoutUndo();

            // Status text (Task 7): connection status above the nearest board edge for giants, "Hold B to grow" for tiny players.
            var hud = tinyModeObject.AddComponent<FinalProject.Players.StatusHud>();
            var hudSO = new SerializedObject(hud);
            hudSO.FindProperty("m_Anchor").objectReferenceValue = anchor;
            hudSO.FindProperty("m_ModeController").objectReferenceValue = modeController;
            hudSO.FindProperty("m_Head").objectReferenceValue = camera.transform;
            hudSO.FindProperty("m_LeftHand").objectReferenceValue = FindNamedChild(rig, "LeftHandAnchor");
            hudSO.ApplyModifiedPropertiesWithoutUndo();

            // Catching (Task 24): a giant grabs a tiny player (pinch, fist, or controller grip/trigger) to catch them;
            // the caught player sees "Caught!" and grows back out to the table.
            var catcher = tinyModeObject.AddComponent<FinalProject.Players.GiantCatcher>();
            var catcherSO = new SerializedObject(catcher);
            catcherSO.FindProperty("m_Anchor").objectReferenceValue = anchor;
            catcherSO.FindProperty("m_ModeController").objectReferenceValue = modeController;
            catcherSO.FindProperty("m_Head").objectReferenceValue = camera.transform;
            catcherSO.ApplyModifiedPropertiesWithoutUndo();

            // "A giant is near" (Task 32): tiny players' view edges darken as a giant's hand or head comes within 15 cm (table).
            var vignette = tinyModeObject.AddComponent<FinalProject.Players.GiantProximityVignette>();
            var vignetteSO = new SerializedObject(vignette);
            vignetteSO.FindProperty("m_Camera").objectReferenceValue = camera;
            vignetteSO.FindProperty("m_Material").objectReferenceValue = EnsureVignetteMaterial();
            vignetteSO.FindProperty("m_ModeController").objectReferenceValue = modeController;
            vignetteSO.ApplyModifiedPropertiesWithoutUndo();

            // Sounds and music (Task 33): clips from Assets/FinalProject/Audio, named like the GameSound values.
            GameSoundsBuilder.AddTo(tinyModeObject);

            // "Last seen" pings during a game (Task 26): giants see where each hider was every few seconds.
            var pings = tinyModeObject.AddComponent<FinalProject.Players.HiderPings>();
            var pingsSO = new SerializedObject(pings);
            pingsSO.FindProperty("m_Anchor").objectReferenceValue = anchor;
            pingsSO.FindProperty("m_ModeController").objectReferenceValue = modeController;
            pingsSO.FindProperty("m_Material").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<Material>("Assets/FinalProject/Materials/Avatar/AvatarTinted.mat");
            pingsSO.ApplyModifiedPropertiesWithoutUndo();

            // Hider briefing (Task 38): the rules panel tiny players see while they wait for a game.
            var briefing = tinyModeObject.AddComponent<FinalProject.Players.HiderBriefing>();
            var briefingSO = new SerializedObject(briefing);
            briefingSO.FindProperty("m_InvisibilityIcon").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/FinalProject/Textures/PowerUps/PowerUpInvisibility.png");
            briefingSO.FindProperty("m_ImmunityIcon").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/FinalProject/Textures/PowerUps/PowerUpImmunity.png");
            briefingSO.FindProperty("m_LaunchIcon").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/FinalProject/Textures/Pads/PadIconLaunch.png");
            briefingSO.FindProperty("m_TeleportIcon").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/FinalProject/Textures/Pads/PadIconTeleport.png");
            briefingSO.ApplyModifiedPropertiesWithoutUndo();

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

            // Hide-and-seek game state (Task 25): one VelNet scene object, a root object since network
            // objects can't nest. A giant holds X to start/end a game; while it's on, everyone is locked
            // into their mode unless caught.
            var gameRoot = new GameObject("Hide And Seek Game");
            var game = gameRoot.AddComponent<FinalProject.Players.HideAndSeekGame>();
            var gameNetworkObject = gameRoot.AddComponent<NetworkObject>();
            gameNetworkObject.isSceneObject = true;
            gameNetworkObject.sceneNetworkId = FinalProject.Players.HideAndSeekGame.SceneNetworkId;
            gameNetworkObject.syncedComponents = new System.Collections.Generic.List<NetworkComponent> { game };
            game.networkObject = gameNetworkObject;

            // Power-ups (Task 30): the game state for the PowerUpPads placed in Board Extras.
            PowerUpBuilder.AddToScene(anchor);

            // TEMPORARY debug visuals.
            var debugObject = new GameObject("DEBUG Anchor Visuals");
            var debugView = debugObject.AddComponent<AnchorAlignmentDebugView>();
            var debugSO = new SerializedObject(debugView);
            debugSO.FindProperty("m_Aligner").objectReferenceValue = aligner;
            debugSO.FindProperty("m_Material").objectReferenceValue = debugMaterial;
            debugSO.FindProperty("m_Head").objectReferenceValue = camera.transform;
            debugSO.ApplyModifiedPropertiesWithoutUndo();

            // Spectator screen (Task 35): a Windows build of this scene watches the room from a fixed camera.
            // Everything the headsets need for themselves is switched off there before it wakes up.
            SpectatorBuilder.AddToScene(anchor, rig, alignmentObject, tinyModeObject, arSession, debugObject);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuildSettingsFirst(ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[FinalProjectSceneBuilder] Built {ScenePath}.");
        }

        /// <summary>
        /// Checks the rig prefab has what the rest of the scene needs: an XR Origin with its camera and
        /// floor offset (AR Foundation uses it for session space), ARCameraManager on that camera with a
        /// transparent background (Unity passthrough; AprilTag images come from Passthrough Camera Access), ARAnchorManager
        /// (spatial anchor for the board) and RigInteractionModes (tiny mode turns locomotion on).
        /// Logs every problem; returns false only when the scene can't be wired.
        /// </summary>
        static bool ValidateRig(GameObject rig, out XROrigin origin, out Camera camera,
            out ARCameraManager cameraManager, out ARAnchorManager anchorManager)
        {
            origin = rig.GetComponentInChildren<XROrigin>(true);
            camera = origin != null ? origin.Camera : null;
            cameraManager = camera != null ? camera.GetComponent<ARCameraManager>() : null;
            anchorManager = rig.GetComponentInChildren<ARAnchorManager>(true);

            if (origin == null || camera == null)
            {
                Debug.LogError($"[FinalProjectSceneBuilder] {RigPrefabPath} needs an XR Origin with its Camera set (CenterEyeAnchor).");
                return false;
            }
            if (origin.CameraFloorOffsetObject == null)
                Debug.LogWarning("[FinalProjectSceneBuilder] Rig XR Origin has no Camera Floor Offset Object; set it to TrackingSpace.");
            if (cameraManager == null)
                Debug.LogError("[FinalProjectSceneBuilder] Rig camera has no ARCameraManager: no passthrough.");
            if (camera.clearFlags != CameraClearFlags.SolidColor || camera.backgroundColor.a > 0f)
                Debug.LogWarning("[FinalProjectSceneBuilder] Rig camera background isn't a solid color with alpha 0; passthrough won't show through.");
            if (anchorManager == null)
                Debug.LogWarning("[FinalProjectSceneBuilder] Rig has no ARAnchorManager; the board won't be pinned to a spatial anchor.");
            if (rig.GetComponentInChildren<FinalProject.Players.RigInteractionModes>(true) == null)
                Debug.LogWarning("[FinalProjectSceneBuilder] Rig has no RigInteractionModes; tiny mode can't switch locomotion on.");
            foreach (var behaviour in rig.GetComponentsInChildren<MonoBehaviour>(true))
                if (behaviour != null && behaviour.GetType().Name == "OVRPassthroughLayer")
                    Debug.LogWarning($"[FinalProjectSceneBuilder] Rig has an OVRPassthroughLayer on '{behaviour.name}'; passthrough should come from Unity's ARCameraManager only.");
            return true;
        }

        /// <summary>
        /// The OVR rig's RightHandAnchor (TrackingSpace/RightHandAnchor), which follows the right
        /// controller while one is held. Manual alignment (Task 2) measures from it. If it isn't in the
        /// prefab, ManualTwoPointAligner finds it at runtime through OVRCameraRig.rightHandAnchor.
        /// </summary>
        static Transform FindNamedChild(GameObject root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name)
                    return t;
            return null;
        }

        static Transform FindRightHandAnchor(GameObject rig)
        {
            foreach (var t in rig.GetComponentsInChildren<Transform>(true))
                if (t.name == "RightHandAnchor")
                    return t;
            Debug.LogWarning("[FinalProjectSceneBuilder] No 'RightHandAnchor' in the rig prefab; manual alignment will look it up at runtime.");
            return null;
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

        /// <summary>
        /// The left passthrough camera at 1280x960 (Meta's default size, 4:3). Starts disabled: the
        /// detector enables it, so the camera only runs while the tags are being looked for.
        /// </summary>
        static PassthroughCameraAccess CreatePassthroughCameraAccess(Transform parent)
        {
            var cameraObject = new GameObject("Passthrough Camera Access");
            cameraObject.transform.SetParent(parent, false);
            var cameraAccess = cameraObject.AddComponent<PassthroughCameraAccess>();
            cameraAccess.CameraPosition = PassthroughCameraAccess.CameraPositionType.Left;
            cameraAccess.RequestedResolution = new Vector2Int(1280, 960);
            cameraAccess.enabled = false;
            return cameraAccess;
        }

        static Transform FindChild(GameObject root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name)
                    return t;
            Debug.LogWarning($"[FinalProjectSceneBuilder] No '{name}' in the rig prefab; it will be looked up at runtime.");
            return null;
        }

        /// <summary>
        /// Camera settings for the AprilTag detector (Task 22):
        ///   - Meta OpenXR "Camera Image Support" OFF. AR Foundation's CPU images stall after a few
        ///     seconds on Quest (AImageReader -30001), and with it on Meta OpenXR also opens the same
        ///     passthrough camera that Passthrough Camera Access uses. The Meta Quest Camera feature
        ///     itself stays on: ARCameraManager still drives passthrough.
        ///   - Meta XR project config: Passthrough Camera Access enabled and passthrough supported, so
        ///     the build gets the HEADSET_CAMERA permission and the camera feature.
        /// Changes the existing settings objects in place; never regenerates
        /// OpenXRPackageSettings.asset (that resets every OpenXR feature).
        /// </summary>
        static void ConfigurePassthroughCameraAccess()
        {
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            var feature = settings != null ? settings.GetFeature<ARCameraFeature>() : null;
            if (feature == null)
            {
                Debug.LogWarning("[FinalProjectSceneBuilder] Meta Quest Camera feature not found for Android; turn 'Camera Image Support' off by hand.");
            }
            else if (!feature.enabled || feature.cameraImageSupportEnabled)
            {
                feature.enabled = true;
                feature.cameraImageSupportEnabled = false;
                EditorUtility.SetDirty(feature);
                Debug.Log("[FinalProjectSceneBuilder] Meta Quest Camera: feature on, 'Camera Image Support' off (Android).");
            }

            var config = OVRProjectConfig.CachedProjectConfig;
            if (config == null)
            {
                Debug.LogWarning("[FinalProjectSceneBuilder] Meta XR project config not loaded; enable Passthrough Camera Access in it by hand.");
                return;
            }
            if (!config.isPassthroughCameraAccessEnabled || config.insightPassthroughSupport == OVRProjectConfig.FeatureSupport.None)
            {
                config.isPassthroughCameraAccessEnabled = true;
                if (config.insightPassthroughSupport == OVRProjectConfig.FeatureSupport.None)
                    config.insightPassthroughSupport = OVRProjectConfig.FeatureSupport.Supported;
                OVRProjectConfig.CommitProjectConfig(config);
                Debug.Log("[FinalProjectSceneBuilder] Meta XR project config: Passthrough Camera Access enabled.");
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

        const string k_ScreenFadeMaterialPath = "Assets/FinalProject/Materials/ScreenFade.mat";
        const string k_VignetteMaterialPath = "Assets/FinalProject/Materials/Vignette.mat";
        const string k_VignetteShaderName = "FinalProject/Vignette";

        /// <summary>The giant-near vignette's material (Task 32): an asset, so the shader is always in the build.</summary>
        static Material EnsureVignetteMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(k_VignetteMaterialPath);
            if (material != null)
                return material;
            var shader = Shader.Find(k_VignetteShaderName);
            if (shader == null)
            {
                Debug.LogError($"[FinalProjectSceneBuilder] Shader '{k_VignetteShaderName}' not found; no giant-near vignette.");
                return null;
            }
            material = new Material(shader) { name = "Vignette" };
            AssetDatabase.CreateAsset(material, k_VignetteMaterialPath);
            return material;
        }
        const string k_ScreenFadeShaderName = "FinalProject/Screen Fade";

        /// <summary>The material for ScreenFader. Saved as an asset so the shader is always in the build.</summary>
        static Material EnsureScreenFadeMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(k_ScreenFadeMaterialPath);
            if (material != null)
                return material;
            var shader = Shader.Find(k_ScreenFadeShaderName);
            if (shader == null)
            {
                Debug.LogError($"[FinalProjectSceneBuilder] Shader '{k_ScreenFadeShaderName}' not found; shrinking and growing won't fade.");
                return null;
            }
            material = new Material(shader) { name = "ScreenFade" };
            AssetDatabase.CreateAsset(material, k_ScreenFadeMaterialPath);
            return material;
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
