using System.Text;
using FinalProject.Anchoring;
using FinalProject.Board;
using FinalProject.Networking;
using TMPro;
using UnityEngine;
using VelNet;

namespace FinalProject.Players
{
    /// <summary>
    /// Small status text for the player (Task 7, design §5.5).
    ///
    /// Giants: text floating above the board's center, facing them: the game line (how to start or end
    /// a game, countdown, result), the shrink hint from <see cref="ShrinkFigure.HintText"/> ("Pick up
    /// your controllers to shrink" and so on), how to catch a hider (<see cref="GrabLine"/>) and the players (giants and tiny, or Connecting /
    /// Disconnected). Shown only once aligned, since the board's position is unknown before (the
    /// alignment help covers that time). Until demo day (8 Dec) it sat at the board edge nearest them.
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

        [Tooltip("Gives the shrink hint line. Found at runtime if empty.")]
        [SerializeField] ShrinkFigure m_ShrinkFigure;

        [Header("Layout")]
        [Tooltip("Height of the giant status text above the board's center (meters; towers are up to 0.6 m).")]
        [SerializeField] float m_CenterHeight = 0.75f;
        [Tooltip("Font size of the giant status text (TextMeshPro world units).")]
        [SerializeField] float m_GiantFontSize = 0.14f;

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
            if (m_ShrinkFigure == null)
                m_ShrinkFigure = FindAnyObjectByType<ShrinkFigure>();
            m_GiantLabel = CreateLabel("Giant Status", m_GiantFontSize);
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
            // Game (Press X to start...) first, then how to shrink, then who's playing.
            m_Text.Clear();
            var game = HideAndSeekGame.Instance != null ? HideAndSeekGame.Instance.GiantStatusLine() : null;
            if (!string.IsNullOrEmpty(game))
                m_Text.Append(game).Append('\n');
            var hint = m_ShrinkFigure != null ? m_ShrinkFigure.HintText : null;
            if (!string.IsNullOrEmpty(hint))
                m_Text.Append(hint).Append('\n');
            HideAndSeekGame.CountPlayers(out var tiny, out var giants, out var other);
            var countdown = HideAndSeekGame.Instance != null && HideAndSeekGame.Instance.IsCountdown;
            var grab = GrabLine(tiny, LocalModeController.HoldingControllers(), countdown);
            if (grab != null)
                m_Text.Append(grab).Append('\n');
            m_Text.Append("<color=#AAAAAA>")
                  .Append(PlayersLine(VelNetManager.InRoom, NetworkBootstrap.StatusText, giants, tiny, other))
                  .Append("</color>");
            m_GiantLabel.text = m_Text.ToString();

            // Floating over the board's center (demo day, 8 Dec; before that it sat at the nearest board edge).
            Place(m_GiantLabel.transform, m_Anchor.AnchorToWorld(Vector3.zero) + Vector3.up * m_CenterHeight);
        }

        /// <summary>
        /// How to catch (Task 38): "Grab hiders: squeeze grip when they flash white" with controllers,
        /// "pinch or fist" with bare hands (GiantCatcher's gestures; a hider in reach flashes white). Only
        /// when someone is tiny, and not during the start countdown (nobody can be caught then).
        /// </summary>
        public static string GrabLine(int tiny, bool controllers, bool countdown)
        {
            if (tiny <= 0 || countdown)
                return null;
            return "<color=#8FD3FF>Grab hiders: " + (controllers ? "squeeze <b>grip</b>" : "<b>pinch</b> or make a <b>fist</b>") +
                   " when they flash white</color>";
        }

        /// <summary>
        /// The giant status text's player line: "2 giants, 1 tiny" in the room (players still aligning or
        /// shrinking added as "1 joining"), else the connection state (Connecting / Disconnected).
        /// </summary>
        public static string PlayersLine(bool inRoom, string connection, int giants, int tiny, int other)
        {
            if (!inRoom)
                return connection;
            var line = $"{giants} giant{(giants == 1 ? "" : "s")}, {tiny} tiny";
            return other > 0 ? $"{line}, {other} joining" : line;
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
