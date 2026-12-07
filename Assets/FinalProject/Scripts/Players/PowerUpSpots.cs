using System.Collections.Generic;
using UnityEngine;

namespace FinalProject.Players
{
    /// <summary>
    /// Where power-up tokens appear (Task 30): board-local points (anchor space, meters on the table,
    /// on the surface a hider stands on). The team places them; each game the power on each spot is
    /// random. Lives in Assets/FinalProject/Resources/PowerUpSpots.asset, created empty by the scene
    /// builder and never overwritten by it, so spots survive scene and board rebuilds.
    ///
    /// Placing spots: in the Editor, Play, align (simulated tags), shrink (F7), walk to the spot and press
    /// P to add one under your feet (O removes the nearest within 2 city meters). The asset saves itself.
    /// Or edit the list in the Inspector. Keep the list identical on every build (it's in git).
    /// </summary>
    [CreateAssetMenu(menuName = "Final Project/Power-up Spots", fileName = ResourceName)]
    public sealed class PowerUpSpots : ScriptableObject
    {
        public const string ResourceName = "PowerUpSpots";

        /// <summary>The most spots a board can have (the taken-spots bitmask is one int).</summary>
        public const int MaxSpots = 32;

        [Tooltip("Board-local positions (anchor space, table meters) of the power-up spots, at the walking surface. At most 32.")]
        public List<Vector3> Spots = new List<Vector3>();

        static PowerUpSpots s_Instance;

        /// <summary>The spots asset from Resources, or an empty list (with a warning) if it is missing.</summary>
        public static PowerUpSpots Instance
        {
            get
            {
                if (s_Instance != null)
                    return s_Instance;
                s_Instance = Resources.Load<PowerUpSpots>(ResourceName);
                if (s_Instance == null)
                {
                    Debug.LogWarning($"[PowerUpSpots] No Resources/{ResourceName} asset found; no power-ups. Rebuild the FinalProject scene to create it.");
                    s_Instance = CreateInstance<PowerUpSpots>();
                    s_Instance.hideFlags = HideFlags.DontSave;
                }
                return s_Instance;
            }
        }

        public int Count => Mathf.Min(Spots.Count, MaxSpots);
    }
}
