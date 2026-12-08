using System;
using System.Collections;
using System.Collections.Generic;
using FinalProject.Anchoring;
using FinalProject.Board;
using Oculus.Interaction.Locomotion;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;
using MetaCharacterController = Oculus.Interaction.Locomotion.CharacterController;

namespace FinalProject.Players
{
    /// <summary>
    /// Shrinking into the board and growing back out, on this headset (design §4, §5.5, §5.6; Task 7).
    ///
    /// Shrink: fade out → remember the rig's pose → scale this headset's copy of the board up by S
    /// around the player with <see cref="SharedWorldAnchor.SetLocalViewOverride"/> (the chosen street
    /// point lands under their feet, see <see cref="TinyViewMath"/>) → passthrough off (opaque sky) →
    /// Meta's locomotion on (smooth move + snap turn; teleport and step stay off: a teleporting tiny
    /// avatar would pop around the board for the giants) → bare-hand interactors and roof grabbing off
    /// → aligners off → fade in. The rig itself is never scaled.
    ///
    /// Grow: the reverse. The rig goes back to its saved pose before the board goes back on the table,
    /// because the spatial anchor that pins the board lives under the rig's tracking space.
    ///
    /// Tiny movement: <see cref="TableTopSettings.TinyMoveSpeed"/> sets the stick speed (re-applied every
    /// frame, so editing the settings asset in Play mode takes effect at once) and
    /// <see cref="TableTopSettings.TinyAirControl"/> lets the stick steer while jumping or falling, which
    /// Meta's locomotor doesn't do on its own (it ignores the stick off the ground).
    ///
    /// Triggers: <see cref="TryShrink"/> (ShrinkFigure calls it when the player lets go of A while pointing at a street), hold right B to grow. Editor/debug:
    /// F7 shrinks at <see cref="m_DebugBoardPoint"/> (no controller check), hold G to grow.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LocalModeController : MonoBehaviour
    {
        const string k_WalkableLayerName = "BoardWalkable"; // BoardBuilder.WalkableLayerName (editor assembly)
        const float k_UntrackedEyeHeight = 1.6f; // Editor without a headset; same as GiantCatcher / HiderPings

        [Header("References (set by the scene builder)")]
        [SerializeField] SharedWorldAnchor m_Anchor;
        [Tooltip("The XR rig root (XRCameraRig). Saved before shrinking and restored before growing.")]
        [SerializeField] Transform m_Rig;
        [SerializeField] Camera m_Camera;
        [SerializeField] ARCameraManager m_CameraManager;
        [SerializeField] RigInteractionModes m_RigModes;
        [SerializeField] ScreenFader m_Fader;
        [Tooltip("Turned off while tiny: the AprilTag aligner, the manual aligner and the alignment help panel.")]
        [SerializeField] List<Behaviour> m_DisableWhileTiny = new List<Behaviour>();

        [Header("Look")]
        [Tooltip("Background while tiny (passthrough is off).")]
        [SerializeField] Color m_TinySkyColor = new Color(0.55f, 0.72f, 0.9f, 1f);

        [Header("Debug")]
        [Tooltip("Board point (anchor space, meters on the table) for the F7 debug shrink. Default: a street east of the plaza.")]
        [SerializeField] Vector3 m_DebugBoardPoint = new Vector3(0.0833f, 0f, 0f);
        [Tooltip("Inspector stand-in for an experience veto: while on, shrinking is refused with 'Not right now'.")]
        [SerializeField] bool m_DebugBlockShrink;

        [Header("Game lock")]
        [Tooltip("While the experience locks growing (a hide-and-seek game is on), B must be held this long instead: an emergency exit for a tiny player who feels unwell, never a quick way out.")]
        [SerializeField] float m_LockedGrowHoldSeconds = 5f;

        /// <summary>The controller in the scene (one per headset).</summary>
        public static LocalModeController Instance { get; private set; }

        public PlayerMode Mode { get; private set; } = PlayerMode.Giant;

        /// <summary>Raised whenever <see cref="Mode"/> changes (Giant → Transitioning → Tiny and back).</summary>
        public event Action<PlayerMode> ModeChanged;

        /// <summary>How far the grow button hold has got, 0 to 1 (StatusHud draws it). 0 when not held or not tiny.</summary>
        public float GrowHoldProgress =>
            Mode == PlayerMode.Tiny && !m_GrowFired ? Mathf.Clamp01(m_GrowHeld / Mathf.Max(0.01f, GrowHoldSeconds)) : 0f;

        /// <summary>True while the experience locks growing out with B (only the long emergency hold works).</summary>
        public bool GrowLocked => ExperienceAllowsGrow != null && !ExperienceAllowsGrow();

        /// <summary>How long B must be held right now: the normal time, or the emergency time while growing is locked.</summary>
        public float GrowHoldSeconds => GrowLocked ? m_LockedGrowHoldSeconds : TableTopSettings.Instance.GrowHoldSeconds;

        /// <summary>Hook for the experience (design §5.7): return false to refuse shrinking right now.</summary>
        public Func<bool> ExperienceAllowsShrink = () => true;

        /// <summary>
        /// Hook for the experience (Task 25): return false to lock tiny players in (a game is on). Holding B
        /// then takes <see cref="m_LockedGrowHoldSeconds"/> instead (emergency exit). <see cref="Grow"/>
        /// itself is never blocked, so the experience can still force a player out (being caught).
        /// </summary>
        public Func<bool> ExperienceAllowsGrow = () => true;

        Pose m_SavedRigPose;
        Vector3 m_TinyStartFeet;
        FirstPersonLocomotor m_Locomotor;
        FirstPersonLocomotor m_AirControlLocomotor; // the locomotor OnLocomotionEventHandled is subscribed to
        MetaCharacterController m_Character;
        Color m_SavedBackground;
        float m_GrowHeld;
        bool m_GrowFired;
        bool m_WasGrounded;
        readonly List<GameObject> m_SwitchedOff = new List<GameObject>();

        void Awake()
        {
            if (Instance != null && Instance != this)
                Debug.LogError("[LocalModeController] More than one in the scene; only the first is used.", this);
            else
                Instance = this;
            if (m_Anchor == null)
                m_Anchor = FindAnyObjectByType<SharedWorldAnchor>();
            if (m_Camera == null)
                m_Camera = Camera.main;
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
            if (m_AirControlLocomotor != null)
                m_AirControlLocomotor.WhenLocomotionEventHandled -= OnLocomotionEventHandled;
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            GuardAgainstFalling();
            if (Mode == PlayerMode.Tiny)
                ApplyTinySpeed(TableTopSettings.Instance);

            if (keyboard != null && keyboard.f7Key.wasPressedThisFrame && Mode == PlayerMode.Giant)
            {
                if (!TryShrink(m_DebugBoardPoint, true, out var reason))
                    Debug.Log($"[LocalModeController] Debug shrink refused: {reason} ({ShrinkGate.Message(reason)}).", this);
            }

            // Grow: hold right B (or G), once per hold.
            var growHeld = OVRInput.Get(OVRInput.Button.Two, OVRInput.Controller.RTouch) || (keyboard != null && keyboard.gKey.isPressed);
            if (growHeld && Mode == PlayerMode.Tiny)
            {
                m_GrowHeld += Time.unscaledDeltaTime;
                if (!m_GrowFired && m_GrowHeld >= GrowHoldSeconds)
                {
                    m_GrowFired = true;
                    if (GrowLocked)
                        Debug.Log("[LocalModeController] Emergency exit: grew out during a game.", this);
                    Grow();
                }
            }
            else if (!growHeld)
            {
                m_GrowHeld = 0f;
                m_GrowFired = false;
            }
        }

        void LateUpdate()
        {
            if (Mode == PlayerMode.Tiny)
                KeepUntrackedHeight();
            SnapToGround();
        }

        /// <summary>
        /// Editor without a headset: Meta's locomotor makes the capsule as tall as the head is above the
        /// rig, and with no tracking the head sits on the rig origin, so the capsule fell to its 0.5 m
        /// minimum and the view was at the feet. Stands the player at eye height instead. Set every
        /// frame because Meta's StandingSetting (under the locomotion objects) puts HeightOffset back
        /// to 0 the frame after they are switched on. Headsets, Quest Link included, are left alone:
        /// their real head height is used.
        /// </summary>
        void KeepUntrackedHeight()
        {
            if (m_Locomotor != null && Application.isEditor && !UnityEngine.XR.XRSettings.isDeviceActive)
                m_Locomotor.HeightOffset = k_UntrackedEyeHeight;
        }

        /// <summary>
        /// Keeps a walking tiny player on the ground (demo day, 8 Dec). Meta's locomotor snaps the capsule
        /// down only after head movement, not after stick movement, so at 5 m/s a player ran off the top of
        /// each 37° stair flight and fell the whole flight (about 2 m) onto the landing. Runs after the
        /// locomotor's Update (the stick move) and before its end-of-frame step that moves the view to the
        /// capsule. Not while jumping (rising), flying off a launch pad (movement off) or past a real ledge
        /// (ground further down than TinyGroundSnap).
        /// </summary>
        void SnapToGround()
        {
            if (Mode != PlayerMode.Tiny || m_Character == null || m_Locomotor == null || m_Locomotor.IgnoringVelocity)
            {
                m_WasGrounded = false;
                return;
            }
            var snap = TableTopSettings.Instance.TinyGroundSnap;
            if (m_WasGrounded && snap > 0f && !m_Character.IsGrounded && m_Locomotor.Velocity.y <= 0f)
                m_Character.TryGround(snap);
            m_WasGrounded = m_Character.IsGrounded;
        }

        /// <summary>
        /// Safety net: if a tiny player ends up more than a meter below the street they started on
        /// (a gap in the colliders, or a collision layer missing from the locomotor), put them back.
        /// </summary>
        void GuardAgainstFalling()
        {
            if (Mode != PlayerMode.Tiny || m_Character == null || m_Locomotor == null)
                return;
            if (m_Rig.position.y > m_TinyStartFeet.y - 1f)
                return;
            Debug.LogWarning("[LocalModeController] Tiny player fell below the street; putting them back where they shrank.", this);
            PlaceCharacterAt(m_TinyStartFeet, m_Character.Pose.rotation);
            m_Locomotor.ResetPlayerToCharacter();
        }

        void PlaceCharacterAt(Vector3 feet, Quaternion rotation)
        {
            m_Character.SetPose(new Pose(feet + Vector3.up * (m_Character.Height * 0.5f + m_Character.SkinWidth + 0.01f), rotation));
            m_Character.TryGround(0.5f);
        }

        /// <summary>
        /// The tiny player's feet (bottom of Meta's character capsule), world space. False unless tiny.
        /// Used by the launch and teleport pads (Task 31).
        /// </summary>
        public bool TryGetTinyFeet(out Vector3 worldFeet)
        {
            worldFeet = default;
            if (Mode != PlayerMode.Tiny || m_Character == null)
                return false;
            worldFeet = m_Character.Pose.position + Vector3.down * (m_Character.Height * 0.5f + m_Character.SkinWidth);
            return true;
        }

        /// <summary>
        /// Moves the tiny player so their feet are at <paramref name="worldFeet"/>, keeping their facing
        /// (Task 31). With <paramref name="ground"/> the body is then dropped onto the surface below (up to
        /// 0.5 m); without it (mid-flight) it stays exactly there. Does nothing unless tiny.
        /// </summary>
        public void MoveTinyPlayerTo(Vector3 worldFeet, bool ground)
        {
            if (Mode != PlayerMode.Tiny || m_Character == null || m_Locomotor == null)
                return;
            if (ground)
                PlaceCharacterAt(worldFeet, m_Character.Pose.rotation);
            else
                m_Character.SetPose(new Pose(worldFeet + Vector3.up * (m_Character.Height * 0.5f + m_Character.SkinWidth), m_Character.Pose.rotation));
            m_Locomotor.ResetPlayerToCharacter();
        }

        /// <summary>
        /// Turns the tiny player's stick movement, jumping and gravity off or back on (Meta's
        /// DisableMovement / EnableMovement), e.g. during a launch-pad flight (Task 31). Shrinking turns
        /// movement on again by itself.
        /// </summary>
        public void SetTinyMovementEnabled(bool enabled)
        {
            if (m_Locomotor == null)
                return;
            if (enabled)
                m_Locomotor.EnableMovement();
            else
                m_Locomotor.DisableMovement();
        }

        /// <summary>True when both Touch controllers are what drives the hands (not bare hands).</summary>
        public static bool HoldingControllers() =>
            OVRInput.GetActiveControllerForHand(OVRInput.Handedness.LeftHanded) == OVRInput.Controller.LTouch &&
            OVRInput.GetActiveControllerForHand(OVRInput.Handedness.RightHanded) == OVRInput.Controller.RTouch;

        /// <summary>
        /// True when the first thing straight below <paramref name="worldPoint"/> (from just above it) is
        /// a street or sidewalk (physics layer BoardWalkable), not a roof, car or building.
        /// </summary>
        public static bool IsOnWalkableBoard(Vector3 worldPoint, out Vector3 hitPoint)
        {
            hitPoint = worldPoint;
            var walkable = LayerMask.NameToLayer(k_WalkableLayerName);
            if (walkable < 0)
                return false;
            // All layers except Ignore Raycast (2), where the shrink figure and laser live.
            if (!Physics.Raycast(worldPoint + Vector3.up * 0.02f, Vector3.down, out var hit, 0.1f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                return false;
            hitPoint = hit.point;
            return hit.collider.gameObject.layer == walkable;
        }

        /// <summary>Shrinks into the board at <paramref name="boardPoint"/> (anchor space), or says why not.</summary>
        public bool TryShrink(Vector3 boardPoint, out ShrinkBlock reason) => TryShrink(boardPoint, false, out reason);

        bool TryShrink(Vector3 boardPoint, bool skipControllerCheck, out ShrinkBlock reason)
        {
            var aligned = m_Anchor != null && m_Anchor.IsAligned;
            var onBoard = false;
            if (aligned)
            {
                onBoard = IsOnWalkableBoard(m_Anchor.AnchorToWorld(boardPoint), out var hitWorld);
                if (onBoard)
                    boardPoint = m_Anchor.WorldToAnchor(hitWorld); // stand exactly on the surface
            }

            reason = ShrinkGate.Evaluate(aligned, skipControllerCheck || HoldingControllers(), Mode,
                !m_DebugBlockShrink && (ExperienceAllowsShrink == null || ExperienceAllowsShrink()), onBoard);
            if (reason != ShrinkBlock.None)
                return false;

            StartCoroutine(ShrinkRoutine(boardPoint));
            return true;
        }

        /// <summary>Grows back out to the table. Does nothing unless tiny.</summary>
        public void Grow()
        {
            if (Mode == PlayerMode.Tiny)
                StartCoroutine(GrowRoutine());
        }

        IEnumerator ShrinkRoutine(Vector3 boardPoint)
        {
            var settings = TableTopSettings.Instance;
            SetMode(PlayerMode.Transitioning);
            if (m_Fader != null)
                yield return m_Fader.FadeTo(1f, settings.FadeSeconds);

            m_SavedRigPose = new Pose(m_Rig.position, m_Rig.rotation);
            var head = m_Camera.transform.position;
            var floorY = m_Rig.position.y;
            var pose = TinyViewMath.TinyAnchorPose(m_Anchor.AlignedWorldPose.rotation, boardPoint, head, floorY, settings.Scale);
            m_Anchor.SetLocalViewOverride(pose, settings.Scale);
            Physics.SyncTransforms(); // the scaled-up city's colliders are where they look before locomotion grounds the player

            SetPassthrough(false);
            SetBehavioursEnabled(false);
            SetRoofsGrabbable(false);
            SetHandInteractorsActive(false);
            EnableTinyLocomotion(settings);

            SetMode(PlayerMode.Tiny);
            Debug.Log($"[LocalModeController] Shrunk into the board at {boardPoint.ToString("F3")} (S = {settings.Scale}).", this);
            if (m_Fader != null)
                yield return m_Fader.FadeTo(0f, settings.FadeSeconds);
        }

        IEnumerator GrowRoutine()
        {
            var settings = TableTopSettings.Instance;
            SetMode(PlayerMode.Transitioning);
            if (m_Fader != null)
                yield return m_Fader.FadeTo(1f, settings.FadeSeconds);

            if (m_RigModes != null)
                m_RigModes.SetLocomotionEnabled(false);
            RestoreSwitchedOff();
            SetHandInteractorsActive(true);

            // Rig first, then the board: the spatial anchor is in the rig's tracking space.
            m_Rig.SetPositionAndRotation(m_SavedRigPose.position, m_SavedRigPose.rotation);
            m_Anchor.ClearLocalViewOverride();
            Physics.SyncTransforms();

            SetRoofsGrabbable(true);
            SetBehavioursEnabled(true);
            SetPassthrough(true);

            SetMode(PlayerMode.Giant);
            Debug.Log("[LocalModeController] Grew back out to the table.", this);
            if (m_Fader != null)
                yield return m_Fader.FadeTo(0f, settings.FadeSeconds);
        }

        void SetMode(PlayerMode mode)
        {
            if (Mode == mode)
                return;
            Mode = mode;
            ModeChanged?.Invoke(mode);
        }

        void SetPassthrough(bool on)
        {
            if (m_Camera == null)
                return;
            if (on)
            {
                m_Camera.backgroundColor = m_SavedBackground;
                if (m_CameraManager != null)
                    m_CameraManager.enabled = true;
            }
            else
            {
                m_SavedBackground = m_Camera.backgroundColor;
                if (m_CameraManager != null)
                    m_CameraManager.enabled = false;
                m_Camera.backgroundColor = m_TinySkyColor; // alpha 1: no passthrough showing through
            }
        }

        void SetBehavioursEnabled(bool enabled)
        {
            foreach (var behaviour in m_DisableWhileTiny)
                if (behaviour != null)
                    behaviour.enabled = enabled;
        }

        static void SetRoofsGrabbable(bool grabbable)
        {
            foreach (var roof in FindObjectsByType<LiftableRoof>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                roof.SetLocallyGrabbable(grabbable);
        }

        /// <summary>
        /// Tiny mode is controllers only (design §5.5): the Interaction SDK's bare-hand interactor sets
        /// ("Hand", "Hand and No Controller" under each side's "Interactors") are switched off.
        /// </summary>
        void SetHandInteractorsActive(bool active)
        {
            if (m_Rig == null)
                return;
            foreach (var t in m_Rig.GetComponentsInChildren<Transform>(true))
            {
                if (t.parent == null || t.parent.name != "Interactors")
                    continue;
                if (t.name == "Hand" || t.name == "Hand and No Controller")
                    t.gameObject.SetActive(active);
            }
        }

        void EnableTinyLocomotion(TableTopSettings settings)
        {
            if (m_RigModes == null)
            {
                Debug.LogWarning("[LocalModeController] No RigInteractionModes; tiny players can't move.", this);
                return;
            }
            m_RigModes.SetLocomotionEnabled(true);

            // Smooth move and snap turn only. Teleport and step would make the tiny avatar pop around
            // the board for the giants; hand (microgesture) locomotion is off with the hands.
            m_SwitchedOff.Clear();
            foreach (var root in m_RigModes.LocomotionObjects)
            {
                if (root == null)
                    continue;
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    var n = t.name;
                    var off = n.Contains("Teleport") || n.Contains("StepInteractor") ||
                              (n.Contains("Hand") && n.Contains("Locomotion"));
                    if (off && t.gameObject.activeSelf)
                    {
                        t.gameObject.SetActive(false);
                        m_SwitchedOff.Add(t.gameObject);
                    }
                }
            }

            foreach (var turner in m_Rig.GetComponentsInChildren<TurnerEventBroadcaster>(true))
                turner.SnapTurnDegrees = settings.SnapTurnDegrees;

            var locomotor = m_Locomotor = m_Rig.GetComponentInChildren<FirstPersonLocomotor>(true);
            var character = m_Character = m_Rig.GetComponentInChildren<MetaCharacterController>(true);
            if (locomotor == null || character == null)
            {
                Debug.LogWarning("[LocalModeController] No FirstPersonLocomotor / CharacterController under the rig; tiny movement won't work.", this);
                return;
            }

            ApplyTinySpeed(settings);
            if (m_AirControlLocomotor != locomotor)
            {
                if (m_AirControlLocomotor != null)
                    m_AirControlLocomotor.WhenLocomotionEventHandled -= OnLocomotionEventHandled;
                locomotor.WhenLocomotionEventHandled += OnLocomotionEventHandled;
                m_AirControlLocomotor = locomotor;
            }

            // Meta's Locomotor prefab collides only with Default, TransparentFX, Ignore Raycast and Water
            // (mask 23). The city's streets and sidewalks are on BoardWalkable, so without this the tiny
            // player falls straight through the ground (walls, on Default, would still block them).
            var walkable = LayerMask.NameToLayer(k_WalkableLayerName);
            if (walkable >= 0)
                character.LayerMask = character.LayerMask | (1 << walkable);

            // Meta's rig has MaxStep 0.5, above the capsule radius (0.25): every wall then counts as a
            // step, the step climb "succeeds" with no movement and the slide along the wall is lost, so
            // players stuck to walls (demo day, 8 Dec). See TableTopSettings.TinyMaxStep.
            character.MaxStep = settings.TinyMaxStep;
            KeepUntrackedHeight();

            // Put the capsule under the player's head now; otherwise it would "walk" there from wherever
            // it was left, through the scaled-up city, and could get stuck behind a wall.
            var head = m_Camera.transform.position;
            var feet = new Vector3(head.x, m_Rig.position.y, head.z);
            var forward = Vector3.ProjectOnPlane(m_Camera.transform.forward, Vector3.up);
            var rotation = forward.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(forward, Vector3.up) : Quaternion.identity;
            m_TinyStartFeet = feet;
            PlaceCharacterAt(feet, rotation);
            locomotor.EnableMovement();
        }

        /// <summary>
        /// Top speed with full stick on the ground is Acceleration * SpeedFactor / GroundDamping (velocity
        /// added each frame, damped each frame), so pick SpeedFactor for TinyMoveSpeed. Running uses
        /// Meta's separate RunningSpeedFactor, untouched.
        /// </summary>
        void ApplyTinySpeed(TableTopSettings settings)
        {
            if (m_Locomotor != null && m_Locomotor.Acceleration > 0f)
                m_Locomotor.SpeedFactor = settings.TinyMoveSpeed * m_Locomotor.GroundDamping / m_Locomotor.Acceleration;
        }

        /// <summary>
        /// Air control. Meta's locomotor adds stick velocity only while grounded and not rising; at
        /// those times this turns the horizontal velocity toward the stick direction at TinyMoveSpeed,
        /// at rate TinyAirControl per second. With the stick released the jump keeps its momentum.
        /// </summary>
        void OnLocomotionEventHandled(LocomotionEvent locomotionEvent, Pose pose)
        {
            if (Mode != PlayerMode.Tiny || m_Locomotor == null
                || locomotionEvent.Translation != LocomotionEvent.TranslationType.Velocity)
                return;
            var velocity = m_Locomotor.Velocity;
            if (m_Locomotor.IsGrounded && velocity.y <= 0f)
                return; // on the ground Meta's locomotor already moved us
            var settings = TableTopSettings.Instance;
            if (settings.TinyAirControl <= 0f)
                return;

            var stick = locomotionEvent.Pose.position;
            var direction = Vector3.ProjectOnPlane(stick, Vector3.up);
            if (direction.sqrMagnitude < 1e-6f)
                return;
            var target = direction.normalized * (Mathf.Min(1f, stick.magnitude) * settings.TinyMoveSpeed);
            var horizontal = new Vector3(velocity.x, 0f, velocity.z);
            horizontal = Vector3.Lerp(horizontal, target, 1f - Mathf.Exp(-settings.TinyAirControl * Time.deltaTime));
            m_Locomotor.Velocity = new Vector3(horizontal.x, velocity.y, horizontal.z);
        }

        void RestoreSwitchedOff()
        {
            foreach (var go in m_SwitchedOff)
                if (go != null)
                    go.SetActive(true);
            m_SwitchedOff.Clear();
        }
    }
}
