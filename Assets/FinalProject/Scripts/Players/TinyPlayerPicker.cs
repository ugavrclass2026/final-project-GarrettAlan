using System.Collections.Generic;
using UnityEngine;

namespace FinalProject.Players
{
    /// <summary>
    /// Which tiny player is under a giant's grab point (Task 14 / Task 24; experience hook, design §5.7).
    /// Pure math in the board (anchor) frame, so it is unit tested (TinyPlayerPickerTests).
    ///
    /// Each tiny player is a standing vertical segment from their feet up to <c>height</c>. The grab
    /// point picks a player when it is within <paramref name="radius"/> of that segment: horizontally
    /// within <paramref name="radius"/> of the feet, and between feet − radius and feet + height + radius.
    /// When several qualify, the one whose segment is closest to the grab point wins.
    /// </summary>
    public static class TinyPlayerPicker
    {
        public static bool TryPick(Vector3 grabPointAnchor,
            IEnumerable<(int userId, Vector3 feetAnchor, float heightAnchor)> tinyPlayers,
            float radius, out int userId)
        {
            userId = -1;
            var best = float.PositiveInfinity;
            if (tinyPlayers == null || radius <= 0f)
                return false;

            foreach (var (id, feet, height) in tinyPlayers)
            {
                var horizontal = new Vector2(grabPointAnchor.x - feet.x, grabPointAnchor.z - feet.z).magnitude;
                if (horizontal > radius)
                    continue;
                var above = grabPointAnchor.y - feet.y;
                if (above < -radius || above > Mathf.Max(0f, height) + radius)
                    continue;

                // Distance to the closest point on the standing segment (feet .. feet + height).
                var vertical = above < 0f ? -above : above > height ? above - height : 0f;
                var distance = horizontal * horizontal + vertical * vertical;
                if (distance < best)
                {
                    best = distance;
                    userId = id;
                }
            }
            return userId >= 0;
        }
    }
}
