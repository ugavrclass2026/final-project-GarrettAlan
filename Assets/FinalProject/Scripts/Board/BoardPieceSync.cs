using UnityEngine;
using VelNet;

namespace FinalProject.Board
{
    /// <summary>
    /// Networks one <see cref="LiftableRoof"/> (Task 5 Part B, design §5.3). The roof is a VelNet
    /// scene object (its <see cref="NetworkObject"/> is set up by BoardBuilder), owned by the master
    /// client until someone grabs it.
    ///
    /// What is sent: the roof's pose relative to its house, plus whether the owner is holding it.
    /// The house never moves within the board, so this is already board-relative: it means the same
    /// spot on every aligned headset and needs no anchor conversion, even while tiny mode scales the
    /// board up.
    ///
    /// Who sends: only the owner ("authority"). Grabbing a roof takes ownership, the owner's
    /// LiftableRoof glides it home on release, and that glide is streamed too. Everyone else keeps
    /// AutoReturn off and smooths toward the received pose. SyncState only sends while the pose is
    /// changing, so a roof at rest costs no bandwidth.
    ///
    /// Edge cases:
    ///   - Not in a room yet (or disconnected): this headset has authority, so roofs still work alone.
    ///   - The owner leaves: VelNet hands the roof to the master client; when authority arrives here
    ///     and nobody holds it, it glides home. Authority changes are detected by polling, because
    ///     VelNet doesn't raise OwnershipChanged in every case (for example a new master client).
    ///   - Someone else takes the roof while it's in my hand: my hand lets go (LiftableRoof.ForceRelease,
    ///     through Meta Interaction SDK's interactables), so two hands never fight over it.
    ///   - Two people grab within <see cref="k_ContestSeconds"/>: VelNet never echoes a client's own
    ///     message, so each side would see the other's grab last and both would end up non-owners.
    ///     Tie-break: the lower user id takes it back and keeps it; the other lets go.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(LiftableRoof))]
    public sealed class BoardPieceSync : SyncState
    {
        const float k_ContestSeconds = 0.5f;

        [Tooltip("How quickly non-owners catch up to the received pose (1/s). Higher = snappier, lower = smoother.")]
        [SerializeField] float m_Smoothing = 15f;

        LiftableRoof m_Roof;
        Pose m_Target;
        bool m_HasTarget;
        bool m_HadAuthority = true;
        float m_LocalGrabTime = float.NegativeInfinity;

        /// <summary>
        /// True when this headset decides where the roof is: it owns it, or there is no room to share
        /// it with yet.
        /// </summary>
        public bool HasAuthority => !VelNetManager.InRoom || IsMine;

        /// <summary>On non-owners: whether the owner reports holding the roof.</summary>
        public bool RemoteHeld { get; private set; }

        protected override void Awake()
        {
            base.Awake();
            m_Roof = GetComponent<LiftableRoof>();
            serializationRateHz = TableTopSettings.Instance.RoofSendRateHz;
        }

        void OnEnable()
        {
            m_Roof.Grabbed += OnGrabbed;
            if (networkObject != null)
                networkObject.OwnershipChanged += OnOwnershipChanged;
        }

        void OnDisable()
        {
            m_Roof.Grabbed -= OnGrabbed;
            if (networkObject != null)
                networkObject.OwnershipChanged -= OnOwnershipChanged;
        }

        void OnGrabbed(LiftableRoof _)
        {
            m_LocalGrabTime = Time.unscaledTime;
            if (VelNetManager.InRoom && !IsMine)
                networkObject.TakeOwnership(); // applies locally at once, so HasAuthority is true from here on
        }

        void OnOwnershipChanged(VelNetPlayer newOwner)
        {
            var local = VelNetManager.LocalPlayer;
            if (newOwner == null || local == null || newOwner == local)
                return;

            // Contested grab: both of us grabbed within the window. The lower user id keeps the roof.
            var contested = m_Roof.IsHeld && Time.unscaledTime - m_LocalGrabTime < k_ContestSeconds;
            if (contested && local.userid < newOwner.userid)
                networkObject.TakeOwnership();
        }

        void Update()
        {
            var authority = HasAuthority;
            if (authority != m_HadAuthority)
            {
                m_HadAuthority = authority;
                if (authority)
                    OnGainedAuthority();
                else
                    OnLostAuthority();
            }

            if (authority || !m_HasTarget)
                return;

            var t = 1f - Mathf.Exp(-m_Smoothing * Time.deltaTime);
            transform.SetLocalPositionAndRotation(
                Vector3.Lerp(transform.localPosition, m_Target.position, t),
                Quaternion.Slerp(transform.localRotation, m_Target.rotation, t));
        }

        void OnGainedAuthority()
        {
            m_Roof.AutoReturn = true;
            m_HasTarget = false;
            RemoteHeld = false;
            // Inherited a roof nobody is holding here (the owner left, or we dropped out of the room): send it home.
            if (!m_Roof.IsHeld && !IsAtRest())
                m_Roof.ReturnToRest();
        }

        void OnLostAuthority()
        {
            // The new owner drives the pose now; stop our own glide and let go if we were holding it.
            m_Roof.AutoReturn = false;
            m_Roof.CancelReturn();
            if (m_Roof.IsHeld)
                m_Roof.ForceRelease();
        }

        bool IsAtRest()
        {
            var rest = m_Roof.RestLocalPose;
            return (transform.localPosition - rest.position).sqrMagnitude < 1e-8f &&
                   Quaternion.Angle(transform.localRotation, rest.rotation) < 0.1f;
        }

        protected override void SendState(NetworkWriter networkWriter)
        {
            networkWriter.Write(transform.localPosition);
            networkWriter.Write(transform.localRotation);
            networkWriter.Write(m_Roof.IsHeld);
        }

        protected override void ReceiveState(NetworkReader networkReader)
        {
            var position = networkReader.ReadVector3();
            var rotation = networkReader.ReadQuaternion();
            RemoteHeld = networkReader.ReadBool();

            if (HasAuthority)
                return; // a stale packet from the previous owner; we decide now

            m_Target = new Pose(position, rotation);
            // Late-join snapshots and the first update are applied at once; the live stream is smoothed.
            if (receivingPackedState || !m_HasTarget)
                transform.SetLocalPositionAndRotation(position, rotation);
            m_HasTarget = true;
        }
    }
}
