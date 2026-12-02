using System.Text;
using FinalProject.Anchoring;
using FinalProject.Networking;
using TMPro;
using UnityEngine;

namespace FinalProject.Players
{
    /// <summary>
    /// Small status text for the player (Task 7, design §5.5).
    ///
    /// Giants: a line floating above the board edge nearest them (above the shrink figure's label):
    /// connection and player count from <see cref="NetworkBootstrap.StatusText"/>. Shown only once
    /// aligned, since the board's position is unknown before (the alignment help covers that time).
    ///
    /// Tiny players: a label above the left controller, "Hold B to grow", with a bar that fills while B is
    /// held, so the way out is always in view (the design's rule: a tiny player can always get out).
    /// </summary>
    public sealed class StatusHud : MonoBehaviour
    {
        [SerializeField] SharedWorldAnchor m_Anchor;
        [SerializeField] LocalModeController m_ModeController;
        [Tooltip("Head used to face the text and pick the nearest board edge. Defaults to the main camera.")]
        [SerializeField] Transform m_Head;
        [Tooltip("The rig's LeftHandAnchor (the left controller while one is held). Found at runtime if empty.")]
        [SerializeField] Transform m_LeftHand;

        [Header("Layout")]
        [Tooltip("Half the board's width (anchor space, meters on the table).")]
        [SerializeField] float m_BoardHalfSize = 0.3f;
        [SerializeField] float m_EdgeMargin = 0.04f;
        [Tooltip("Height of the giant status line above the table (meters).")]
        [SerializeField] float m_GiantHeight = 0.16f;

        TextMeshPro m_GiantLabel;
        TextMeshPro m_TinyLabel;
        readonly StringBuilder m_Text = new StringBuilder();

        void Awake()
        {
            if (m_Anchor == null)
                m_Anchor = FindAnyObjectByType<SharedWorldAnchor>();
            if (m_ModeController == null)
                m_ModeController = FindAnyObjectByType<LocalModeController>();
            if (m_LeftHand == null)
            {
                var rig = FindAnyObjectByType<OVRCameraRig>();
                if (rig != null)
                    m_LeftHand = rig.leftHandAnchor;
            }
            m_GiantLabel = CreateLabel("Giant Status", 0.1f);
            m_TinyLabel = CreateLabel("Tiny Status", 0.12f);
        }

        void Start()
        {
            if (m_Head == null && Camera.main != null)
                m_Head = Camera.main.transform;
        }

        TextMeshPro CreateLabel(string name, float fontSize)
        {
            var labelObject = new GameObject(name);
            labelObject.transform.SetParent(transform, false);
            var label = labelObject.AddComponent<TextMeshPro>();
            label.fontSize = fontSize;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.rectTransform.sizeDelta = new Vector2(0.5f, 0.1f);
            label.color = Color.white;
            labelObject.SetActive(false);
            return label;
        }

        void LateUpdate()
        {
            var mode = m_ModeController != null ? m_ModeController.Mode : PlayerMode.Giant;
            var aligned = m_Anchor != null && m_Anchor.IsAligned;

            var showGiant = mode == PlayerMode.Giant && aligned && m_Head != null;
            SetActive(m_GiantLabel, showGiant);
            if (showGiant)
                UpdateGiant();

            var showTiny = mode == PlayerMode.Tiny && m_LeftHand != null && m_Head != null;
            SetActive(m_TinyLabel, showTiny);
            if (showTiny)
                UpdateTiny();
        }

        void UpdateGiant()
        {
            m_GiantLabel.text = $"<color=#AAAAAA>{NetworkBootstrap.StatusText}</color>";

            // Same nearest-edge rule as the shrink figure, so the two read as one sign.
            var head = m_Anchor.WorldToAnchor(m_Head.position);
            var edge = m_BoardHalfSize + m_EdgeMargin;
            Vector3 local;
            if (Mathf.Abs(head.x) > Mathf.Abs(head.z))
                local = new Vector3(Mathf.Sign(head.x) * edge, 0f, Mathf.Clamp(head.z, -m_BoardHalfSize, m_BoardHalfSize));
            else
                local = new Vector3(Mathf.Clamp(head.x, -m_BoardHalfSize, m_BoardHalfSize), 0f, Mathf.Sign(head.z) * edge);
            var position = m_Anchor.AnchorToWorld(local) + Vector3.up * m_GiantHeight;
            Place(m_GiantLabel.transform, position);
        }

        void UpdateTiny()
        {
            m_Text.Clear();
            m_Text.Append("Hold <b>B</b> to grow");
            var progress = m_ModeController.GrowHoldProgress;
            if (progress > 0f)
            {
                const int cells = 10;
                var filled = Mathf.Clamp(Mathf.RoundToInt(progress * cells), 0, cells);
                m_Text.Append("\n<color=#33FF59>").Append('|', filled * 2).Append("</color><color=#555555>")
                      .Append('|', (cells - filled) * 2).Append("</color>");
            }
            m_TinyLabel.text = m_Text.ToString();
            Place(m_TinyLabel.transform, m_LeftHand.position + Vector3.up * 0.1f);
        }

        void Place(Transform label, Vector3 position)
        {
            label.position = position;
            var away = position - m_Head.position;
            away.y = 0f;
            if (away.sqrMagnitude > 1e-6f)
                label.rotation = Quaternion.LookRotation(away, Vector3.up); // TMP reads facing away from the viewer
        }

        static void SetActive(TextMeshPro label, bool active)
        {
            if (label.gameObject.activeSelf != active)
                label.gameObject.SetActive(active);
        }
    }
}
