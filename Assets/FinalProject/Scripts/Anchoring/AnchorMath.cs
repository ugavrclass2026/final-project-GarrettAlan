using UnityEngine;

namespace FinalProject.Anchoring
{
    /// <summary>
    /// Pure math for the shared board frame (design §5.2). Both the AprilTag aligner and the manual
    /// two-point fallback (Task 2) use it, so the two ways of aligning always agree on what the anchor
    /// pose is for a given pair of points.
    /// </summary>
    public static class AnchorMath
    {
        /// <summary>
        /// Anchor pose from two points on the table: position = midpoint, +Y = world up (gravity; XR
        /// tracking space is gravity-aligned on Quest and the table is assumed level), +Z = the
        /// horizontal direction from <paramref name="a"/> to <paramref name="b"/>, then turned by
        /// <paramref name="yawOffsetDegrees"/> about +Y.
        /// </summary>
        /// <param name="separation">Horizontal distance between the points (meters), reported even on failure.</param>
        /// <returns>False when the points are less than <paramref name="minSeparation"/> apart horizontally,
        /// since the yaw would be too noisy (or undefined) to trust.</returns>
        public static bool TryPoseFromTwoPoints(Vector3 a, Vector3 b, float yawOffsetDegrees, float minSeparation,
            out Pose pose, out float separation)
        {
            var up = Vector3.up;
            var horizontal = Vector3.ProjectOnPlane(b - a, up);
            separation = horizontal.magnitude;
            if (separation < minSeparation || separation < 1e-6f)
            {
                pose = Pose.identity;
                return false;
            }

            var rotation = Quaternion.LookRotation(horizontal / separation, up) * Quaternion.Euler(0f, yawOffsetDegrees, 0f);
            pose = new Pose((a + b) * 0.5f, rotation);
            return true;
        }
    }
}
