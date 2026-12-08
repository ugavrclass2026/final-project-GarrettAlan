using FinalProject.Anchoring;
using UnityEngine;

namespace FinalProject.Players
{
    /// <summary>
    /// Draws another player from their <see cref="TableTopAvatarSync"/> state: a head (with a visor
    /// showing where they look), two mitten hands that close with grip/pinch, and, for tiny players,
    /// a body hanging below the head. Primitives, except that a giant seen by a tiny player is drawn
    /// as a posed faceless mannequin instead (<see cref="MannequinRig"/>, Task 21).
    ///
    /// The visual root is moved under the SharedWorldAnchor and every part is placed at its
    /// anchor-space pose, so it follows this headset's view of the board, including the scaled-up
    /// board in tiny mode (Task 6). Part sizes are multiplied by
    /// <see cref="AvatarState.AvatarScale"/>: a tiny player is drawn 1/S size.
    /// </summary>
    public sealed class TableTopAvatarView : MonoBehaviour
    {
        public const int PaletteSize = 6;

        // Bright, distinct colors so giants can tell players apart and spot tiny ones on the street.
        static readonly Color[] k_Palette =
        {
            new Color(1.00f, 0.45f, 0.10f), // orange
            new Color(0.10f, 0.80f, 1.00f), // cyan
            new Color(1.00f, 0.20f, 0.70f), // magenta
            new Color(1.00f, 0.90f, 0.10f), // yellow
            new Color(0.40f, 1.00f, 0.25f), // lime
            new Color(0.55f, 0.35f, 1.00f), // violet
        };

        /// <summary>A player's color by palette index (ShrinkFigure uses it so the figure matches your avatar).</summary>
        public static Color PaletteColor(int index) => k_Palette[((index % PaletteSize) + PaletteSize) % PaletteSize];

        static readonly string[] k_PaletteNames = { "Orange", "Cyan", "Magenta", "Yellow", "Lime", "Violet" };

        /// <summary>A player's color name by palette index, for the end-of-game results (players have no names).</summary>
        public static string PaletteName(int index) => k_PaletteNames[((index % PaletteSize) + PaletteSize) % PaletteSize];

        static readonly int k_BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int k_ColorId = Shader.PropertyToID("_Color");

        /// <summary>How a tiny player's body center hangs below their head, in human-scale meters (SpectatorHiderMarkers uses it too).</summary>
        public const float BodyCenterBelowHead = 0.875f;

        // Exponential smoothing rate for received poses (1/s); ~50 ms to close most of a gap.
        const float k_SmoothingRate = 20f;

        [SerializeField] TableTopAvatarSync m_Sync;
        [SerializeField] Transform m_Visual;
        [SerializeField] Transform m_Head;
        [SerializeField] Transform m_Body;
        [SerializeField] Transform m_LeftHand;
        [SerializeField] Transform m_RightHand;

        [Tooltip("Faceless mannequin drawn for a giant while this headset's player is tiny (Task 21). Replaces the head sphere and mitten hands.")]
        [SerializeField] MannequinRig m_Mannequin;

        [Tooltip("Renderers tinted with the player's color (the visor is left out so facing stays readable).")]
        [SerializeField] Renderer[] m_TintedRenderers = new Renderer[0];

        [Tooltip("Hand scale multiplier when fully closed (x, y, z). Open is the part's prefab scale.")]
        [SerializeField] Vector3 m_ClosedHandScale = new Vector3(1f, 1.6f, 0.6f);

        Vector3 m_HeadBaseScale, m_BodyBaseScale, m_LeftHandBaseScale, m_RightHandBaseScale;
        Pose m_ShownHead, m_ShownLeft, m_ShownRight;
        float m_ShownLeftGrip, m_ShownRightGrip;
        HandCurls m_ShownLeftCurls, m_ShownRightCurls;
        MaterialPropertyBlock m_Block;
        Color m_AppliedColor = new Color(-1f, -1f, -1f, -1f);

