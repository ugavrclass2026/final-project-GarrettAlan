using System.Collections;
using System.Collections.Generic;
using FinalProject.Anchoring;
using Oculus.Interaction.Input;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FinalProject.Players
{
    /// <summary>
    /// Giants catch tiny players by grabbing them (Task 24, design §5.7).
    ///
    /// Giant side (this headset is a giant and aligned, and no game countdown is running): when a hand
    /// closes (bare hand: pinch or fist; controller: grip or trigger, at least 60%), it catches for
    /// <see cref="m_GrabWindowSeconds"/> (0.3 s) whoever is under its grab point: between the thumb and
    /// index tips for a pinch or a controller (the front of the controller), the palm for a fist. A hider
    /// is under it per <see cref="TinyPlayerPicker"/> (radius <see cref="TableTopSettings.PickRadius"/>).
    /// Sweeping an already-closed hand catches nobody: the window opens only as the hand closes.
    /// Buildings and the street don't block a grab (<see cref="m_RequireClearReach"/> off since
    /// 7 Dec 2026, Task 27), so hiders inside towers can be caught too. A hider within reach of an open
    /// or closed hand flashes white (<see cref="IsInReach"/>, drawn by TableTopAvatarView). A catch sends
    /// <see cref="TableTopAvatarSync.SendCaught"/> to the tiny player's headset; the giant's controller
    /// buzzes and "Caught!" pops up over them.
    ///
    /// Tiny side: when this headset's own avatar is caught, "Caught!" shows in front of the player and
    /// both controllers buzz; after <see cref="m_CaughtMessageSeconds"/> the player grows back out to
    /// the table (design §5.7: a caught player grows out and joins the seekers).
    ///
    /// Editor: F10 (as a giant) catches the nearest tiny player without a grab.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GiantCatcher : MonoBehaviour
    {
        // A tiny player's feet are this far (human-scale meters, divided by S) below their head; the
        // catch zone reaches a bit above the eyes to cover the top of the head.
        const float k_TinyEyeHeight = 1.6f;
        const float k_TinyHeadTop = 0.15f;

        [Header("References (set by the scene builder)")]
        [SerializeField] SharedWorldAnchor m_Anchor;
        [SerializeField] LocalModeController m_ModeController;
        [Tooltip("The camera. Faces the labels and places the tiny player's message.")]
        [SerializeField] Transform m_Head;

        [Header("Grab")]
        [Tooltip("Closure (0..1: pinch strength, fist curl, or controller grip/trigger) at which a hand counts as closing on a player.")]
        [SerializeField, Range(0.1f, 1f)] float m_CloseThreshold = 0.6f;
        [Tooltip("Closure below which the hand counts as open again (must open before the next grab).")]
        [SerializeField, Range(0f, 0.9f)] float m_OpenThreshold = 0.3f;
        [Tooltip("After a hand closes it keeps catching for this long, so a hand that closes a moment before it arrives still catches. Sweeping an already-closed hand doesn't (the window opens only when the hand closes).")]
        [SerializeField] float m_GrabWindowSeconds = 0.3f;
        [Tooltip("Off (default since 7 Dec 2026): buildings never block a grab, so hiders inside towers can be caught. On: nothing solid but the street may be between the player's chest and the grab point, or between the grab point and the wrist.")]
        [SerializeField] bool m_RequireClearReach = false;
        [Tooltip("Controllers, when the controller-driven hand has no finger joints: grab this far (m) ahead of the controller's anchor.")]
        [SerializeField] float m_ControllerGrabForward = 0.05f;
        [Tooltip("Seconds before the same tiny player can be caught again (the catch message is still on its way).")]
        [SerializeField] float m_SamePlayerCooldown = 3f;

        [Header("Caught")]
        [Tooltip("How long the caught tiny player sees 'Caught!' before growing out.")]
        [SerializeField] float m_CaughtMessageSeconds = 1.5f;
        [Tooltip("How long the giant sees 'Caught!' over the player.")]
        [SerializeField] float m_GiantLabelSeconds = 1.5f;

        sealed class HandSlot
        {
            public OVRInput.Handedness Side;
            public OVRInput.Controller Touch;
            public IHand Hand;
            public Transform Anchor;
            public bool Closed = true; // must be seen open once before the first grab
            public float WindowUntil;  // keeps catching until then after closing
            public bool BlockBuzzed;   // one weak buzz per grab when the reach is blocked
        }

        // Which tiny player each hand could catch right now (-1 none); TableTopAvatarView flashes them.
        static readonly int[] s_InReach = { -1, -1 };

        /// <summary>True when this headset's giant has a hand close enough to catch this player right now (Task 27).</summary>
        public static bool IsInReach(int userId) => userId >= 0 && (s_InReach[0] == userId || s_InReach[1] == userId);

        readonly HandSlot[] m_Hands =
        {
            new HandSlot { Side = OVRInput.Handedness.LeftHanded, Touch = OVRInput.Controller.LTouch },
            new HandSlot { Side = OVRInput.Handedness.RightHanded, Touch = OVRInput.Controller.RTouch },
        };

        readonly List<(int userId, Vector3 feetAnchor, float heightAnchor)> m_Candidates = new List<(int, Vector3, float)>();
        readonly Dictionary<int, float> m_LastCatchTime = new Dictionary<int, float>();
        readonly RaycastHit[] m_Hits = new RaycastHit[16];

        Transform m_RigRoot;
        bool m_RigSearched;
        int m_ReachMask = ~(1 << 2);
        bool m_BeingCaught;

        TextMeshPro m_Label;
        float m_LabelUntil;
        bool m_LabelInFrontOfHead;
        Vector3 m_LabelAnchorPoint;

        /// <summary>True on a tiny player's headset from being caught until they have grown out.</summary>
        public bool IsBeingCaught => m_BeingCaught;

        void Awake()
        {
            if (m_Anchor == null)
                m_Anchor = FindAnyObjectByType<SharedWorldAnchor>();
            if (m_ModeController == null)
                m_ModeController = FindAnyObjectByType<LocalModeController>();
            m_Label = CreateLabel();
            // The reach check never counts the street (Task 27): a hand pinching a figure ends up at or just
            // below the street surface. Ignore Raycast (2) is left out too (markers, the shrink figure).
            var walkable = LayerMask.NameToLayer("BoardWalkable");
            if (walkable >= 0)
                m_ReachMask &= ~(1 << walkable);
        }

        void Start()
        {
            if (m_Head == null && Camera.main != null)
                m_Head = Camera.main.transform;
        }

        void OnEnable() => TableTopAvatarSync.Caught += OnCaught;

        void OnDisable()
        {
            TableTopAvatarSync.Caught -= OnCaught;
            m_BeingCaught = false;
            s_InReach[0] = s_InReach[1] = -1;
        }

        void Update()
        {
            var mode = m_ModeController != null ? m_ModeController.Mode : PlayerMode.Giant;
            var game = HideAndSeekGame.Instance;
            var countdown = game != null && game.IsCountdown; // nobody can be caught while hiders get away (Task 27)
            var active = mode == PlayerMode.Giant && m_Anchor != null && m_Anchor.IsAligned && !countdown;
            if (!active)
            {
                foreach (var slot in m_Hands)
                {
                    slot.Closed = true; // a hand already closed when growing out mustn't count as a new grab
                    slot.WindowUntil = 0f;
                }
                s_InReach[0] = s_InReach[1] = -1;
                return;
            }

            FindRig();

            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f10Key.wasPressedThisFrame)
                DebugCatchNearest();

            var settings = TableTopSettings.Instance;
            CollectTinyCandidates(settings.Scale);
            var now = Time.unscaledTime;
            for (var i = 0; i < m_Hands.Length; i++)
            {
                var slot = m_Hands[i];
                var closure = Closure(slot, out var grabPoint, out var wrist);

                // Who this hand could catch right now, open or closed: the hider flashes (TableTopAvatarView).
                s_InReach[i] = grabPoint.HasValue ? PickAt(grabPoint.Value, wrist, out _, out _) : -1;

                if (!slot.Closed && closure >= m_CloseThreshold)
                {
                    slot.Closed = true;
                    slot.WindowUntil = now + m_GrabWindowSeconds;
                    slot.BlockBuzzed = false;
                }
                else if (slot.Closed && closure < m_OpenThreshold)
                {
                    slot.Closed = false;
                    slot.WindowUntil = 0f;
                }

                if (slot.Closed && now <= slot.WindowUntil && grabPoint.HasValue && TryCatchAt(slot, grabPoint.Value, wrist))
                    slot.WindowUntil = 0f; // caught: this grab is spent
            }
        }

        void LateUpdate()
        {
            var show = Time.unscaledTime < m_LabelUntil && m_Head != null && m_Anchor != null;
            if (m_Label.gameObject.activeSelf != show)
                m_Label.gameObject.SetActive(show);
            if (!show)
                return;

            var position = m_LabelInFrontOfHead
                ? m_Head.position + m_Head.forward * 0.8f
                : m_Anchor.AnchorToWorld(m_LabelAnchorPoint) + Vector3.up * 0.06f;
            m_Label.transform.position = position;
            var away = position - m_Head.position;
            away.y = 0f;
            if (away.sqrMagnitude > 1e-6f)
                m_Label.transform.rotation = Quaternion.LookRotation(away, Vector3.up); // TMP reads facing away from the viewer
        }

        // ---------------------------------------------------------------- giant side

        /// <summary>
        /// How closed the hand is (0 open .. 1 closed) and where it grabs (world space). Controllers:
        /// grip or trigger, grabbing at the palm. Bare hands: the stronger of the index pinch (grabbing
        /// between the thumb and index tips) and a fist (grabbing at the palm).
        /// </summary>
        float Closure(HandSlot slot, out Vector3? grabPoint, out Vector3? wrist)
        {
            grabPoint = null;
            wrist = null;
            var hand = slot.Hand;
            var handValid = hand != null && hand.IsTrackedDataValid;
            if (handValid && hand.GetJointPose(HandJointId.HandWristRoot, out var wristPose))
                wrist = wristPose.position;

            Vector3? palm = null;
            if (handValid && hand.GetJointPose(HandJointId.HandPalm, out var palmPose))
                palm = palmPose.position;
            else if (slot.Anchor != null)
                palm = slot.Anchor.position;

            var controller = OVRInput.GetActiveControllerForHand(slot.Side);
            if (controller == OVRInput.Controller.LTouch || controller == OVRInput.Controller.RTouch)
            {
                // Grab at the front of the controller, where players aim (Task 27): between the thumb and
                // index tips of the hand wrapped around it (thumb on the face buttons, index on the trigger),
                // not its palm, which sits back on the handle.
                if (handValid &&
                    hand.GetJointPose(HandJointId.HandThumbTip, out var thumbTip) &&
                    hand.GetJointPose(HandJointId.HandIndexTip, out var indexTip))
                    grabPoint = (thumbTip.position + indexTip.position) * 0.5f;
                else if (slot.Anchor != null)
                    grabPoint = slot.Anchor.position + slot.Anchor.forward * m_ControllerGrabForward;
                else
                    grabPoint = palm;
                return Mathf.Max(OVRInput.Get(OVRInput.Axis1D.PrimaryHandTrigger, controller),
                                 OVRInput.Get(OVRInput.Axis1D.PrimaryIndexTrigger, controller));
            }

            if (!handValid)
                return 0f;

            var pinch = Mathf.Clamp01(hand.GetFingerPinchStrength(HandFinger.Index));
            var fist = FistCurl(slot.Side);
            if (pinch >= fist &&
                hand.GetJointPose(HandJointId.HandThumbTip, out var thumb) &&
                hand.GetJointPose(HandJointId.HandIndexTip, out var index))
            {
                grabPoint = (thumb.position + index.position) * 0.5f;
                return pinch;
            }
            grabPoint = palm;
            return fist;
        }

        /// <summary>Average curl of the four fingers of this headset's own hand, from the avatar's synced curls.</summary>
        static float FistCurl(OVRInput.Handedness side)
        {
            var local = PlayerRegistry.Local;
            if (local == null || !local.HasState)
                return 0f;
            var state = local.State;
            var left = side == OVRInput.Handedness.LeftHanded;
            if (!(left ? state.LeftTracked : state.RightTracked))
                return 0f;
            var c = left ? state.LeftCurls : state.RightCurls;
            return (c.Index + c.Middle + c.Ring + c.Pinky) * 0.25f;
        }

        /// <summary>
        /// The tiny player this grab point would catch (from this frame's candidates), or -1. With
        /// <see cref="m_RequireClearReach"/> on, a player behind a wall comes back as -1 with
        /// <paramref name="blocker"/> set.
        /// </summary>
        int PickAt(Vector3 grabWorld, Vector3? wristWorld, out TableTopAvatarSync tiny, out string blocker)
        {
            tiny = null;
            blocker = null;
            var settings = TableTopSettings.Instance;
            if (!TinyPlayerPicker.TryPick(m_Anchor.WorldToAnchor(grabWorld), m_Candidates, settings.PickRadius, out var userId) ||
                !PlayerRegistry.TryGet(userId, out tiny))
                return -1;
            if ((tiny.State.Powers & PowerUpMath.ImmuneFlag) != 0)
            {
                blocker = "immunity"; // immunity power-up (Task 30): grabs can't catch them
                return -1;
            }
            if (m_RequireClearReach && !ClearReach(tiny, grabWorld, wristWorld, settings.Scale, out blocker))
                return -1;
            return userId;
        }

        /// <summary>Catches whoever this closed hand is on. True if a catch was sent.</summary>
        bool TryCatchAt(HandSlot slot, Vector3 grabWorld, Vector3? wristWorld)
        {
            if (PickAt(grabWorld, wristWorld, out var tiny, out var blocker) < 0)
            {
                if (blocker != null && !slot.BlockBuzzed)
                {
                    slot.BlockBuzzed = true;
                    Debug.Log($"[GiantCatcher] Grab on player {tiny.UserId} blocked by {blocker}.", this);
                    StartCoroutine(Buzz(slot.Touch, 0.25f, 0.08f));
                    if (blocker == "immunity")
                    {
                        ShowLabel("<color=#93C5FD>Immune!</color>", false, tiny.State.Head.position, 1.2f);
                        GameSounds.Play(GameSound.ImmuneClang); // Task 33
                    }
                }
                return false;
            }
            SendCatch(tiny);
            return true;
        }

        void CollectTinyCandidates(float scale)
        {
            m_Candidates.Clear();
            var feetBelowHead = k_TinyEyeHeight / scale;
            var height = (k_TinyEyeHeight + k_TinyHeadTop) / scale;
            foreach (var avatar in PlayerRegistry.All)
            {
                if (avatar == null || avatar.IsLocal || !avatar.HasState || avatar.UserId < 0)
                    continue;
                var state = avatar.State;
                if (!state.IsAligned || state.Mode != PlayerMode.Tiny)
                    continue;
                m_Candidates.Add((avatar.UserId, state.Head.position + Vector3.down * feetBelowHead, height));
            }
        }

        /// <summary>
        /// True when nothing solid (a roof, a wall, a floor) is between the tiny player's chest and the
        /// grab point, or between the grab point and the wrist. Colliders on this headset's own rig
        /// (hands, controllers) and on the Ignore Raycast layer don't count, and neither does anything
        /// within 1 cm of either end.
        /// </summary>
        bool ClearReach(TableTopAvatarSync tiny, Vector3 grabWorld, Vector3? wristWorld, float scale, out string blocker)
        {
            var chestAnchor = tiny.State.Head.position + Vector3.down * (0.45f / scale);
            var chestWorld = m_Anchor.AnchorToWorld(chestAnchor);
            if (Blocked(chestWorld, grabWorld, out blocker))
                return false;
            return !(wristWorld.HasValue && Blocked(grabWorld, wristWorld.Value, out blocker));
        }

        bool Blocked(Vector3 from, Vector3 to, out string blocker)
        {
            blocker = null;
            const float endMargin = 0.01f;
            var delta = to - from;
            var length = delta.magnitude - 2f * endMargin;
            if (length <= 0f)
                return false;
            var direction = delta.normalized;
            var count = Physics.RaycastNonAlloc(from + direction * endMargin, direction, m_Hits, length,
                m_ReachMask, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                var hit = m_Hits[i].collider;
                if (hit == null || (m_RigRoot != null && hit.transform.IsChildOf(m_RigRoot)))
                    continue;
                blocker = hit.name;
                return true;
            }
            return false;
        }

        void SendCatch(TableTopAvatarSync tiny)
        {
            var me = PlayerRegistry.Local;
            if (me == null || me.UserId < 0)
            {
                Debug.LogWarning("[GiantCatcher] Not in a room yet; can't catch anyone.", this);
                return;
            }
            if (m_LastCatchTime.TryGetValue(tiny.UserId, out var last) && Time.unscaledTime - last < m_SamePlayerCooldown)
                return;
            m_LastCatchTime[tiny.UserId] = Time.unscaledTime;
            Debug.Log($"[GiantCatcher] Caught player {tiny.UserId}.", this);
            tiny.SendCaught(me.UserId); // runs OnCaught here too once it's sent
        }

        void DebugCatchNearest()
        {
            if (m_Head == null)
                return;
            var head = m_Anchor.WorldToAnchor(m_Head.position);
            TableTopAvatarSync nearest = null;
            var best = float.PositiveInfinity;
            foreach (var avatar in PlayerRegistry.All)
            {
                if (avatar == null || avatar.IsLocal || !avatar.HasState || avatar.State.Mode != PlayerMode.Tiny)
                    continue;
                var d = (avatar.State.Head.position - head).sqrMagnitude;
                if (d < best)
                {
                    best = d;
                    nearest = avatar;
                }
            }
            if (nearest == null)
                Debug.Log("[GiantCatcher] F10: no tiny player to catch.", this);
            else
                SendCatch(nearest);
        }

        void FindRig()
        {
            if (m_RigSearched && (m_RigRoot != null || m_Hands[0].Hand != null))
                return;
            m_RigSearched = true;

            var origin = FindAnyObjectByType<XROrigin>();
            if (origin != null)
            {
                m_RigRoot = origin.transform;
                m_Hands[0].Hand = TableTopAvatarSync.FindSideHand(origin.transform, "ComprehensiveInteractorsLeft");
                m_Hands[1].Hand = TableTopAvatarSync.FindSideHand(origin.transform, "ComprehensiveInteractorsRight");
            }
            var rig = FindAnyObjectByType<OVRCameraRig>();
            if (rig != null)
            {
                if (m_RigRoot == null)
                    m_RigRoot = rig.transform;
                m_Hands[0].Anchor = rig.leftHandAnchor;
                m_Hands[1].Anchor = rig.rightHandAnchor;
            }
        }

        // ---------------------------------------------------------------- both sides

        /// <summary>Every headset hears every catch (experience hook); this one reacts if it's the catcher or the caught.</summary>
        void OnCaught(TableTopAvatarSync tiny, int giantUserId)
        {
            if (tiny == null)
                return;

            if (tiny.IsLocal)
            {
                if (!m_BeingCaught && m_ModeController != null && m_ModeController.Mode == PlayerMode.Tiny)
                    StartCoroutine(CaughtRoutine());
                return;
            }

            var me = PlayerRegistry.Local;
            if (me != null && me.UserId == giantUserId)
            {
                ShowLabel($"<color=#{ColorUtility.ToHtmlStringRGB(TableTopAvatarView.PaletteColor(tiny.State.ColorIndex))}>Caught!</color>",
                    false, tiny.State.Head.position, m_GiantLabelSeconds);
                StartCoroutine(Buzz(OVRInput.Controller.LTouch, 0.8f, 0.25f));
                StartCoroutine(Buzz(OVRInput.Controller.RTouch, 0.8f, 0.25f));
            }
        }

        IEnumerator CaughtRoutine()
        {
            m_BeingCaught = true;
            Debug.Log("[GiantCatcher] We were caught; growing out.", this);
            ShowLabel("Caught!\n<size=50%>The giant got you</size>", true, default, m_CaughtMessageSeconds);
            StartCoroutine(Buzz(OVRInput.Controller.LTouch, 1f, 0.4f));
            StartCoroutine(Buzz(OVRInput.Controller.RTouch, 1f, 0.4f));
            yield return new WaitForSecondsRealtime(m_CaughtMessageSeconds);
            if (m_ModeController != null)
                m_ModeController.Grow();
            m_BeingCaught = false;
        }

        void ShowLabel(string text, bool inFrontOfHead, Vector3 anchorPoint, float seconds)
        {
            m_Label.text = text;
            m_Label.fontSize = inFrontOfHead ? 0.35f : 0.12f;
            m_LabelInFrontOfHead = inFrontOfHead;
            m_LabelAnchorPoint = anchorPoint;
            m_LabelUntil = Time.unscaledTime + seconds;
        }

        TextMeshPro CreateLabel()
        {
            var labelObject = new GameObject("Catch Label");
            labelObject.transform.SetParent(transform, false);
            var label = labelObject.AddComponent<TextMeshPro>();
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.rectTransform.sizeDelta = new Vector2(1f, 0.3f);
            label.color = Color.white;
            label.fontStyle = FontStyles.Bold;
            labelObject.SetActive(false);
            return label;
        }

        static IEnumerator Buzz(OVRInput.Controller controller, float amplitude, float seconds)
        {
            OVRInput.SetControllerVibration(1f, amplitude, controller);
            yield return new WaitForSecondsRealtime(seconds);
            OVRInput.SetControllerVibration(0f, 0f, controller);
        }
    }
}
