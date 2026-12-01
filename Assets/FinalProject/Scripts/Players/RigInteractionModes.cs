using System.Collections.Generic;
using UnityEngine;

namespace FinalProject.Players
{
    /// <summary>
    /// Switches parts of the Meta Interaction SDK rig on and off by mode (design §5.4, §5.5).
    ///
    /// Giant mode (MR, the default saved in the rig prefab): no locomotion, because moving the rig
    /// slides every virtual object relative to the real table and breaks co-location. The rig's
    /// Locomotor and its locomotion interactors (controller teleport/turn, hand microgesture
    /// locomotion) are therefore inactive in the prefab and listed here, so tiny mode (Task 7) can
    /// turn them back on with <see cref="SetLocomotionEnabled"/> and off again when growing out.
    ///
    /// Bare hands are touch only in every mode (hand ray, distance grab and poke are inactive in the
    /// prefab); that isn't switched here.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RigInteractionModes : MonoBehaviour
    {
        [Tooltip("The rig's Locomotor and every locomotion interactor group. Inactive in giant mode.")]
        [SerializeField] List<GameObject> m_LocomotionObjects = new List<GameObject>();

        /// <summary>True while the locomotion objects are active.</summary>
        public bool LocomotionEnabled { get; private set; }

        /// <summary>The objects this component switches, for inspection and tests.</summary>
        public IReadOnlyList<GameObject> LocomotionObjects => m_LocomotionObjects;

        void Awake()
        {
            LocomotionEnabled = m_LocomotionObjects.Count > 0 && m_LocomotionObjects.TrueForAll(o => o != null && o.activeSelf);
        }

        /// <summary>Turns the rig's locomotion on (tiny mode) or off (giant mode).</summary>
        public void SetLocomotionEnabled(bool enabled)
        {
            foreach (var target in m_LocomotionObjects)
                if (target != null && target.activeSelf != enabled)
                    target.SetActive(enabled);
            LocomotionEnabled = enabled;
        }

        /// <summary>
        /// Fills <see cref="m_LocomotionObjects"/> from the Interaction SDK rig's standard object names:
        /// "Locomotor" and every object whose name contains "Locomotion" and ends in "InteractorGroup".
        /// Used by the rig setup; run it again from the component's context menu if the rig changes.
        /// </summary>
        [ContextMenu("Find Locomotion Objects")]
        public void FindLocomotionObjects()
        {
            m_LocomotionObjects.Clear();
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                var n = t.name;
                if (n == "Locomotor" || (n.Contains("Locomotion") && n.EndsWith("InteractorGroup")))
                    m_LocomotionObjects.Add(t.gameObject);
            }
        }
    }
}