        void Awake()
        {
            if (m_Sync == null)
                m_Sync = GetComponent<TableTopAvatarSync>();
            m_HeadBaseScale = m_Head.localScale;
            m_BodyBaseScale = m_Body.localScale;
            m_LeftHandBaseScale = m_LeftHand.localScale;
            m_RightHandBaseScale = m_RightHand.localScale;
            m_Block = new MaterialPropertyBlock();
            if (m_Mannequin != null)
                m_Mannequin.gameObject.SetActive(false);
            m_Visual.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            // The visual lives under the anchor, not under this object, so it isn't destroyed with it.
            if (m_Visual != null && m_Visual.parent != transform)
                Destroy(m_Visual.gameObject);
        }

        void LateUpdate()
        {
            var anchor = SharedWorldAnchor.Instance;
            var state = m_Sync.State;
            var visible = anchor != null && m_Sync.HasState && !m_Sync.IsLocal && state.IsAligned &&
                          state.Mode != PlayerMode.Transitioning;

            // Hide and seek: hiders are invisible to giants during the countdown (Task 27), so the giant
            // can't watch where they go; optionally (HideHidersFromGiants) for the whole game, so giants see
            // them only through the pings (Task 26).
            var game = HideAndSeekGame.Instance;
            // Invisibility power-up (Task 30): hidden from giants while it lasts.
            // The spectator screen (Task 35) always sees every hider.
            if (visible && !Spectator.SpectatorMode.IsActive && state.Mode == PlayerMode.Tiny && game != null &&
                (game.IsCountdown || (game.IsRunning && TableTopSettings.Instance.HideHidersFromGiants) ||
                 (state.Powers & PowerUpMath.InvisibleFlag) != 0) &&
                (LocalModeController.Instance == null || LocalModeController.Instance.Mode == PlayerMode.Giant))
                visible = false;

            // Reappearing after being hidden (e.g. after a shrink, where the player is now somewhere
            // else entirely) must snap, not glide across the board.
            var reappeared = visible && !m_Visual.gameObject.activeSelf;
            if (m_Visual.gameObject.activeSelf != visible)
                m_Visual.gameObject.SetActive(visible);
            if (!visible)
                return;

            if (m_Visual.parent != anchor.transform)
            {
                m_Visual.SetParent(anchor.transform, false);
                m_Visual.localPosition = Vector3.zero;
                m_Visual.localRotation = Quaternion.identity;
                m_Visual.localScale = Vector3.one;
            }

            // A hider under the giant's hand, close enough to catch, flashes toward white (Task 27).
            ApplyColor(state.ColorIndex, GiantCatcher.IsInReach(m_Sync.UserId));

            var snap = m_Sync.ConsumeSnapRequest() | reappeared; // non-short-circuit: always clear the request
            var t = snap ? 1f : 1f - Mathf.Exp(-k_SmoothingRate * Time.deltaTime);
            m_ShownHead = Lerp(m_ShownHead, state.Head, t);
            m_ShownLeft = Lerp(m_ShownLeft, state.LeftHand, t);
            m_ShownRight = Lerp(m_ShownRight, state.RightHand, t);
            m_ShownLeftGrip = Mathf.Lerp(m_ShownLeftGrip, state.LeftGrip, t);
            m_ShownRightGrip = Mathf.Lerp(m_ShownRightGrip, state.RightGrip, t);
            m_ShownLeftCurls = HandCurls.Lerp(m_ShownLeftCurls, state.LeftCurls, t);
            m_ShownRightCurls = HandCurls.Lerp(m_ShownRightCurls, state.RightCurls, t);

            var size = AvatarState.AvatarScale(state.Mode, TableTopSettings.Instance.Scale);

            // A giant seen from inside the board is a whole faceless mannequin (design §5.4, Task 21).
            // Giants see each other's real bodies in passthrough, so giants never see it. The spectator
            // screen (Task 35) does: floating heads and hands would look strange to the crowd.
            var viewerTiny = Spectator.SpectatorMode.IsActive ||
                             (LocalModeController.Instance != null && LocalModeController.Instance.Mode == PlayerMode.Tiny);
            var showMannequin = m_Mannequin != null && viewerTiny && state.Mode == PlayerMode.Giant;
            if (m_Mannequin != null && m_Mannequin.gameObject.activeSelf != showMannequin)
            {
                m_Mannequin.gameObject.SetActive(showMannequin);
                m_Mannequin.ResetPose();
            }
            if (m_Head.gameObject.activeSelf == showMannequin)
                m_Head.gameObject.SetActive(!showMannequin);
            if (showMannequin)
            {
                if (snap)
                    m_Mannequin.ResetPose();
                m_Mannequin.Apply(m_ShownHead, state.LeftTracked, m_ShownLeft, m_ShownLeftCurls,
                    state.RightTracked, m_ShownRight, m_ShownRightCurls);
                PlaceHand(m_LeftHand, m_ShownLeft, false, 0f, m_LeftHandBaseScale, size);
                PlaceHand(m_RightHand, m_ShownRight, false, 0f, m_RightHandBaseScale, size);
                if (m_Body.gameObject.activeSelf)
                    m_Body.gameObject.SetActive(false);
                return;
            }

            m_Head.SetLocalPositionAndRotation(m_ShownHead.position, m_ShownHead.rotation);
            m_Head.localScale = m_HeadBaseScale * size;

            // Body: tiny players only (a giant's body for tiny viewers is the mannequin above).
            // Upright, facing the head's yaw.
            var showBody = state.Mode == PlayerMode.Tiny;
            if (m_Body.gameObject.activeSelf != showBody)
                m_Body.gameObject.SetActive(showBody);
            if (showBody)
            {
                var forward = Vector3.ProjectOnPlane(m_ShownHead.rotation * Vector3.forward, Vector3.up);
                var yaw = forward.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(forward, Vector3.up) : Quaternion.identity;
                m_Body.SetLocalPositionAndRotation(m_ShownHead.position + Vector3.down * (BodyCenterBelowHead * size), yaw);
                m_Body.localScale = m_BodyBaseScale * size;
            }

            PlaceHand(m_LeftHand, m_ShownLeft, state.LeftTracked, m_ShownLeftGrip, m_LeftHandBaseScale, size);
            PlaceHand(m_RightHand, m_ShownRight, state.RightTracked, m_ShownRightGrip, m_RightHandBaseScale, size);
        }

