using FinalProject.Anchoring;
using FinalProject.Players;
using Oculus.Interaction.Input;
using Unity.XR.CoreUtils;
using UnityEngine;

namespace FinalProject.Board
{
    /// <summary>
    /// Hand cutaway (Task 28, design §5.8): on a giant's headset, a round hole opens in towers, roofs and
    /// balconies around each of the giant's hands, so the giant can see inside while reaching in.
    ///
    /// Every frame this sends each hole's center (a point <see cref="TableTopSettings.HandCutawayForward"/>
    /// ahead of a held controller along its pointing direction, else ahead of the bare hand's palm) and the hole radius to the
    /// <c>FinalProject/Hand Cutaway Lit</c> shader as global shader values (<c>_HandCutawayHand0/1</c>,
    /// <c>_HandCutawayEdge</c>); the shader does the rest (see <c>Shaders/HandCutaway.hlsl</c>). Only
    /// this headset's view changes: nothing is sent over the network, colliders don't change, and tiny
    /// players never see the holes. Off (radius 0) while this player is tiny or mid-shrink, before the
    /// board is aligned, and for a hand that isn't tracked. Size: <see cref="TableTopSettings.HandCutawayRadius"/>
    /// <see cref="TableTopSettings.HandCutawayEdge"/> and <see cref="TableTopSettings.HandCutawayForward"/>, read every frame so they can be tuned in Play mode.
    ///
    /// Lives on the board prefab's root (<c>BoardBuilder</c> adds it), so it needs no scene object.
    /// </summary>
    public sealed class HandCutaway : MonoBehaviour
    {
        static readonly int s_Hand0 = Shader.PropertyToID("_HandCutawayHand0");
        static readonly int s_Hand1 = Shader.PropertyToID("_HandCutawayHand1");
        static readonly int s_Edge = Shader.PropertyToID("_HandCutawayEdge");

        sealed class HandSlot
        {
            public OVRInput.Handedness Side;
            public string InteractorName;
            public IHand Hand;
            public Transform Anchor;
        }

        readonly HandSlot[] m_Hands =
        {
            new HandSlot { Side = OVRInput.Handedness.LeftHanded, InteractorName = "ComprehensiveInteractorsLeft" },
            new HandSlot { Side = OVRInput.Handedness.RightHanded, InteractorName = "ComprehensiveInteractorsRight" },
        };

        SharedWorldAnchor m_Anchor;
        LocalModeController m_ModeController;
        bool m_RigFound;

        void Awake()
        {
            m_Anchor = FindAnyObjectByType<SharedWorldAnchor>();
            m_ModeController = FindAnyObjectByType<LocalModeController>();
        }

        void OnDisable() => SetHoles(Vector4.zero, Vector4.zero, 0f);

        void LateUpdate()
        {
            var settings = TableTopSettings.Instance;
            var radius = settings.HandCutawayRadius;
            var mode = m_ModeController != null ? m_ModeController.Mode : PlayerMode.Giant;
            var active = radius > 0f && mode == PlayerMode.Giant && m_Anchor != null && m_Anchor.IsAligned;
            if (!active)
            {
                SetHoles(Vector4.zero, Vector4.zero, 0f);
                return;
            }

            FindRig();
            var forward = settings.HandCutawayForward;
            SetHoles(HoleFor(m_Hands[0], radius, forward), HoleFor(m_Hands[1], radius, forward), settings.HandCutawayEdge);
        }

        /// <summary>
        /// xyz = the hole's center in world space, w = the hole's radius (0 = no hole: nothing tracked).
        /// The center is <paramref name="forward"/> meters ahead of the hand or controller, so the hole
        /// opens in front of it.
        /// </summary>
        static Vector4 HoleFor(HandSlot slot, float radius, float forward)
        {
            // A held controller first, as GiantCatcher and OVRCameraRig decide it: ahead of the controller
            // along its pointing direction. Not the hand around it: the rig's OVRManager has controller-
            // driven hand poses on (Conforming To Controller), so while a controller is held the SDK
            // reports a valid hand wrapped around the handle; its palm sits beside the handle, on the
            // outside, and its wrist-to-knuckle direction points diagonally outward, which put the hole
            // several cm outside each controller (Garrett's headset test, 2026-12-07).
            var controller = OVRInput.GetActiveControllerForHand(slot.Side);
            var isTouch = controller == OVRInput.Controller.LTouch || controller == OVRInput.Controller.RTouch;
            if (isTouch && slot.Anchor != null && OVRInput.GetControllerPositionTracked(controller))
            {
                var p = slot.Anchor.position + slot.Anchor.forward * forward;
                return new Vector4(p.x, p.y, p.z, radius);
            }

            // Bare hand: ahead of the palm along the hand's pointing direction (wrist to middle knuckle,
            // as the avatar uses).
            var hand = slot.Hand;
            if (hand != null && hand.IsTrackedDataValid && hand.GetJointPose(HandJointId.HandPalm, out var palm))
            {
                var center = palm.position;
                if (hand.GetJointPose(HandJointId.HandWristRoot, out var wrist) &&
                    hand.GetJointPose(HandJointId.HandMiddle1, out var middle))
                {
                    var dir = middle.position - wrist.position;
                    if (dir.sqrMagnitude > 1e-6f)
                        center += dir.normalized * forward;
                }
                return new Vector4(center.x, center.y, center.z, radius);
            }
            return Vector4.zero;
        }

        static void SetHoles(Vector4 hand0, Vector4 hand1, float edge)
        {
            Shader.SetGlobalVector(s_Hand0, hand0);
            Shader.SetGlobalVector(s_Hand1, hand1);
            Shader.SetGlobalFloat(s_Edge, edge);
        }

        /// <summary>The rig's hands, found once (same lookup as <see cref="GiantCatcher"/>).</summary>
        void FindRig()
        {
            if (m_RigFound)
                return;
            var origin = FindAnyObjectByType<XROrigin>();
            var rig = FindAnyObjectByType<OVRCameraRig>();
            if (origin == null && rig == null)
                return;
            m_RigFound = true;
            foreach (var slot in m_Hands)
            {
                if (origin != null)
                    slot.Hand = TableTopAvatarSync.FindSideHand(origin.transform, slot.InteractorName);
                if (rig != null)
                    slot.Anchor = slot.Side == OVRInput.Handedness.LeftHanded ? rig.leftHandAnchor : rig.rightHandAnchor;
            }
        }
    }
}
