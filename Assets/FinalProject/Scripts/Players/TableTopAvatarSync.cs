using FinalProject.Anchoring;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using VelNet;

namespace FinalProject.Players
{
    /// <summary>
    /// Network state of one player's avatar (design §5.3). Each headset owns exactly one of these
    /// (spawned by NetworkBootstrap; ownership locked). The owner fills <see cref="State"/> from its
    /// own rig every frame, in the board (anchor) frame; VelNet sends it at
    /// <see cref="TableTopSettings.AvatarSendRateHz"/>; everyone else receives it and
    /// <see cref="TableTopAvatarView"/> draws it.
    ///
    /// Hands: the XRI starter rig has no separate hand objects. Its Left/Right Controller transforms
    /// are driven by both controllers and tracked hands (the XRI Position/Rotation actions bind to
    /// XRController and XRHandDevice), so they are the hand poses in either input mode. Grip comes
    /// from "Select Value", which is the grip button on a controller and the pinch on a hand.
    /// </summary>
    public sealed class TableTopAvatarSync : SyncState
    {
        [Header("Local input (set by PlayerPrefabBuilder)")]
        [SerializeField] InputActionReference m_LeftGripAction;
        [SerializeField] InputActionReference m_RightGripAction;
        [SerializeField] InputActionReference m_LeftTrackedAction;
        [SerializeField] InputActionReference m_RightTrackedAction;

        [Header("Debug (Editor testing before tiny mode exists)")]
        [Tooltip("Owner only: report Mode = Tiny and shrink the sent poses by 1/S toward the board origin, so other headsets see a tiny figure.")]
        [SerializeField] bool m_DebugPretendTiny;

        Transform m_Head;
        Transform m_LeftController;
        Transform m_RightController;
        bool m_RigSearched;

        /// <summary>The owner's VelNet user id, or -1 before ownership is known.</summary>
        public int UserId => Owner != null ? Owner.userid : -1;

        /// <summary>True on the headset that owns (and is) this player.</summary>
        public bool IsLocal => IsMine;

        /// <summary>Latest state: written locally by the owner, received from the network by everyone else.</summary>
        public AvatarState State { get; private set; }

        /// <summary>True once there is a state worth drawing (the owner has filled it, or one was received).</summary>
        public bool HasState { get; private set; }

        bool m_SnapRequested;

        /// <summary>
        /// True once after a state arrives that should be applied instantly instead of smoothed:
        /// the first update, or a late-join snapshot (VelNet's packed state). Reading it clears it.
        /// </summary>
        public bool ConsumeSnapRequest()
        {
            var snap = m_SnapRequested;
            m_SnapRequested = false;
            return snap;
        }

        protected override void Awake()
        {
            base.Awake();
            serializationRateHz = TableTopSettings.Instance.AvatarSendRateHz;
        }

        void OnEnable() => PlayerRegistry.Register(this);

        void OnDisable() => PlayerRegistry.Unregister(this);

        void Update()
        {
            if (!IsMine)
                return;
            State = CaptureLocalState();
            HasState = true;
        }

        AvatarState CaptureLocalState()
        {
            FindRig();
            var anchor = SharedWorldAnchor.Instance;
            var settings = TableTopSettings.Instance;
            var pretendTiny = m_DebugPretendTiny;

            Pose ToAnchor(Transform t)
            {
                if (t == null)
                    return Pose.identity;
                var world = new Pose(t.position, t.rotation);
                var local = anchor != null ? anchor.WorldToAnchor(world) : world;
                if (pretendTiny)
                    local.position /= settings.Scale;
                return local;
            }

            return new AvatarState
            {
                // Task 7 replaces this with the LocalModeController's mode.
                Mode = pretendTiny ? PlayerMode.Tiny : PlayerMode.Giant,
                IsAligned = anchor != null && anchor.IsAligned,
                Head = ToAnchor(m_Head),
                LeftHand = ToAnchor(m_LeftController),
                RightHand = ToAnchor(m_RightController),
                LeftTracked = m_LeftController != null && ReadButton(m_LeftTrackedAction),
                RightTracked = m_RightController != null && ReadButton(m_RightTrackedAction),
                LeftGrip = ReadAxis(m_LeftGripAction),
                RightGrip = ReadAxis(m_RightGripAction),
                ColorIndex = (byte)(Mathf.Max(0, UserId) % TableTopAvatarView.PaletteSize),
            };
        }

        void FindRig()
        {
            if (m_RigSearched && m_Head != null)
                return;
            m_RigSearched = true;

            var origin = FindAnyObjectByType<XROrigin>();
            if (origin == null || origin.Camera == null)
                return;
            m_Head = origin.Camera.transform;
            var offset = origin.CameraFloorOffsetObject != null ? origin.CameraFloorOffsetObject.transform : origin.transform;
            m_LeftController = offset.Find("Left Controller");
            m_RightController = offset.Find("Right Controller");
            if (m_LeftController == null || m_RightController == null)
                Debug.LogWarning("[TableTopAvatarSync] Couldn't find 'Left Controller' / 'Right Controller' under the rig's Camera Offset; hands won't be sent.", this);
        }

        static float ReadAxis(InputActionReference reference)
        {
            var action = reference != null ? reference.action : null;
            return action != null && action.enabled ? Mathf.Clamp01(action.ReadValue<float>()) : 0f;
        }

        static bool ReadButton(InputActionReference reference)
        {
            var action = reference != null ? reference.action : null;
            return action != null && action.enabled && action.ReadValue<float>() > 0.5f;
        }

        protected override void SendState(NetworkWriter networkWriter) => AvatarStateCodec.Write(networkWriter, State);

        protected override void ReceiveState(NetworkReader networkReader)
        {
            State = AvatarStateCodec.Read(networkReader);
            if (receivingPackedState || !HasState)
                m_SnapRequested = true;
            HasState = true;
        }
    }
}
