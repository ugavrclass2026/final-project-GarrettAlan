using System.Collections.Generic;
using UnityEngine;

namespace FinalProject.Board
{
    /// <summary>
    /// Pure math for the launch, teleport and power-up pads (Task 31, design §5.8), kept apart so it can be tested.
    /// </summary>
    public static class PadMath
    {
        /// <summary>
        /// True when <paramref name="localFeet"/> (the player's feet in the pad's own space, pad center at
        /// the origin, +Y up) is within <paramref name="radius"/> sideways of the center and between
        /// <paramref name="below"/> under and <paramref name="above"/> over it.
        /// </summary>
        public static bool IsInCenter(Vector3 localFeet, float radius, float below, float above)
        {
            if (localFeet.y < -below || localFeet.y > above)
                return false;
            return localFeet.x * localFeet.x + localFeet.z * localFeet.z <= radius * radius;
        }

        /// <summary>
        /// A point on the launch arc: the straight line from <paramref name="start"/> to
        /// <paramref name="end"/> plus a parabola that lifts the middle (t = 0.5) by
        /// <paramref name="arcHeight"/> along +Y. With t moving at a constant rate this is a ballistic
        /// path (constant sideways speed, constant downward acceleration). t is clamped to 0..1.
        /// </summary>
        public static Vector3 ArcPoint(Vector3 start, Vector3 end, float arcHeight, float t)
        {
            t = Mathf.Clamp01(t);
            return Vector3.Lerp(start, end, t) + Vector3.up * (4f * arcHeight * t * (1f - t));
        }

        /// <summary>
        /// Picks an index in 0..count-1 other than <paramref name="self"/>, every other index equally likely,
        /// from <paramref name="random01"/> in [0, 1). Returns -1 when there is no other index.
        /// </summary>
        public static int PickOther(int count, int self, float random01)
        {
            if (count < 2)
                return -1;
            var others = count - 1;
            var pick = Mathf.Clamp(Mathf.FloorToInt(random01 * others), 0, others - 1);
            return pick >= self ? pick + 1 : pick;
        }

        /// <summary>
        /// Hierarchy order of two objects given as their sibling-index paths from the scene root (root's
        /// index first): compares index by index, and a parent comes before its children. Used to number
        /// the power-up pads the same way on every headset.
        /// </summary>
        public static int CompareSiblingPaths(IReadOnlyList<int> a, IReadOnlyList<int> b)
        {
            var n = Mathf.Min(a.Count, b.Count);
            for (var i = 0; i < n; i++)
                if (a[i] != b[i])
                    return a[i].CompareTo(b[i]);
            return a.Count.CompareTo(b.Count);
        }
    }
}
