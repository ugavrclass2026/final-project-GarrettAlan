using System.Text;
using FinalProject.Anchoring;
using FinalProject.Board;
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
        [Tooltip("How far outside the board's edge the giant status line sits (the board's size is BoardDimensions).")]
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
            var game = HideAndSeekGame.Instance != null ? HideAndSeekGame.Instance.GiantStatusLine() : null;
            if (!string.IsNullOrEmpty(game))
                m_GiantLabel.text = game + "\n" + m_GiantLabel.text; // game first, connection below it

            // Same nearest-edge rule as the shrink figure, so the two read as one sign.
            var local = BoardDimensions.NearestEdgePoint(m_Anchor.WorldToAnchor(m_Head.position), m_EdgeMargin);
            var position = m_Anchor.AnchorToWorld(local) + Vector3.up * m_GiantHeight;
            Place(m_GiantLabel.transform, position);
        }

        void UpdateTiny()
        {
            m_Text.Clear();
            var game = HideAndSeekGame.Instance != null ? HideAndSeekGame.Instance.TinyStatusLine() : null;
            if (!string.IsNullOrEmpty(game))
                m_Text.Append(game).Append('\n');
            var powers = PowerUps.Instance != null ? PowerUps.Instance.TinyStatusLine() : null; // Task 30
            if (!string.IsNullOrEmpty(powers))
                m_Text.Append(powers).Append('\n');
            if (m_ModeController.GrowLocked)
                m_Text.Append("<size=70%><color=#AAAAAA>Feeling unwell? Hold <b>B</b> ")
                      .Append(Mathf.RoundToInt(m_ModeController.GrowHoldSeconds)).Append(" s to leave</color></size>");
            else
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
