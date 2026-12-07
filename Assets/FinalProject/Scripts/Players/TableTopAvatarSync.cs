using System;
using FinalProject.Anchoring;
using Oculus.Interaction.Input;
using Unity.XR.CoreUtils;
using UnityEngine;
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
    /// Hands (Task 19): read from Meta Interaction SDK's merged hand for each side (the IHand on the
    /// rig's ComprehensiveInteractorsLeft/Right), which is the tracked hand or, while a controller is
    /// held, the controller-driven hand. The mitten pose is built from hand joints: centered on the
    /// middle-finger knuckle, +Z from the wrist toward the fingers, +Y out of the back of the hand.
    /// Grip is the index pinch strength (the SDK drives it from the controller in controller mode).
    /// Finger curls (for the giant mannequin) come from the hand joints, or from the controller's
    /// trigger, grip and thumb sensors while a controller is held.
    /// </summary>
    public sealed class TableTopAvatarSync : SyncState
    {
        [Header("Debug (Editor testing before tiny mode exists)")]
        [Tooltip("Owner only: report Mode = Tiny and shrink the sent poses by 1/S toward the board origin, so other headsets see a tiny figure.")]
        [SerializeField] bool m_DebugPretendTiny;

        Transform m_Head;
        IHand m_LeftHand;
        IHand m_RightHand;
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

            Pose ToAnchor(Pose world)
            {
                var local = anchor != null ? anchor.WorldToAnchor(world) : world;
                if (pretendTiny)
                    local.position /= settings.Scale;
                return local;
            }

            var head = m_Head != null ? new Pose(m_Head.position, m_Head.rotation) : Pose.identity;
            var leftTracked = TryGetMittenPose(m_LeftHand, out var left);
            var rightTracked = TryGetMittenPose(m_RightHand, out var right);
            var leftCurls = leftTracked ? GetCurls(m_LeftHand, left, OVRInput.Handedness.LeftHanded) : default;
            var rightCurls = rightTracked ? GetCurls(m_RightHand, right, OVRInput.Handedness.RightHanded) : default;

            return new AvatarState
            {
                // The real mode comes from tiny mode (Task 7); the debug toggle still overrides it.
                Mode = pretendTiny ? PlayerMode.Tiny
                    : LocalModeController.Instance != null ? LocalModeController.Instance.Mode : PlayerMode.Giant,
                IsAligned = anchor != null && anchor.IsAligned,
                Head = ToAnchor(head),
                LeftHand = leftTracked ? ToAnchor(left) : Pose.identity,
                RightHand = rightTracked ? ToAnchor(right) : Pose.identity,
                LeftTracked = leftTracked,
                RightTracked = rightTracked,
                LeftGrip = leftTracked ? Mathf.Clamp01(m_LeftHand.GetFingerPinchStrength(HandFinger.Index)) : 0f,
                RightGrip = rightTracked ? Mathf.Clamp01(m_RightHand.GetFingerPinchStrength(HandFinger.Index)) : 0f,
                LeftCurls = leftCurls,
                RightCurls = rightCurls,
                ColorIndex = (byte)(Mathf.Max(0, UserId) % TableTopAvatarView.PaletteSize),
                Powers = PowerUps.LocalPowerFlags, // Task 30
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
            m_LeftHand = FindSideHand(origin.transform, "ComprehensiveInteractorsLeft");
            m_RightHand = FindSideHand(origin.transform, "ComprehensiveInteractorsRight");
            if (m_LeftHand == null || m_RightHand == null)
                Debug.LogWarning("[TableTopAvatarSync] Couldn't find the Interaction SDK hands (ComprehensiveInteractorsLeft/Right under the XR Origin); hands won't be sent.", this);
        }

        /// <summary>The Interaction SDK hand on the named per-side object under <paramref name="root"/> (also used by GiantCatcher).</summary>
        internal static IHand FindSideHand(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name)
                    return t.GetComponent<IHand>();
            return null;
        }

        /// <summary>World pose for the avatar mitten, from the hand's joints; false while untracked.</summary>
        static bool TryGetMittenPose(IHand hand, out Pose pose)
        {
            pose = Pose.identity;
            if (hand == null || !hand.IsTrackedDataValid ||
                !hand.GetJointPose(HandJointId.HandWristRoot, out var wrist) ||
                !hand.GetJointPose(HandJointId.HandMiddle1, out var middle) ||
                !hand.GetJointPose(HandJointId.HandIndex1, out var index) ||
                !hand.GetJointPose(HandJointId.HandPinky1, out var pinky))
                return false;

            var forward = middle.position - wrist.position;
            if (forward.sqrMagnitude < 1e-6f)
                return false;
            // Index-to-pinky crossed with forward points out of the back of the hand; the sign flips
            // between hands because the index finger is on opposite sides.
            var across = index.position - pinky.position;
            var back = Vector3.Cross(forward, across) * (hand.Handedness == Handedness.Left ? 1f : -1f);
            if (back.sqrMagnitude < 1e-8f)
                return false;
            pose = new Pose(middle.position, Quaternion.LookRotation(forward.normalized, back.normalized));
            return true;
        }

        /// <summary>
        /// Per-finger curls (Task 21 Step 3c). Holding a Touch controller: from its trigger, grip and
        /// thumb touch sensors, since the controller-driven hand's joints aren't a reliable copy of
        /// the real fingers. Bare hands: measured from the tracked joints, using the mitten frame's
        /// back-of-hand direction for the curl axis.
        /// </summary>
        static HandCurls GetCurls(IHand hand, Pose worldMitten, OVRInput.Handedness side)
        {
            var controller = OVRInput.GetActiveControllerForHand(side);
            if (controller == OVRInput.Controller.LTouch || controller == OVRInput.Controller.RTouch)
            {
                var thumbDown = OVRInput.Get(OVRInput.NearTouch.PrimaryThumbButtons, controller) ||
                                OVRInput.Get(OVRInput.Touch.PrimaryThumbRest, controller) ||
                                OVRInput.Get(OVRInput.Touch.PrimaryThumbstick, controller);
                return HandCurls.FromController(
                    OVRInput.Get(OVRInput.Axis1D.PrimaryIndexTrigger, controller),
                    OVRInput.Get(OVRInput.NearTouch.PrimaryIndexTrigger, controller),
                    OVRInput.Get(OVRInput.Axis1D.PrimaryHandTrigger, controller),
                    thumbDown);
            }

            if (!hand.GetJointPose(HandJointId.HandWristRoot, out var wrist))
                return default;
            var back = worldMitten.rotation * Vector3.up;
            var forward = worldMitten.rotation * Vector3.forward;
            var curlAxis = Vector3.Cross(back, forward); // as in MannequinRig: toward the palm is positive

            float Finger(HandJointId knuckle, HandJointId middle, HandJointId end, HandJointId tip) =>
                hand.GetJointPose(knuckle, out var a) && hand.GetJointPose(middle, out var b) &&
                hand.GetJointPose(end, out var c) && hand.GetJointPose(tip, out var d)
                    ? HandCurls.FingerCurl(wrist.position, a.position, b.position, c.position, d.position, curlAxis)
                    : 0f;

            var curls = new HandCurls
            {
                Index = Finger(HandJointId.HandIndex1, HandJointId.HandIndex2, HandJointId.HandIndex3, HandJointId.HandIndexTip),
                Middle = Finger(HandJointId.HandMiddle1, HandJointId.HandMiddle2, HandJointId.HandMiddle3, HandJointId.HandMiddleTip),
                Ring = Finger(HandJointId.HandRing1, HandJointId.HandRing2, HandJointId.HandRing3, HandJointId.HandRingTip),
                Pinky = Finger(HandJointId.HandPinky1, HandJointId.HandPinky2, HandJointId.HandPinky3, HandJointId.HandPinkyTip),
            };
            if (hand.GetJointPose(HandJointId.HandThumb1, out var t1) && hand.GetJointPose(HandJointId.HandThumb2, out var t2) &&
                hand.GetJointPose(HandJointId.HandThumb3, out var t3) && hand.GetJointPose(HandJointId.HandThumbTip, out var t4))
                curls.Thumb = HandCurls.ThumbCurl(t1.position, t2.position, t3.position, t4.position);
            return curls;
        }

        /// <summary>
        /// Raised on every headset that hears a catch (Task 24): the tiny player who was caught, and
        /// the catching giant's user id. Experience hook (scores, rounds); GiantCatcher reacts to it.
        /// </summary>
        public static event Action<TableTopAvatarSync, int> Caught;

        /// <summary>
        /// Tells everyone (the caught player's headset included) that a giant caught this tiny player.
        /// Any headset may call it, not only the owner (VelNet RPCs don't need ownership); it also runs
        /// here once the message is sent.
        /// </summary>
        public void SendCaught(int giantUserId) =>
            SendRPC(nameof(RpcCaught), true, BitConverter.GetBytes(giantUserId));

        // VelNet RPC (dispatched by the index of this class's methods sorted by name: every build must match).
        void RpcCaught(byte[] message)
        {
            var giantUserId = message != null && message.Length >= 4 ? BitConverter.ToInt32(message, 0) : -1;
            Caught?.Invoke(this, giantUserId);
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
