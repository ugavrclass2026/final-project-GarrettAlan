using UnityEngine;

namespace FinalProject.Players
{
    /// <summary>
    /// Pure math for posing the giant mannequin (Task 21): two-bone arm IK and where the hips stand.
    /// </summary>
    public static class MannequinMath
    {
        /// <summary>
        /// Two-bone IK. Returns the elbow position for an arm from <paramref name="shoulder"/> with
        /// bone lengths <paramref name="upper"/> and <paramref name="lower"/> reaching for
        /// <paramref name="target"/>, bending toward <paramref name="pole"/> (a direction, e.g. down
        /// and back). <paramref name="wrist"/> is where the hand actually ends up: the target when it
        /// is in reach, otherwise the nearest point the arm can reach on the line toward it.
        /// </summary>
        public static Vector3 SolveElbow(Vector3 shoulder, Vector3 target, float upper, float lower, Vector3 pole,
            out Vector3 wrist)
        {
            var toTarget = target - shoulder;
            var distance = toTarget.magnitude;
            var direction = distance > 1e-6f ? toTarget / distance : FallbackDirection(pole);

            // Keep the triangle valid: never fully straight (no flip at full stretch), never folded flat.
            var reach = Mathf.Clamp(distance, Mathf.Abs(upper - lower) + 1e-4f, (upper + lower) * 0.9999f);
            wrist = shoulder + direction * reach;

            // Law of cosines: how far along the shoulder-wrist line the elbow sits, and how far off it.
            var along = (upper * upper - lower * lower + reach * reach) / (2f * reach);
            var off = Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));

            var bend = Vector3.ProjectOnPlane(pole, direction);
            if (bend.sqrMagnitude < 1e-8f)
                bend = Vector3.ProjectOnPlane(Vector3.down, direction);
            if (bend.sqrMagnitude < 1e-8f)
                bend = Vector3.ProjectOnPlane(Vector3.forward, direction);
            bend.Normalize();

            return shoulder + direction * along + bend * off;
        }

        /// <summary>
        /// Pushes a horizontal point (x, z) that lies inside the rectangle |x| &lt; <paramref name="half"/>.x,
        /// |z| &lt; <paramref name="half"/>.y out to its nearest edge; points outside are returned
        /// unchanged. Keeps the mannequin's hips off the table so a leaning giant's legs never poke up
        /// through the board.
        /// </summary>
        public static Vector2 KeepOutsideRect(Vector2 point, Vector2 half)
        {
            var insideX = half.x - Mathf.Abs(point.x);
            var insideY = half.y - Mathf.Abs(point.y);
            if (insideX <= 0f || insideY <= 0f)
                return point;
            if (insideX < insideY)
                return new Vector2((point.x < 0f ? -1f : 1f) * half.x, point.y);
            return new Vector2(point.x, (point.y < 0f ? -1f : 1f) * half.y);
        }

        /// <summary>
        /// Moves <paramref name="current"/> only as far as needed to stay within
        /// <paramref name="maxDistance"/> of <paramref name="goal"/> (the hips stay put while the giant
        /// leans, and are dragged along when they lean or walk further).
        /// </summary>
        public static Vector2 FollowWithin(Vector2 current, Vector2 goal, float maxDistance)
        {
            var offset = goal - current;
            var distance = offset.magnitude;
            if (distance <= maxDistance)
                return current;
            return current + offset * (1f - maxDistance / distance);
        }

        static Vector3 FallbackDirection(Vector3 pole)
        {
            var d = Vector3.Cross(pole, Vector3.right);
            return d.sqrMagnitude > 1e-8f ? d.normalized : Vector3.forward;
        }
    }
}