        void PlaceHand(Transform hand, Pose pose, bool tracked, float grip, Vector3 baseScale, float size)
        {
            if (hand.gameObject.activeSelf != tracked)
                hand.gameObject.SetActive(tracked);
            if (!tracked)
                return;
            hand.SetLocalPositionAndRotation(pose.position, pose.rotation);
            var closed = Vector3.Scale(baseScale, m_ClosedHandScale);
            hand.localScale = Vector3.Lerp(baseScale, closed, grip) * size;
        }

        void ApplyColor(byte colorIndex, bool inReach)
        {
            var color = k_Palette[colorIndex % PaletteSize];
            if (inReach)
                color = Color.Lerp(color, Color.white, 0.45f + 0.45f * Mathf.Sin(Time.unscaledTime * 18f));
            if (color == m_AppliedColor)
                return;
            m_AppliedColor = color;
            foreach (var r in m_TintedRenderers)
            {
                if (r == null)
                    continue;
                r.GetPropertyBlock(m_Block);
                m_Block.SetColor(k_BaseColorId, color);
                m_Block.SetColor(k_ColorId, color);
                r.SetPropertyBlock(m_Block);
            }
        }

        static Pose Lerp(Pose from, Pose to, float t) =>
            new Pose(Vector3.Lerp(from.position, to.position, t), Quaternion.Slerp(from.rotation, to.rotation, t));
    }
}
