using UnityEngine;

namespace FinalProject.Board
{
    /// <summary>
    /// Which parts of the city get a hole near a giant's hand (Task 28, design §5.8): everything in a
    /// tower (its floors with their walls, stairs and slabs, its roof, and the balconies hung on its
    /// floors) and the houses' roofs. Houses' walls, bridges, the ground, sidewalks, plaza and border
    /// stay solid. <c>BoardBuilder</c> gives the renderers this picks the cutaway materials.
    /// </summary>
    public static class HandCutawayTargets
    {
        public const string TowerPrefix = "Tower_";
        public const string HousePrefix = "House_";
        public const string RoofSuffix = "_Roof";

        /// <summary>True for an object in a tower (it or a parent is named <c>Tower_*</c>) or a house roof (<c>House_*_Roof</c>).</summary>
        public static bool IsTarget(Transform t)
        {
            if (t == null)
                return false;
            if (t.name.StartsWith(HousePrefix) && t.name.EndsWith(RoofSuffix))
                return true;
            for (var p = t; p != null; p = p.parent)
                if (p.name.StartsWith(TowerPrefix))
                    return true;
            return false;
        }
    }
}
