using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FinalProject.Players
{
    /// <summary>
    /// The hider briefing (Task 38, design §5.7): a panel in front of a tiny player while no game is on,
    /// so hiders learn the rules while they wait for the giant to start. It shows what each power-up and
    /// pad does, how long a game runs, how many players are in the room (live) and when pings come. It
    /// fades out as soon as a game starts (the countdown banner takes over) and comes back after the
    /// end screen. Values come from <see cref="TableTopSettings"/>, so the panel can't drift from the
    /// game. Local only: nothing is networked.
    ///
    /// Built at runtime as a world-space uGUI canvas (no prefab to keep in sync). It floats
    /// <see cref="m_Distance"/> ahead, a little below eye level, and follows the head lazily: it stays
    /// put until the player looks more than <see cref="m_FollowAngle"/> away, so they can look past it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HiderBriefing : MonoBehaviour
    {
        const float k_PixelsWide = 1200f;
        const float k_PixelsHigh = 780f;
        const float k_Pad = 44f;

        static readonly Color k_Ground = Hex(0x0B0F1A, 0.94f);
        static readonly Color k_Card = Hex(0x131A2B);
        static readonly Color k_Text = Hex(0xE8ECF4);
        static readonly Color k_Body = Hex(0xD3D9E6);
        static readonly Color k_Muted = Hex(0xB7C0D3);
        static readonly Color k_Pink = Hex(0xED4799);
        static readonly Color k_Blue = Hex(0x3B82F5);
        static readonly Color k_Green = Hex(0x3CF06E);
        static readonly Color k_Yellow = Hex(0xFFD23C);
        static readonly Color k_Ping = Hex(0xFF8A5B);

        [Header("Icons (set by the scene builder)")]
        [SerializeField] Texture2D m_InvisibilityIcon;
        [SerializeField] Texture2D m_ImmunityIcon;
        [SerializeField] Texture2D m_LaunchIcon;
        [SerializeField] Texture2D m_TeleportIcon;

        [Header("Placement (meters)")]
        [SerializeField] float m_Distance = 1.1f;
        [SerializeField] float m_Width = 0.85f;
        [Tooltip("How far below eye level the panel's center sits.")]
        [SerializeField] float m_Drop = 0.12f;
        [Tooltip("The panel follows only when the player looks more than this many degrees away from it.")]
        [SerializeField] float m_FollowAngle = 30f;
        [SerializeField] float m_FadeSeconds = 0.25f;

        Canvas m_Canvas;
        CanvasGroup m_Group;
        Transform m_Head;
        TextMeshProUGUI m_Players;
        bool m_Following;
        int m_ShownPlayers = -1, m_ShownGiants = -1, m_ShownHiders = -1;

        void OnDestroy()
        {
            if (m_Canvas != null)
                Destroy(m_Canvas.gameObject);
        }

        void LateUpdate()
        {
            if (m_Head == null && Camera.main != null)
                m_Head = Camera.main.transform;
            if (m_Head == null)
                return;
            if (m_Canvas == null)
                Build();

            var show = ShouldShow();
            var wasHidden = m_Group.alpha <= 0f;
            var step = Time.unscaledDeltaTime / Mathf.Max(0.01f, m_FadeSeconds);
            m_Group.alpha = Mathf.MoveTowards(m_Group.alpha, show ? 1f : 0f, step);
            var visible = m_Group.alpha > 0f;
            if (m_Canvas.gameObject.activeSelf != visible)
                m_Canvas.gameObject.SetActive(visible);
            if (!visible)
                return;

            Place(wasHidden); // appear straight ahead, then follow lazily
            UpdatePlayers();
        }

        static bool ShouldShow()
        {
            if (Spectator.SpectatorMode.IsActive)
                return false;
            var mode = LocalModeController.Instance;
            if (mode == null || mode.Mode != PlayerMode.Tiny)
                return false;
            var game = HideAndSeekGame.Instance;
            return game == null || (!game.IsRunning && game.ResultText == null);
        }

        void Place(bool snap)
        {
            var forward = Flat(m_Head.forward, m_Head.up);
            var panel = m_Canvas.transform;
            Vector3 direction;
            if (snap)
            {
                direction = forward;
                m_Following = false;
            }
            else
            {
                direction = Flat(panel.position - m_Head.position, forward);
                var angle = Vector3.Angle(direction, forward);
                if (angle > m_FollowAngle)
                    m_Following = true;
                if (m_Following)
                {
                    direction = Vector3.Slerp(direction, forward, 1f - Mathf.Exp(-4f * Time.unscaledDeltaTime)).normalized;
                    if (angle < 2f)
                        m_Following = false;
                }
            }

            var target = m_Head.position + direction * m_Distance + Vector3.down * m_Drop;
            panel.position = snap ? target : Vector3.Lerp(panel.position, target, 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime));
            panel.rotation = Quaternion.LookRotation(direction, Vector3.up); // uGUI reads facing away from the viewer
        }

        static Vector3 Flat(Vector3 v, Vector3 fallback)
        {
            v = Vector3.ProjectOnPlane(v, Vector3.up);
            if (v.sqrMagnitude < 1e-4f)
                v = Vector3.ProjectOnPlane(fallback, Vector3.up); // looking straight down
            if (v.sqrMagnitude < 1e-6f)
                v = Vector3.forward;
            return v.normalized;
        }

        void UpdatePlayers()
        {
            HideAndSeekGame.CountPlayers(out var hiders, out var giants, out var moving);
            var players = hiders + giants + moving;
            if (players == m_ShownPlayers && giants == m_ShownGiants && hiders == m_ShownHiders)
                return;
            m_ShownPlayers = players;
            m_ShownGiants = giants;
            m_ShownHiders = hiders;
            m_Players.text = $"<size=38><b>{players}</b></size>  · {giants} {(giants == 1 ? "giant" : "giants")} · {hiders} {(hiders == 1 ? "hider" : "hiders")}";
        }

        // ---------------------------------------------------------------- building the panel

        void Build()
        {
            var settings = TableTopSettings.Instance;
            var duration = Mathf.Max(0f, settings.GameDurationSeconds);
            var countdown = Mathf.Max(0f, settings.GameCountdownSeconds);
            var power = Mathf.RoundToInt(settings.PowerUpSeconds);
            var respawn = Mathf.RoundToInt(settings.PowerUpRespawnSeconds);
            var interval = settings.HiderPingSeconds;
            var window = settings.HiderPingWindowSeconds;

            // A root object: placed in world meters every frame, so no parent's scale can get in the way.
            var root = new GameObject("Hider Briefing", typeof(RectTransform));
            root.layer = 2; // Ignore Raycast: never in the way of shrinking or grabbing
            m_Canvas = root.AddComponent<Canvas>();
            m_Canvas.renderMode = RenderMode.WorldSpace;
            m_Group = root.AddComponent<CanvasGroup>();
            m_Group.alpha = 0f;
            m_Group.interactable = false;
            m_Group.blocksRaycasts = false;
            var rect = (RectTransform)root.transform;
            rect.sizeDelta = new Vector2(k_PixelsWide, k_PixelsHigh);
            rect.localScale = Vector3.one * (m_Width / k_PixelsWide);

            Box(rect, "Background", 0f, 0f, k_PixelsWide, k_PixelsHigh, k_Ground);

            // Header: who you are, round length, players in the room.
            Label(rect, "Role", k_Pad, 40f, 600f, 28f, "YOU ARE A HIDER", 20f, k_Muted, FontStyles.Bold, TextAlignmentOptions.TopLeft)
                .characterSpacing = 8f;
            Label(rect, "Title", k_Pad, 70f, 620f, 60f, "Hide. Don't get grabbed.", 46f, k_Text, FontStyles.Bold, TextAlignmentOptions.TopLeft);

            const float chipY = 44f, chipH = 92f;
            var playersX = k_PixelsWide - k_Pad - 310f;
            var roundX = playersX - 14f - 150f;
            Box(rect, "Round Chip", roundX, chipY, 150f, chipH, k_Card);
            Label(rect, "Round Label", roundX + 18f, chipY + 12f, 120f, 24f, "Round", 18f, k_Muted, FontStyles.Normal, TextAlignmentOptions.TopLeft);
            Label(rect, "Round Value", roundX + 18f, chipY + 36f, 120f, 46f, duration > 0f ? HideAndSeekGame.Clock(duration) : "No limit",
                38f, k_Text, FontStyles.Bold, TextAlignmentOptions.TopLeft);
            Box(rect, "Players Chip", playersX, chipY, 310f, chipH, k_Card);
            Label(rect, "Players Label", playersX + 18f, chipY + 12f, 280f, 24f, "Players in the room", 18f, k_Muted, FontStyles.Normal, TextAlignmentOptions.TopLeft);
            m_Players = Label(rect, "Players Value", playersX + 18f, chipY + 36f, 280f, 46f, string.Empty, 22f, k_Body, FontStyles.Normal, TextAlignmentOptions.TopLeft);

            // Four cards: the two power-ups and the two pads.
            const float cardY = 160f, cardH = 300f, gap = 20f;
            var cardW = (k_PixelsWide - 2f * k_Pad - 3f * gap) / 4f;
            Card(rect, 0, k_Pad, cardY, cardW, cardH, m_InvisibilityIcon, Color.white, k_Pink, "Invisibility", $"{power} s",
                "The giant can't see you, and pings skip you.");
            Card(rect, 1, k_Pad + (cardW + gap), cardY, cardW, cardH, m_ImmunityIcon, Color.white, k_Blue, "Immunity", $"{power} s",
                "The giant's grab can't catch you.");
            Card(rect, 2, k_Pad + 2f * (cardW + gap), cardY, cardW, cardH, m_LaunchIcon, k_Green, k_Green, "Bounce pad", "Green",
                "Flies you in a high arc to its landing spot.");
            Card(rect, 3, k_Pad + 3f * (cardW + gap), cardY, cardW, cardH, m_TeleportIcon, k_Yellow, k_Yellow, "Teleport pad", "Yellow",
                "Warps you to another yellow pad, picked at random.");

            Label(rect, "Crystals", k_Pad, 476f, k_PixelsWide - 2f * k_Pad, 52f,
                $"Crystals float around the city: touch one to take it. Each spot gives a random power and grows back {respawn} s later.",
                20f, k_Muted, FontStyles.Normal, TextAlignmentOptions.TopLeft);

            // Pings: when the giant gets to see where you are.
            const float pingY = 536f, pingH = 160f;
            Box(rect, "Pings Box", k_Pad, pingY, k_PixelsWide - 2f * k_Pad, pingH, k_Card);
            Label(rect, "Pings Title", k_Pad + 22f, pingY + 16f, 200f, 36f, "Pings", 28f, k_Text, FontStyles.Bold, TextAlignmentOptions.TopLeft);
            var quietStart = PingSchedule.HasQuietStart(duration, window) && interval > 0f;
            var pingsText = interval <= 0f ? "No pings this game: only your hiding spot protects you."
                : quietStart
                    ? $"Quiet until <color=#FF8A5B><b>{HideAndSeekGame.Clock(window)}</b></color> left, then the giant sees where you are every {interval:0} s. A blip warns you 2 s before."
                    : $"The giant sees where you are every {interval:0} s. A blip warns you 2 s before.";
            Label(rect, "Pings Text", k_Pad + 22f, pingY + 56f, k_PixelsWide - 2f * k_Pad - 44f, 30f, pingsText, 20f, k_Body, FontStyles.Normal, TextAlignmentOptions.TopLeft);
            if (duration > 0f && interval > 0f)
                Timeline(rect, k_Pad + 22f, pingY + 112f, k_PixelsWide - 2f * k_Pad - 44f, duration, window, interval);

            // Footer: how to win, and what starts the game.
            Label(rect, "Rules", k_Pad, 716f, 520f, 30f,
                duration > 0f ? $"<b>Grabbed</b> = you're out.  <b>Last {HideAndSeekGame.Clock(duration)}</b> = hiders win."
                              : "<b>Grabbed</b> = you're out.",
                20f, k_Body, FontStyles.Normal, TextAlignmentOptions.TopLeft);
            Label(rect, "Start", k_PixelsWide - k_Pad - 560f, 716f, 560f, 30f,
                $"Waiting for the giant to hold <b>X</b>, then {countdown:0} s to hide.",
                20f, k_Muted, FontStyles.Normal, TextAlignmentOptions.TopRight);

            root.SetActive(false);
        }

        void Card(RectTransform parent, int index, float x, float y, float w, float h, Texture2D icon, Color iconTint, Color accent,
            string title, string tag, string body)
        {
            Box(parent, $"Card {index}", x, y, w, h, k_Card);
            Box(parent, $"Card {index} Accent", x, y, w, 6f, accent);
            if (icon != null)
                Picture(parent, $"Card {index} Icon", x + (w - 120f) * 0.5f, y + 22f, 120f, 120f, icon, iconTint);
            Label(parent, $"Card {index} Title", x + 20f, y + 156f, w - 90f, 36f, title, 24f, Color.Lerp(accent, Color.white, 0.25f),
                FontStyles.Bold, TextAlignmentOptions.TopLeft);
            Label(parent, $"Card {index} Tag", x + w - 84f, y + 159f, 64f, 30f, tag, 20f, Color.Lerp(accent, Color.white, 0.5f),
                FontStyles.Bold, TextAlignmentOptions.TopRight);
            Label(parent, $"Card {index} Body", x + 20f, y + 198f, w - 40f, 96f, body, 21f, k_Body, FontStyles.Normal, TextAlignmentOptions.TopLeft);
        }

        /// <summary>A bar from the full time to 0:00: quiet part, then a dot for each ping with its time left.</summary>
        void Timeline(RectTransform parent, float x, float y, float w, float duration, float window, float interval)
        {
            var first = PingSchedule.FirstPingAt(duration, window, interval);
            var total = Mathf.Min(PingSchedule.TotalPings(duration, window, interval), 12); // no more labels than fit
            var quiet = Mathf.Clamp01(first / duration);
            Box(parent, "Timeline Quiet", x, y + 6f, w * quiet, 10f, Hex(0x26304A));
            Box(parent, "Timeline Pings", x + w * quiet, y + 6f, w * (1f - quiet), 10f, new Color(k_Ping.r, k_Ping.g, k_Ping.b, 0.35f));
            if (quiet > 0.3f)
                Label(parent, "Timeline Quiet Label", x, y - 22f, w * quiet, 22f, "No pings: hide anywhere", 16f, k_Muted,
                    FontStyles.Normal, TextAlignmentOptions.Center);
            Label(parent, "Timeline Start", x, y + 24f, 80f, 22f, HideAndSeekGame.Clock(duration), 16f, k_Muted, FontStyles.Normal, TextAlignmentOptions.TopLeft);
            Label(parent, "Timeline End", x + w - 80f, y + 24f, 80f, 22f, "0:00", 16f, k_Muted, FontStyles.Normal, TextAlignmentOptions.TopRight);
            for (var i = 0; i < total; i++)
            {
                var at = first + i * interval;
                var px = x + w * Mathf.Clamp01(at / duration);
                Box(parent, $"Ping {i}", px - 11f, y, 22f, 22f, k_Ping);
                Label(parent, $"Ping {i} Label", px - 40f, y + 24f, 80f, 22f, HideAndSeekGame.Clock(duration - at), 16f, k_Ping,
                    FontStyles.Bold, TextAlignmentOptions.Top);
            }
        }

        // ---------------------------------------------------------------- uGUI helpers (top-left origin, pixels)

        static RectTransform Element(RectTransform parent, string name, float x, float y, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(w, h);
            return rect;
        }

        static void Box(RectTransform parent, string name, float x, float y, float w, float h, Color color)
        {
            var image = Element(parent, name, x, y, w, h).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
        }

        static void Picture(RectTransform parent, string name, float x, float y, float w, float h, Texture2D texture, Color tint)
        {
            var image = Element(parent, name, x, y, w, h).gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.color = tint;
            image.raycastTarget = false;
        }

        static TextMeshProUGUI Label(RectTransform parent, string name, float x, float y, float w, float h, string text, float size,
            Color color, FontStyles style, TextAlignmentOptions alignment)
        {
            var label = Element(parent, name, x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
            label.text = text;
            label.fontSize = size;
            label.color = color;
            label.fontStyle = style;
            label.alignment = alignment;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Overflow;
            label.raycastTarget = false;
            return label;
        }

        static Color Hex(int rgb, float alpha = 1f) =>
            new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, alpha);
    }
}
