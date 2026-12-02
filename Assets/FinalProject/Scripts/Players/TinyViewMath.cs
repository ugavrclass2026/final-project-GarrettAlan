using UnityEngine;

namespace FinalProject.Players
{
    /// <summary>
    /// The math behind tiny mode (design §4, Task 6). There is only one board, in the shared anchor
    /// frame. To "shrink" a player, their own headset scales its copy of the anchor up by S and moves
    /// it so the chosen board point lands on the real floor right under their head. The XR rig is
    /// never scaled, so physics, the character controller and the camera's near clip all keep working
    /// at human size. Everything is still sent relative to the anchor, so other headsets see this
    /// player's head S times closer to the board: a tiny figure in the streets.
    /// </summary>
    public static class TinyViewMath
    {
        /// <summary>
        /// World pose for the shared anchor such that, with <c>localScale = scale</c>, the board point
        /// <paramref name="boardPoint"/> (in anchor space) lands at <c>(headWorld.x, floorY, headWorld.z)</c>:
        /// on the floor directly under the player's head. The anchor keeps its rotation, so the city
        /// stays level and the player keeps facing the same way relative to it.
        /// </summary>
        /// <param name="anchorRotation">The anchor's aligned world rotation (kept as is).</param>
        /// <param name="boardPoint">Where on the board the player should stand, in anchor space (street level is y = 0).</param>
        /// <param name="headWorld">The player's head position in world space.</param>
        /// <param name="floorY">World height of the real floor (the XR Origin's floor level).</param>
        /// <param name="scale">The miniature ratio S (TableTopSettings.Scale).</param>
        public static Pose TinyAnchorPose(Quaternion anchorRotation, Vector3 boardPoint, Vector3 headWorld, float floorY, float scale)
        {
            var feet = new Vector3(headWorld.x, floorY, headWorld.z);
            // TransformPoint(p) = position + rotation * (scale * p); solve for position.
            var position = feet - anchorRotation * (boardPoint * scale);
            return new Pose(position, anchorRotation);
        }
    }
}
