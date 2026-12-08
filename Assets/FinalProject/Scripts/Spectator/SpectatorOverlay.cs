using FinalProject.Networking;
using FinalProject.Players;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VelNet;

namespace FinalProject.Spectator
{
    /// <summary>
    /// Text over the spectator screen (Task 35, design §5.11): one status line at the top (time left,
    /// hiders left; see <see cref="SpectatorStatus"/>) and, after a game, its result and stats in the
    /// middle (<see cref="HideAndSeekGame.ResultText"/>). Read from the game's state on this machine, so it
    /// adds no network traffic. A screen-space canvas built at runtime, so it exists only on the spectator.
    /// </summary>
    public sealed class SpectatorOverlay : MonoBehaviour
    {
        [Tooltip("Status line font size (pixels at 1080p; the canvas scales with the window).")]
        [SerializeField] float m_StatusSize = 44f;

        [Tooltip("Result font size (pixels at 1080p).")]
        [SerializeField] float m_ResultSize = 56f;

        TextMeshProUGUI m_Status;
        TextMeshProUGUI m_Result;
        GameObject m_ResultPanel;

        void Awake()
        {
            var canvasObject = new GameObject("Spectator Overlay", typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;

            // Status: a dark band across the top.
            var band = CreatePanel(canvasObject.transform, "Status Band", new Color(0f, 0f, 0f, 0.55f));
            band.anchorMin = new Vector2(0f, 1f);
            band.anchorMax = new Vector2(1f, 1f);
            band.pivot = new Vector2(0.5f, 1f);
            band.sizeDelta = new Vector2(0f, m_StatusSize * 1.8f);
            m_Status = CreateText(band, "Status", m_StatusSize);

            // Result: a box in the middle, shown for the end screen's few seconds.
            var panel = CreatePanel(canvasObject.transform, "Result Panel", new Color(0f, 0f, 0f, 0.7f));
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.sizeDelta = new Vector2(1100f, 560f);
            m_Result = CreateText(panel, "Result", m_ResultSize);
            m_ResultPanel = panel.gameObject;
            m_ResultPanel.SetActive(false);
        }

        void LateUpdate()
        {
            var game = HideAndSeekGame.Instance;
            HideAndSeekGame.CountPlayers(out var hiding, out var giants, out _);
            var running = game != null && game.IsRunning;
            var countdown = running && game.IsCountdown;
            var countdownLeft = running ? game.SeekStartedAtLocal - Time.unscaledTime : 0f;
            var secondsLeft = running ? game.SecondsLeft : -1f;
            var line = SpectatorStatus.Line(NetworkBootstrap.StatusText, VelNetManager.InRoom, running, countdown,
                countdownLeft, secondsLeft, hiding, giants);
            if (m_Status.text != line)
                m_Status.text = line;

            var result = game != null ? game.ResultText : null;
            if (m_ResultPanel.activeSelf != (result != null))
                m_ResultPanel.SetActive(result != null);
            if (result != null && m_Result.text != result)
                m_Result.text = result;
        }

        static RectTransform CreatePanel(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return (RectTransform)go.transform;
        }

        static TextMeshProUGUI CreateText(RectTransform parent, string name, float size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(24f, 8f);
            rect.offsetMax = new Vector2(-24f, -8f);
            var text = go.GetComponent<TextMeshProUGUI>();
            text.fontSize = size;
            text.alignment = TextAlignmentOptions.Center;
            text.color = Color.white;
            text.richText = true;
            text.raycastTarget = false;
            return text;
        }
    }
}
