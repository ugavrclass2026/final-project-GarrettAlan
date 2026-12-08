using UnityEngine;

namespace FinalProject.Spectator
{
    /// <summary>
    /// Where the spectator camera sits (Task 35). Pure, so it's unit tested (SpectatorCameraMathTests).
    /// </summary>
    public static class SpectatorCameraMath
    {
        /// <summary>
        /// A camera pose (in the box's space) that looks toward +Z, <paramref name="pitchDegrees"/> below
        /// horizontal, at the box center, from the closest distance at which all 8 corners of the box are
        /// inside a view with this vertical FOV and aspect (width / height).
        /// </summary>
        public static Pose FramingPose(Vector3 boxCenter, Vector3 boxHalfSize, float pitchDegrees,
            float verticalFovDegrees, float aspect)
        {
            var rotation = Quaternion.Euler(pitchDegrees, 0f, 0f);
            var forward = rotation * Vector3.forward;
            var right = rotation * Vector3.right;
            var up = rotation * Vector3.up;
            var tanV = Mathf.Tan(Mathf.Clamp(verticalFovDegrees, 1f, 179f) * 0.5f * Mathf.Deg2Rad);
            var tanH = tanV * Mathf.Max(0.01f, aspect);

            // A corner at offset o from the center has depth d + o·forward; it fits when
            // |o·right| <= depth·tanH and |o·up| <= depth·tanV. Take the largest d any corner needs.
            var distance = 0.01f;
            for (var i = 0; i < 8; i++)
            {
                var offset = Vector3.Scale(boxHalfSize,
                    new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                var along = Vector3.Dot(offset, forward);
                distance = Mathf.Max(distance,
                    Mathf.Abs(Vector3.Dot(offset, right)) / tanH - along,
                    Mathf.Abs(Vector3.Dot(offset, up)) / tanV - along);
            }
            return new Pose(boxCenter - forward * distance, rotation);
        }
    }
}
