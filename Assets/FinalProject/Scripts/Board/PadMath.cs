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
        /// A point on the launch arc from <paramref name="start"/> to <paramref name="end"/>: sideways
        /// (X, Z) a straight line at constant speed, up (Y) a parabola whose top is
        /// <paramref name="arcHeight"/> above the HIGHER of the two ends. So a flight to a raised target
        /// still climbs over it and drops onto it, instead of rising along the line (the first version
        /// put the top above the middle of the straight line, which felt like a ramp when the target
        /// was higher). With t moving at a constant rate this is a ballistic path (constant downward
        /// acceleration). Level ends: the top is at t = 0.5. t is clamped to 0..1.
        /// </summary>
        public static Vector3 ArcPoint(Vector3 start, Vector3 end, float arcHeight, float t)
        {
            t = Mathf.Clamp01(t);
            // y(t) = y0 + b t - k t², with y(1) = y1 and the top = peak. With s = √(peak − y0) and
            // r = √(peak − y1): k = (s + r)², b = 2 s (s + r), and the top is at t = s / (s + r).
            var peak = Mathf.Max(start.y, end.y) + Mathf.Max(0f, arcHeight);
            var s = Mathf.Sqrt(peak - start.y);
            var r = Mathf.Sqrt(peak - end.y);
            var point = Vector3.Lerp(start, end, t);
            point.y = start.y + 2f * s * (s + r) * t - (s + r) * (s + r) * t * t;
            return point;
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
