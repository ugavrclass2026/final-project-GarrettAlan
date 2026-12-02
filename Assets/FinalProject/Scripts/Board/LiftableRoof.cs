using System;
using System.Collections.Generic;
using Oculus.Interaction;
using UnityEngine;

namespace FinalProject.Board
{
    /// <summary>
    /// A roof a giant can lift off its building to look inside. While held it follows the hand
    /// (Meta Interaction SDK's <see cref="Grabbable"/> does that); when released it glides back onto
    /// its building, so the city stays intact for everyone (implementation plan, Task 5).
    ///
    /// This is the local, single-player half of a roof. The networking (Task 5, BoardPieceSync)
    /// goes on the same object: it takes ownership on grab, and on non-owners it sets
    /// <see cref="AutoReturn"/> to false and drives the pose from the network instead.
    ///
    /// The rest pose is stored relative to the parent (the building), so it is in board space and
    /// survives the board being re-aligned or scaled up for tiny mode.
    ///
    /// Grabbing (Task 19): the roof's <see cref="Grabbable"/> receives pointer events from a
    /// HandGrabInteractable (hands, and controller-driven hands), a GrabInteractable (controller
    /// grip) and a RayInteractable (controller ray); this component only listens to the
    /// Grabbable's Select / Unselect events. Public API unchanged from the XRI version.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Grabbable))]
    public sealed class LiftableRoof : MonoBehaviour
    {
        [Tooltip("Seconds to glide back onto the building after being released.")]
        [SerializeField] float m_ReturnSeconds = 0.5f;

        Grabbable m_Grab;
        readonly List<IInteractable> m_Interactables = new List<IInteractable>();
        readonly List<int> m_ReleaseIds = new List<int>();
        Pose m_RestLocalPose;
        Pose m_ReturnFrom;
        float m_ReturnProgress = -1f; // < 0 when not returning

        /// <summary>When true (default), the roof returns to rest by itself when released.</summary>
        public bool AutoReturn { get; set; } = true;

        /// <summary>True while any hand or controller is holding the roof on this headset.</summary>
        public bool IsHeld => m_Grab != null && m_Grab.SelectingPointsCount > 0;

        /// <summary>True while gliding back to the rest pose.</summary>
        public bool IsReturning => m_ReturnProgress >= 0f;

        /// <summary>The pose on top of its building, relative to the parent transform.</summary>
        public Pose RestLocalPose => m_RestLocalPose;

        /// <summary>Raised when a local hand or controller grabs the roof.</summary>
        public event Action<LiftableRoof> Grabbed;

        /// <summary>Raised when the last local hand or controller lets go.</summary>
        public event Action<LiftableRoof> Released;

        void Awake()
        {
            m_Grab = GetComponent<Grabbable>();
            // The hand-grab, grip and ray interactables BoardBuilder puts under the roof (for ForceRelease).
            foreach (var behaviour in GetComponentsInChildren<MonoBehaviour>(true))
                if (behaviour is IInteractable interactable)
                    m_Interactables.Add(interactable);
            m_RestLocalPose = new Pose(transform.localPosition, transform.localRotation);
        }

        void OnEnable()
        {
            m_Grab.WhenPointerEventRaised += OnPointerEvent;
        }

        void OnDisable()
        {
            m_Grab.WhenPointerEventRaised -= OnPointerEvent;
            m_ReturnProgress = -1f;
        }

        void OnPointerEvent(PointerEvent evt)
        {
            switch (evt.Type)
            {
                case PointerEventType.Select:
                    m_ReturnProgress = -1f;
                    Grabbed?.Invoke(this);
                    break;
                case PointerEventType.Unselect:
                case PointerEventType.Cancel:
                    // The Grabbable has already dropped this pointer when the event arrives.
                    if (m_Grab.SelectingPointsCount > 0)
                        return; // still held by the other hand
                    Released?.Invoke(this);
                    if (AutoReturn)
                        ReturnToRest();
                    break;
            }
        }

        /// <summary>Starts gliding back onto the building.</summary>
        public void ReturnToRest()
        {
            m_ReturnFrom = new Pose(transform.localPosition, transform.localRotation);
            m_ReturnProgress = 0f;
        }

        /// <summary>Stops a glide in progress and leaves the roof where it is (BoardPieceSync, when another headset takes over).</summary>
        public void CancelReturn() => m_ReturnProgress = -1f;

        /// <summary>
        /// Makes every local hand or controller holding this roof let go, without the roof gliding home
        /// by itself unless <see cref="AutoReturn"/> is on (BoardPieceSync turns it off first when another
        /// headset takes the roof). Uses the Interaction SDK's own release path
        /// (IInteractable.RemoveInteractorByIdentifier), so the interactors and the Grabbable stay in step.
        /// </summary>
        public void ForceRelease()
        {
            foreach (var interactable in m_Interactables)
            {
                m_ReleaseIds.Clear();
                foreach (var interactor in interactable.SelectingInteractorViews)
                    m_ReleaseIds.Add(interactor.Identifier);
                foreach (var id in m_ReleaseIds)
                    interactable.RemoveInteractorByIdentifier(id);
            }
        }

        /// <summary>
        /// Turns this headset's ability to grab the roof on or off (Task 7: off while tiny, so a tiny
        /// player can't lift a roof from inside the street). Switches the roof's hand-grab, grip and ray
        /// interactable objects; drops the roof first if it is being held here. Other headsets are unaffected.
        /// </summary>
        public void SetLocallyGrabbable(bool grabbable)
        {
            if (!grabbable)
                ForceRelease();
            foreach (var interactable in m_Interactables)
                if (interactable is Component component && component.gameObject != gameObject)
                    component.gameObject.SetActive(grabbable);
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
