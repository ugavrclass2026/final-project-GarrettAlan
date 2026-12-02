using System;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace FinalProject.Anchoring
{
    /// <summary>
    /// The shared coordinate frame for the whole experience: the board on the real table.
    ///
    /// Every headset aligns this transform to the same physical AprilTags, so a pose expressed
    /// relative to it means the same physical spot on every headset. That is what networking
    /// relies on: send poses in anchor space (<see cref="WorldToAnchor(Pose)"/>), and receivers
    /// convert them back with <see cref="AnchorToWorld(Pose)"/>. Shared content (the board, avatars
    /// placed on it) should be parented under this transform or positioned through these helpers.
    ///
    /// Convention: origin = midpoint between the two tags, on the table surface. +Y = up (gravity).
    /// +Z = horizontal direction from tag A to tag B (plus <c>yawOffsetDegrees</c> on the aligner).
    ///
    /// Once aligned, the pose is pinned to an AR anchor (a Meta spatial anchor on Quest) when one is
    /// available, so a headset recenter or tracking correction moves the anchor with the real table
    /// instead of leaving the board floating where the table used to be.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SharedWorldAnchor : MonoBehaviour
    {
        [Tooltip("Pin the aligned pose to an AR anchor so recenter and tracking corrections don't move the board off the table.")]
        [SerializeField] bool m_PinToSpatialAnchor = true;

        [Tooltip("Optional. Found automatically if left empty.")]
        [SerializeField] ARAnchorManager m_AnchorManager;

        /// <summary>The anchor in the loaded scene. There should be exactly one.</summary>
        public static SharedWorldAnchor Instance { get; private set; }

        /// <summary>True once this headset has been aligned to the physical tags.</summary>
        public bool IsAligned { get; private set; }

        /// <summary>True while the pose is following a tracked AR anchor.</summary>
        public bool IsPinnedToSpatialAnchor => m_PinnedAnchor != null;

        /// <summary>Current world pose of the shared frame.</summary>
        public Pose WorldPose => new Pose(transform.position, transform.rotation);

        /// <summary>
        /// The anchor's real pose on the table: the last aligned (and spatial-anchor-tracked) pose.
        /// Updated only while no local view override is active (Task 6), because in tiny mode the rig
        /// moves around, and a spatial anchor under the XR Origin would move with it.
        /// </summary>
        public Pose AlignedWorldPose { get; private set; } = Pose.identity;

        /// <summary>True while this headset shows its own scaled-up copy of the board (tiny mode, Task 6/7).</summary>
        public bool HasLocalViewOverride { get; private set; }

        /// <summary>Raised each time a new alignment is applied (first alignment and every re-align).</summary>
        public event Action<SharedWorldAnchor> Aligned;

        /// <summary>Raised when alignment is cleared (for example when a re-align starts).</summary>
        public event Action<SharedWorldAnchor> AlignmentCleared;

        ARAnchor m_PinnedAnchor;
        int m_AlignmentVersion;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogError($"[SharedWorldAnchor] More than one anchor in the scene ({Instance.name}, {name}). Only the first is used.", this);
                return;
            }
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        void LateUpdate()
        {
            // Follow the spatial anchor so runtime tracking corrections are applied to the board.
            // Not while tiny: the override owns the transform, and the rig (with the spatial anchor
            // under it) may have moved, so following it would drag the board along.
            if (HasLocalViewOverride)
                return;
            if (m_PinnedAnchor != null && m_PinnedAnchor.trackingState == TrackingState.Tracking)
            {
                transform.SetPositionAndRotation(m_PinnedAnchor.transform.position, m_PinnedAnchor.transform.rotation);
                AlignedWorldPose = new Pose(transform.position, transform.rotation);
            }
        }

        /// <summary>Applies a freshly measured alignment.</summary>
        public void SetAlignedPose(Pose worldPose)
        {
            m_AlignmentVersion++;
            ReleasePinnedAnchor();

            AlignedWorldPose = worldPose;
            if (HasLocalViewOverride)
                Debug.LogWarning("[SharedWorldAnchor] New alignment while the local view override is active; it takes effect when the override is cleared.", this);
            else
                transform.SetPositionAndRotation(worldPose.position, worldPose.rotation);
            IsAligned = true;
            Aligned?.Invoke(this);

            if (m_PinToSpatialAnchor)
                PinToSpatialAnchor(worldPose, m_AlignmentVersion);
        }

        /// <summary>Marks the anchor as unaligned (content should treat its pose as unknown).</summary>
        public void ClearAlignment()
        {
            m_AlignmentVersion++;
            ReleasePinnedAnchor();
            if (!IsAligned)
                return;
            IsAligned = false;
            AlignmentCleared?.Invoke(this);
        }

        // ---- Local view override (tiny mode, design §4, Task 6) ----

        /// <summary>
        /// Shows this headset's copy of the board at <paramref name="worldPose"/>, scaled up uniformly by
        /// <paramref name="scale"/> (see TinyViewMath.TinyAnchorPose). Only this headset changes: shared
        /// poses still go through the conversions below, which include the scale, so other headsets see
        /// this player at 1/scale size. While set, the spatial anchor is not followed.
        /// </summary>
        public void SetLocalViewOverride(Pose worldPose, float scale)
        {
            HasLocalViewOverride = true;
            transform.SetPositionAndRotation(worldPose.position, worldPose.rotation);
            transform.localScale = Vector3.one * scale;
        }

        /// <summary>
        /// Puts the board back on the table: scale 1 at <see cref="AlignedWorldPose"/>. Following the
        /// spatial anchor resumes from the next frame. Restore the XR Origin's own pose before calling
        /// this (Task 7), so the spatial anchor is back where the table is.
        /// </summary>
        public void ClearLocalViewOverride()
        {
            HasLocalViewOverride = false;
            transform.localScale = Vector3.one;
            transform.SetPositionAndRotation(AlignedWorldPose.position, AlignedWorldPose.rotation);
        }

        // ---- Conversions for networking and content placement ----

        public Vector3 WorldToAnchor(Vector3 worldPoint) => transform.InverseTransformPoint(worldPoint);
        public Vector3 AnchorToWorld(Vector3 anchorPoint) => transform.TransformPoint(anchorPoint);
        public Vector3 WorldToAnchorDirection(Vector3 worldDirection) => transform.InverseTransformDirection(worldDirection);
        public Vector3 AnchorToWorldDirection(Vector3 anchorDirection) => transform.TransformDirection(anchorDirection);
        public Quaternion WorldToAnchor(Quaternion worldRotation) => Quaternion.Inverse(transform.rotation) * worldRotation;
        public Quaternion AnchorToWorld(Quaternion anchorRotation) => transform.rotation * anchorRotation;
        public Pose WorldToAnchor(Pose worldPose) => new Pose(WorldToAnchor(worldPose.position), WorldToAnchor(worldPose.rotation));
        public Pose AnchorToWorld(Pose anchorPose) => new Pose(AnchorToWorld(anchorPose.position), AnchorToWorld(anchorPose.rotation));

        async void PinToSpatialAnchor(Pose worldPose, int version)
        {
            if (m_AnchorManager == null)
                m_AnchorManager = FindAnyObjectByType<ARAnchorManager>();
            if (m_AnchorManager == null || !m_AnchorManager.enabled || m_AnchorManager.subsystem == null || !m_AnchorManager.subsystem.running)
            {
                Debug.Log("[SharedWorldAnchor] No running ARAnchorManager; using the unpinned pose.");
                return;
            }

            // AR anchors are created in session space, which is the XR Origin's tracking space.
            // AR Foundation converts the world pose for us.
            Result<ARAnchor> result;
            try
            {
                result = await m_AnchorManager.TryAddAnchorAsync(worldPose);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SharedWorldAnchor] Creating the spatial anchor threw; using the unpinned pose. {e.Message}");
                return;
            }

            if (this == null)
                return;

            if (!result.status.IsSuccess() || result.value == null)
            {
                Debug.LogWarning($"[SharedWorldAnchor] Could not create a spatial anchor ({result.status.statusCode}); using the unpinned pose.");
                return;
            }

            if (version != m_AlignmentVersion)
            {
                // A newer alignment (or a clear) happened while this anchor was being created.
                m_AnchorManager.TryRemoveAnchor(result.value);
                return;
            }

            m_PinnedAnchor = result.value;
            m_PinnedAnchor.name = "Shared World Anchor (spatial)";
            Debug.Log("[SharedWorldAnchor] Pinned to a spatial anchor.");
        }

        void ReleasePinnedAnchor()
        {
            if (m_PinnedAnchor == null)
                return;
            if (m_AnchorManager != null && m_AnchorManager.subsystem != null && m_AnchorManager.subsystem.running)
                m_AnchorManager.TryRemoveAnchor(m_PinnedAnchor);
            else
                Destroy(m_PinnedAnchor.gameObject);
            m_PinnedAnchor = null;
        }
    }
}
