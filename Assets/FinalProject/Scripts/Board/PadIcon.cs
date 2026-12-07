using UnityEngine;

namespace FinalProject.Board
{
    /// <summary>
    /// The floating icon over a launch or teleport pad (Task 31, design §5.8): turns about the pad's up
    /// axis to face this headset's camera (so it stays upright), bobs gently, and can be dimmed to gray
    /// while its pad is off. Visual only. The icon is a Quad, whose picture faces its -Z side.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PadIcon : MonoBehaviour
    {
        static readonly int k_BaseColor = Shader.PropertyToID("_BaseColor");

        [Tooltip("How far the icon bobs up and down, in the pad's units (board meters).")]
        [SerializeField] float m_BobAmplitude = 0.001f;
        [Tooltip("Seconds for one bob up and down.")]
        [SerializeField] float m_BobPeriod = 2.4f;
        [Tooltip("Color of the icon while its pad is off.")]
        [SerializeField] Color m_DimmedColor = new Color(0.45f, 0.45f, 0.45f, 1f);

        Vector3 m_BasePosition;
        Renderer m_Renderer;
        MaterialPropertyBlock m_Block;
        Camera m_Camera;

        void Awake()
        {
            m_BasePosition = transform.localPosition;
            m_Renderer = GetComponent<Renderer>();
        }

        void LateUpdate()
        {
            var period = Mathf.Max(0.01f, m_BobPeriod);
            transform.localPosition = m_BasePosition + Vector3.up * (Mathf.Sin(Time.time * 2f * Mathf.PI / period) * m_BobAmplitude);

            if (m_Camera == null)
                m_Camera = Camera.main;
            if (m_Camera == null || transform.parent == null)
                return;
            var up = transform.parent.up;
            var away = Vector3.ProjectOnPlane(transform.position - m_Camera.transform.position, up);
            if (away.sqrMagnitude > 1e-10f)
                transform.rotation = Quaternion.LookRotation(away, up); // -Z (the picture) toward the camera
        }

        /// <summary>Grays the icon out (true) or restores its color (false).</summary>
        public void SetDimmed(bool dimmed)
        {
            if (m_Renderer == null)
                m_Renderer = GetComponent<Renderer>();
            if (m_Renderer == null)
                return;
            if (!dimmed)
            {
                m_Renderer.SetPropertyBlock(null);
                return;
            }
            m_Block ??= new MaterialPropertyBlock();
            m_Block.SetColor(k_BaseColor, m_DimmedColor);
            m_Renderer.SetPropertyBlock(m_Block);
        }
    }
}
