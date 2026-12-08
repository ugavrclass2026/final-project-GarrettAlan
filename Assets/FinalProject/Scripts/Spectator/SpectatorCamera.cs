using FinalProject.Anchoring;
using FinalProject.Board;
using UnityEngine;

namespace FinalProject.Spectator
{
    /// <summary>
    /// Holds the spectator camera over the city (Task 35, design §5.11): looking toward +Z,
    /// <see cref="m_PitchDegrees"/> down, as close as it can while the board, a margin around it for the
    /// giants standing at the table, and <see cref="m_Height"/> above it all stay in view. Re-framed every
    /// frame from the window's aspect, so resizing or a different projector keeps everything on screen.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class SpectatorCamera : MonoBehaviour
    {
        [Tooltip("Degrees below horizontal.")]
        [SerializeField, Range(20f, 90f)] float m_PitchDegrees = 65f;

        [Tooltip("Vertical field of view (degrees).")]
        [SerializeField, Range(10f, 90f)] float m_VerticalFov = 40f;

        [Tooltip("Meters kept in view around the board's edge (giants stand at the table, hands reach over it).")]
        [SerializeField] float m_Margin = 0.3f;

        [Tooltip("Meters above the board kept in view (giants' heads and hands).")]
        [SerializeField] float m_Height = 0.6f;

        [Tooltip("Optional. Uses SharedWorldAnchor.Instance if left empty.")]
        [SerializeField] SharedWorldAnchor m_Anchor;

        Camera m_Camera;

        void Awake() => m_Camera = GetComponent<Camera>();

        void LateUpdate()
        {
            var anchor = m_Anchor != null ? m_Anchor : SharedWorldAnchor.Instance;
            m_Camera.fieldOfView = m_VerticalFov;
            var half = BoardDimensions.HalfExtents;
            var pose = SpectatorCameraMath.FramingPose(
                new Vector3(0f, m_Height * 0.5f, 0f),
                new Vector3(half.x + m_Margin, m_Height * 0.5f, half.y + m_Margin),
                m_PitchDegrees, m_VerticalFov, m_Camera.aspect);
            if (anchor != null)
                pose = anchor.AnchorToWorld(pose);
            transform.SetPositionAndRotation(pose.position, pose.rotation);
        }
    }
}
