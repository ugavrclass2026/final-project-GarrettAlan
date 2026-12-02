using System.Collections;
using UnityEngine;

namespace FinalProject.Players
{
    /// <summary>
    /// Fades the view to a color and back (Task 7): hides the moment the city jumps around the player
    /// when shrinking or growing. Draws a quad a few centimeters in front of the camera with the
    /// "FinalProject/Screen Fade" material (no depth test, drawn last), so it covers everything,
    /// passthrough included. The material is an asset made by the scene builder, so the shader is
    /// always in the build.
    /// </summary>
    public sealed class ScreenFader : MonoBehaviour
    {
        static readonly int k_ColorId = Shader.PropertyToID("_Color");

        [Tooltip("The camera to cover (the rig's CenterEyeAnchor). Defaults to the main camera.")]
        [SerializeField] Camera m_Camera;

        [Tooltip("Material using the 'FinalProject/Screen Fade' shader (set by the scene builder).")]
        [SerializeField] Material m_Material;

        [SerializeField] Color m_FadeColor = Color.black;

        /// <summary>Current opacity, 0 (clear) to 1 (fully covered).</summary>
        public float Alpha { get; private set; }

        Material m_Instance;
        GameObject m_Quad;

        void Awake()
        {
            if (m_Camera == null)
                m_Camera = Camera.main;
            if (m_Material == null || m_Camera == null)
            {
                Debug.LogError("[ScreenFader] Needs a camera and the Screen Fade material; fades will be skipped.", this);
                return;
            }

            m_Instance = new Material(m_Material);
            m_Quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            m_Quad.name = "Screen Fade";
            Destroy(m_Quad.GetComponent<Collider>());
            m_Quad.transform.SetParent(m_Camera.transform, false);
            // Just past the near clip plane, and wide enough to fill the whole field of view.
            var distance = Mathf.Max(m_Camera.nearClipPlane * 1.5f, 0.05f);
            m_Quad.transform.localPosition = new Vector3(0f, 0f, distance);
            m_Quad.transform.localScale = Vector3.one * distance * 8f;
            var quadRenderer = m_Quad.GetComponent<MeshRenderer>();
            quadRenderer.sharedMaterial = m_Instance;
            quadRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            quadRenderer.receiveShadows = false;
            SetAlpha(0f);
        }

        void OnDestroy()
        {
            if (m_Instance != null)
                Destroy(m_Instance);
        }

        /// <summary>Sets the opacity at once.</summary>
        public void SetAlpha(float alpha)
        {
            Alpha = Mathf.Clamp01(alpha);
            if (m_Instance == null)
                return;
            var color = m_FadeColor;
            color.a = Alpha;
            m_Instance.SetColor(k_ColorId, color);
            m_Quad.SetActive(Alpha > 0.001f);
        }

        /// <summary>Fades from the current opacity to <paramref name="alpha"/> over <paramref name="seconds"/> (unscaled time).</summary>
        public IEnumerator FadeTo(float alpha, float seconds)
        {
            var from = Alpha;
            if (seconds <= 0f || m_Instance == null)
            {
                SetAlpha(alpha);
                yield break;
            }
            for (var t = 0f; t < 1f; t += Time.unscaledDeltaTime / seconds)
            {
                SetAlpha(Mathf.Lerp(from, alpha, Mathf.SmoothStep(0f, 1f, t)));
                yield return null;
            }
            SetAlpha(alpha);
        }
    }
}
