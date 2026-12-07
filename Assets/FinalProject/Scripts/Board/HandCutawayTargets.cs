using UnityEngine;

namespace FinalProject.Board
{
    /// <summary>
    /// Which parts of the city get a hole near a giant's hand (Task 28, design §5.8): everything in a
    /// tower (its floors with their walls, stairs and slabs, its roof, and the balconies hung on its
    /// floors), the bridges between towers, and the one-floor houses (walls, floor and roof). The
    /// ground, sidewalks, plaza and border stay solid. Houses were out for a while on 7 Dec 2026, while
    /// their roofs were liftable; Garrett put them back once the liftable roofs were removed.
    /// <c>BoardBuilder</c> gives the renderers this picks the cutaway materials.
    /// </summary>
    public static class HandCutawayTargets
    {
        public const string TowerPrefix = "Tower_";
        public const string BridgePrefix = "Bridge_";
        public const string HousePrefix = "House_";

        /// <summary>True for an object in a tower, bridge or house (it or a parent is named <c>Tower_*</c>, <c>Bridge_*</c> or <c>House_*</c>).</summary>
        public static bool IsTarget(Transform t)
        {
            for (var p = t; p != null; p = p.parent)
                if (p.name.StartsWith(TowerPrefix) || p.name.StartsWith(BridgePrefix) || p.name.StartsWith(HousePrefix))
                    return true;
            return false;
        }
    }
}
