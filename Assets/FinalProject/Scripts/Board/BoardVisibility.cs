using FinalProject.Anchoring;
using UnityEngine;

namespace FinalProject.Board
{
    /// <summary>
    /// Hides the board until this headset is aligned to the tags. Before alignment the shared
    /// anchor sits at the world origin (on the floor at the player's feet), so drawing the city
    /// there would be confusing and would block the view while looking for the tags.
    ///
    /// Renderers and colliders are toggled instead of deactivating GameObjects, so components on
    /// the board (roofs, later their network sync) keep running and keep their state.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BoardVisibility : MonoBehaviour
    {
        [Tooltip("Optional. Uses SharedWorldAnchor.Instance if left empty.")]
        [SerializeField] SharedWorldAnchor m_Anchor;

        Renderer[] m_Renderers;
        Collider[] m_Colliders;
        bool m_HasState;
        bool m_Shown;

        void Awake()
        {
            // Renderers under a TinyModeOnly (the table, Task 34) show and hide themselves.
            m_Renderers = System.Array.FindAll(GetComponentsInChildren<Renderer>(true),
                r => r.GetComponentInParent<TinyModeOnly>(true) == null);
            m_Colliders = GetComponentsInChildren<Collider>(true);
        }

        void LateUpdate()
        {
            var anchor = m_Anchor != null ? m_Anchor : SharedWorldAnchor.Instance;
            var show = anchor != null && anchor.IsAligned;
            if (m_HasState && show == m_Shown)
                return;
            m_HasState = true;
            m_Shown = show;
            foreach (var r in m_Renderers)
                if (r != null) r.enabled = show;
            foreach (var c in m_Colliders)
                if (c != null) c.enabled = show;
        }
    }
}
