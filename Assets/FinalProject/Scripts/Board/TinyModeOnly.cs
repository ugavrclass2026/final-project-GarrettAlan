using FinalProject.Anchoring;
using FinalProject.Players;
using UnityEngine;

namespace FinalProject.Board
{
    /// <summary>
    /// Draws the renderers under this object only while this headset's player is tiny (and the board
    /// is aligned). Used for the table under the city (Task 34): giants see the real table through
    /// passthrough, so a virtual one would sit on top of it, but tiny players have passthrough off and
    /// would otherwise see the city floating in the dark.
    ///
    /// Only this headset's view: nothing is networked. <see cref="BoardVisibility"/> leaves renderers
    /// under a TinyModeOnly alone, so the two never fight. Colliders are not touched (put none here).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TinyModeOnly : MonoBehaviour
    {
        Renderer[] m_Renderers;
        bool m_HasState;
        bool m_Shown;

        void Awake() => m_Renderers = GetComponentsInChildren<Renderer>(true);

        void LateUpdate()
        {
            var anchor = SharedWorldAnchor.Instance;
            var player = LocalModeController.Instance;
            // The spectator screen (Task 35) shows it too, so the city doesn't float in the dark.
            var show = anchor != null && anchor.IsAligned &&
                       (Spectator.SpectatorMode.IsActive || (player != null && player.Mode == PlayerMode.Tiny));
            if (m_HasState && show == m_Shown)
                return;
            m_HasState = true;
            m_Shown = show;
            foreach (var r in m_Renderers)
                if (r != null) r.enabled = show;
        }
    }
}
