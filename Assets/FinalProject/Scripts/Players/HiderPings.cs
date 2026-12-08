using System.Collections;
using System.Collections.Generic;
using FinalProject.Anchoring;
using UnityEngine;

namespace FinalProject.Players
{
    /// <summary>
    /// "Last seen" pings during a hide-and-seek game (Task 26, design §5.7). When a ping goes out, giants
    /// see a marker (a tall thin beam over a ring, in the hider's color) where each hider was at that
    /// moment; it stays until the next ping. When pings go out is <see cref="PingSchedule"/>'s job (Task 38):
    /// none until the last <see cref="TableTopSettings.HiderPingWindowSeconds"/> of the game, then every
    /// <see cref="TableTopSettings.HiderPingSeconds"/> (0:30, 0:20 and 0:10 left with the demo settings). Hiders see a countdown to the next ping on their wrist and feel a light buzz when
    /// a ping goes out, so they know when moving is safe.
    ///
    /// No network traffic of its own: every headset counts pings from the moment it learned the game
    /// started (<see cref="HideAndSeekGame.SeekStartedAtLocal"/>, the end of the countdown) and reads hider positions from their synced
    /// avatars, so pings line up across headsets to within the network delay.
    ///
    /// With <see cref="TableTopSettings.HideHidersFromGiants"/> on, giants see hiders only through the
    /// pings (TableTopAvatarView hides their live avatars during a game).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HiderPings : MonoBehaviour
    {
        // As in GiantCatcher: a tiny player's feet are this far (human meters / S) below their head.
        const float k_TinyEyeHeight = 1.6f;
        static readonly int k_BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int k_ColorId = Shader.PropertyToID("_Color");

        [SerializeField] SharedWorldAnchor m_Anchor;
        [SerializeField] LocalModeController m_ModeController;
        [Tooltip("Opaque tintable material (the builder uses Materials/Avatar/AvatarTinted.mat).")]
        [SerializeField] Material m_Material;

        [Header("Marker (meters on the table)")]
        [Tooltip("Beam height: taller than the tallest tower, so a giant sees it from anywhere around the table.")]
        [SerializeField] float m_BeamHeight = 0.8f;
        [SerializeField] float m_BeamWidth = 0.004f;
        [SerializeField] float m_RingRadius = 0.025f;

        public static HiderPings Instance { get; private set; }

        /// <summary>Seconds until the next ping, or -1 when no game is on, pings are off or no more pings will come this game.</summary>
        public float SecondsToNextPing { get; private set; } = -1f;

        /// <summary>Pings gone out so far this game (0 outside a game); GameSounds plays the sonar when it goes up.</summary>
        public int PingCount => m_LastPingIndex;

        sealed class Marker
        {
            public Transform Root, Beam, Ring;
            public Renderer[] Renderers;
        }

        readonly List<Marker> m_Markers = new List<Marker>();
        MaterialPropertyBlock m_Block;
        int m_LastPingIndex;
        int m_LastRound = -1;
        float m_LastPingTime;

        void Awake()
        {
            Instance = this;
            m_Block = new MaterialPropertyBlock();
            if (m_Anchor == null)
                m_Anchor = FindAnyObjectByType<SharedWorldAnchor>();
            if (m_ModeController == null)
                m_ModeController = FindAnyObjectByType<LocalModeController>();
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
            foreach (var marker in m_Markers)
                if (marker.Root != null)
                    Destroy(marker.Root.gameObject); // they live under the anchor, not under this object
        }

        void Update()
        {
            var game = HideAndSeekGame.Instance;
            var settings = TableTopSettings.Instance;
            var interval = settings.HiderPingSeconds;
            if (game == null || !game.IsSeeking || interval <= 0f || m_Anchor == null) // none during the countdown (Task 27)
            {
                SecondsToNextPing = -1f;
                m_LastPingIndex = 0;
                ShowMarkers(0);
                return;
            }

            if (game.Round != m_LastRound)
            {
                m_LastRound = game.Round;
                m_LastPingIndex = 0;
                ShowMarkers(0); // a new game starts with no "last seen" markers
            }

            var elapsed = Mathf.Max(0f, Time.unscaledTime - game.SeekStartedAtLocal);
            var duration = HideAndSeekGame.GameDuration;
            var window = settings.HiderPingWindowSeconds;
            var pingIndex = PingSchedule.PingsDone(elapsed, duration, window, interval);
            SecondsToNextPing = PingSchedule.SecondsToNext(elapsed, duration, window, interval);
            if (pingIndex > m_LastPingIndex)
            {
                m_LastPingIndex = pingIndex;
                Ping();
            }

            var giant = m_ModeController == null || m_ModeController.Mode == PlayerMode.Giant;
            if (!giant)
                ShowMarkers(0);
            else
                AnimateMarkers();
        }

        void Ping()
        {
            m_LastPingTime = Time.unscaledTime;
            var mode = m_ModeController != null ? m_ModeController.Mode : PlayerMode.Giant;
            if (mode == PlayerMode.Tiny)
            {
                StartCoroutine(Buzz());
                return;
            }
            if (mode != PlayerMode.Giant)
                return;

            var feetBelowHead = k_TinyEyeHeight / TableTopSettings.Instance.Scale;
            var count = 0;
            foreach (var avatar in PlayerRegistry.All)
            {
                if (avatar == null || avatar.IsLocal || !avatar.HasState)
                    continue;
                var state = avatar.State;
                if (!state.IsAligned || state.Mode != PlayerMode.Tiny || (state.Powers & PowerUpMath.InvisibleFlag) != 0)
                    continue;
                var marker = GetMarker(count++);
                marker.Root.localPosition = state.Head.position + Vector3.down * feetBelowHead;
                marker.Root.localRotation = Quaternion.identity;
                Tint(marker, TableTopAvatarView.PaletteColor(state.ColorIndex));
            }
            ShowMarkers(count);
        }

        /// <summary>A quick pop when a ping lands, so the giant notices new markers.</summary>
        void AnimateMarkers()
        {
            var t = Mathf.Clamp01((Time.unscaledTime - m_LastPingTime) / 0.4f);
            var pop = 1f + 1.5f * (1f - t) * (1f - t);
            foreach (var marker in m_Markers)
            {
                if (!marker.Root.gameObject.activeSelf)
                    continue;
                marker.Ring.localScale = new Vector3(2f * m_RingRadius * pop, 0.001f, 2f * m_RingRadius * pop);
            }
        }

        Marker GetMarker(int index)
        {
            while (m_Markers.Count <= index)
                m_Markers.Add(CreateMarker(m_Markers.Count));
            var marker = m_Markers[index];
            if (marker.Root.parent != m_Anchor.transform)
                marker.Root.SetParent(m_Anchor.transform, false);
            return marker;
        }

        Marker CreateMarker(int index)
        {
            var root = new GameObject($"Hider Ping {index}").transform;
            root.SetParent(m_Anchor.transform, false);

            // Unity's cylinder is 2 m tall and 1 m across, centered on its pivot.
            var beam = Part(PrimitiveType.Cylinder, root, "Beam");
            beam.localScale = new Vector3(m_BeamWidth, m_BeamHeight * 0.5f, m_BeamWidth);
            beam.localPosition = Vector3.up * (m_BeamHeight * 0.5f);
            var ring = Part(PrimitiveType.Cylinder, root, "Ring");
            ring.localScale = new Vector3(2f * m_RingRadius, 0.001f, 2f * m_RingRadius);
            ring.localPosition = Vector3.up * 0.002f;

            root.gameObject.SetActive(false);
            return new Marker { Root = root, Beam = beam, Ring = ring, Renderers = root.GetComponentsInChildren<Renderer>(true) };
        }

        Transform Part(PrimitiveType type, Transform parent, string name)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Destroy(go.GetComponent<Collider>()); // visual only: no catching, shrinking or walking on it
            go.layer = 2;                          // Ignore Raycast, like the shrink figure
            go.transform.SetParent(parent, false);
            var renderer = go.GetComponent<Renderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (m_Material != null)
                renderer.sharedMaterial = m_Material;
            return go.transform;
        }

        void Tint(Marker marker, Color color)
        {
            foreach (var r in marker.Renderers)
            {
                r.GetPropertyBlock(m_Block);
                m_Block.SetColor(k_BaseColorId, color);
                m_Block.SetColor(k_ColorId, color);
                r.SetPropertyBlock(m_Block);
            }
        }

        void ShowMarkers(int count)
        {
            for (var i = 0; i < m_Markers.Count; i++)
            {
                var active = i < count;
                if (m_Markers[i].Root != null && m_Markers[i].Root.gameObject.activeSelf != active)
                    m_Markers[i].Root.gameObject.SetActive(active);
            }
        }

        static IEnumerator Buzz()
        {
            OVRInput.SetControllerVibration(1f, 0.3f, OVRInput.Controller.LTouch);
            OVRInput.SetControllerVibration(1f, 0.3f, OVRInput.Controller.RTouch);
            yield return new WaitForSecondsRealtime(0.12f);
            OVRInput.SetControllerVibration(0f, 0f, OVRInput.Controller.LTouch);
            OVRInput.SetControllerVibration(0f, 0f, OVRInput.Controller.RTouch);
        }
    }
}
