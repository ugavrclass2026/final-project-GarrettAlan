using UnityEngine;

namespace FinalProject.Board
{
    /// <summary>
    /// The 1 cm center disk of a pad (Task 31, design §5.8): its material has the pad's icon color
    /// (green launch, yellow teleport, pink or blue power-up). The pad script turns it gray while the
    /// pad is off (teleport cooldown, power-up taken or no game) or recolors it (power-up kind), with a
    /// MaterialPropertyBlock so the shared material is untouched. Visual only.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PadCenter : MonoBehaviour
    {
        static readonly int k_BaseColor = Shader.PropertyToID("_BaseColor");

        [Tooltip("Center color while its pad is off.")]
        [SerializeField] Color m_OffColor = new Color(0.66f, 0.66f, 0.66f, 1f); // #A8A8A8, the old center gray

        Renderer m_Renderer;
        MaterialPropertyBlock m_Block;

        /// <summary>Gray (true) or the material's own color (false).</summary>
        public void SetOff(bool off)
        {
            if (off)
                SetColor(m_OffColor);
            else if (TryGetRenderer(out var renderer))
                renderer.SetPropertyBlock(null);
        }

        /// <summary>Shows <paramref name="color"/> instead of the material's color.</summary>
        public void SetColor(Color color)
        {
            if (!TryGetRenderer(out var renderer))
                return;
            m_Block ??= new MaterialPropertyBlock();
            m_Block.SetColor(k_BaseColor, color);
            renderer.SetPropertyBlock(m_Block);
        }

        bool TryGetRenderer(out Renderer renderer)
        {
            if (m_Renderer == null)
                m_Renderer = GetComponent<Renderer>();
            renderer = m_Renderer;
            return renderer != null;
        }
    }
}
