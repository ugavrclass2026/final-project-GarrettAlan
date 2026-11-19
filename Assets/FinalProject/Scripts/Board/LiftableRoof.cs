using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FinalProject.Board
{
    /// <summary>
    /// A roof a giant can lift off its building to look inside. While held it follows the hand
    /// (the <see cref="XRGrabInteractable"/> does that); when released it glides back onto its
    /// building, so the city stays intact for everyone (implementation plan, Task 5).
    ///
    /// This is the local, single-player half of a roof. The networking (Task 5, BoardPieceSync)
    /// goes on the same object: it takes ownership on grab, and on non-owners it sets
    /// <see cref="AutoReturn"/> to false and drives the pose from the network instead.
    ///
    /// The rest pose is stored relative to the parent (the building), so it is in board space and
    /// survives the board being re-aligned or scaled up for tiny mode.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(XRGrabInteractable))]
    public sealed class LiftableRoof : MonoBehaviour
    {
        [Tooltip("Seconds to glide back onto the building after being released.")]
        [SerializeField] float m_ReturnSeconds = 0.5f;

        XRGrabInteractable m_Grab;
        Pose m_RestLocalPose;
        Pose m_ReturnFrom;
        float m_ReturnProgress = -1f; // < 0 when not returning

        /// <summary>When true (default), the roof returns to rest by itself when released.</summary>
        public bool AutoReturn { get; set; } = true;

        /// <summary>True while any interactor is holding the roof on this headset.</summary>
        public bool IsHeld => m_Grab != null && m_Grab.isSelected;

        /// <summary>True while gliding back to the rest pose.</summary>
        public bool IsReturning => m_ReturnProgress >= 0f;

        /// <summary>The pose on top of its building, relative to the parent transform.</summary>
        public Pose RestLocalPose => m_RestLocalPose;

        /// <summary>Raised when a local interactor grabs the roof.</summary>
        public event Action<LiftableRoof> Grabbed;

        /// <summary>Raised when the last local interactor lets go.</summary>
        public event Action<LiftableRoof> Released;

        void Awake()
        {
            m_Grab = GetComponent<XRGrabInteractable>();
            m_RestLocalPose = new Pose(transform.localPosition, transform.localRotation);
        }

        void OnEnable()
        {
            m_Grab.selectEntered.AddListener(OnSelectEntered);
            m_Grab.selectExited.AddListener(OnSelectExited);
        }

        void OnDisable()
        {
            m_Grab.selectEntered.RemoveListener(OnSelectEntered);
            m_Grab.selectExited.RemoveListener(OnSelectExited);
            m_ReturnProgress = -1f;
        }

        void OnSelectEntered(SelectEnterEventArgs args)
        {
            m_ReturnProgress = -1f;
            Grabbed?.Invoke(this);
        }

        void OnSelectExited(SelectExitEventArgs args)
        {
            if (m_Grab.isSelected)
                return; // still held by the other hand
            Released?.Invoke(this);
            if (AutoReturn)
                ReturnToRest();
        }

        /// <summary>Starts gliding back onto the building.</summary>
        public void ReturnToRest()
        {
            m_ReturnFrom = new Pose(transform.localPosition, transform.localRotation);
            m_ReturnProgress = 0f;
        }

        /// <summary>Puts the roof back on its building immediately.</summary>
        public void SnapToRest()
        {
            m_ReturnProgress = -1f;
            transform.SetLocalPositionAndRotation(m_RestLocalPose.position, m_RestLocalPose.rotation);
        }

        void Update()
        {
            if (m_ReturnProgress < 0f)
                return;
            if (IsHeld)
            {
                m_ReturnProgress = -1f;
                return;
            }

            m_ReturnProgress = Mathf.Min(1f, m_ReturnProgress + Time.deltaTime / Mathf.Max(0.01f, m_ReturnSeconds));
            var t = Mathf.SmoothStep(0f, 1f, m_ReturnProgress);
            transform.SetLocalPositionAndRotation(
                Vector3.Lerp(m_ReturnFrom.position, m_RestLocalPose.position, t),
                Quaternion.Slerp(m_ReturnFrom.rotation, m_RestLocalPose.rotation, t));
            if (m_ReturnProgress >= 1f)
                m_ReturnProgress = -1f;
        }
    }
}
