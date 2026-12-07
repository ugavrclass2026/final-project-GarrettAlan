using UnityEngine;

namespace FinalProject.Board
{
    /// <summary>
    /// Which parts of the city get a hole near a giant's hand (Task 28, design §5.8): everything in a
    /// tower (its floors with their walls, stairs and slabs, its roof, and the balconies hung on its
    /// floors) and the bridges between towers. Houses (walls and roofs), the ground, sidewalks, plaza
    /// and border stay solid (Garrett, 2026-12-07). <c>BoardBuilder</c> gives the renderers this picks
    /// the cutaway materials.
    /// </summary>
    public static class HandCutawayTargets
    {
        public const string TowerPrefix = "Tower_";
        public const string BridgePrefix = "Bridge_";

        /// <summary>True for an object in a tower or a bridge (it or a parent is named <c>Tower_*</c> or <c>Bridge_*</c>).</summary>
        public static bool IsTarget(Transform t)
        {
            for (var p = t; p != null; p = p.parent)
                if (p.name.StartsWith(TowerPrefix) || p.name.StartsWith(BridgePrefix))
                    return true;
            return false;
        }
    }
}
