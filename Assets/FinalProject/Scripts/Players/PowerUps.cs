using System.Collections;
using FinalProject.Anchoring;
using FinalProject.Board;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using VelNet;

namespace FinalProject.Players
{
    /// <summary>
    /// Power-ups (Task 30, design §5.7): during a hide-and-seek game each <see cref="PowerUpPad"/> on
    /// the board (placed by hand in Board Extras) offers a power. A hider who steps into a pad's 1 cm
    /// center gets its power for <see cref="TableTopSettings.PowerUpSeconds"/> (15 s): invisibility
    /// (giants don't see them, pings skip them) or immunity (giants' grabs can't catch them). The pad
    /// goes dark and a new power appears there <see cref="TableTopSettings.PowerUpRespawnSeconds"/> later.
    /// Between games the next game's tokens are already dealt and shown on the pads, but can't be taken
    /// until the game starts (demo day, 8 Dec).
    /// This script runs the game; the pads only show what it tells them.
    ///
    /// Shared state (a VelNet scene object, id <see cref="SceneNetworkId"/>): the game round the tokens
    /// belong to, a random seed picked by the owner at the start of each game, a bitmask of taken spots
    /// and a generation per spot (how many tokens it has given). Each token's power is
    /// <see cref="PowerUpMath.PowerFor"/>(seed, spot, generation), so every headset agrees on it without
    /// sending it. A spot's number is the pad's place in <see cref="PowerUpPad.All"/> (Hierarchy order,
    /// the same on every build). A hider takes a token by taking ownership and marking the spot; the
    /// owner respawns spots. Active powers travel in each player's own avatar state
    /// (<see cref="AvatarState.Powers"/>).
    ///
    /// Editor: I / U give yourself invisibility / immunity while tiny.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PowerUps : SyncState
    {
        /// <summary>VelNet scene network id: unique, at least 100 (see HideAndSeekGame.SceneNetworkId), roofs use 100–199, the game 200.</summary>
        public static readonly int SceneNetworkId = 201;

        /// <summary>The most spots a board can have (the taken-spots bitmask is one int).</summary>
        public const int MaxSpots = 32;

        [Header("References (set by the scene builder)")]
        [SerializeField] SharedWorldAnchor m_Anchor;

        [Header("Pickup (sideways: the pad's 1 cm center)")]
        [Tooltip("How far above or below the pad a hider's feet may be (city meters), so a player on another floor doesn't take it.")]
        [SerializeField] float m_PickupHeight = 1.5f;

        public static PowerUps Instance { get; private set; }

        /// <summary>This headset's active powers as <see cref="AvatarState.Powers"/> flags (0 unless tiny).</summary>
        public static byte LocalPowerFlags => Instance != null ? Instance.CurrentFlags() : (byte)0;

        // Shared state.
        int m_Round = -1;
        int m_Seed;
        int m_TakenMask;
        readonly byte[] m_Generation = new byte[MaxSpots];
        readonly float[] m_TakenAt = new float[MaxSpots]; // local clock, for respawning

        // This headset's powers (unscaled time they run out).
        float m_InvisibleUntil = -1f;
        float m_ImmuneUntil = -1f;

        TextMeshPro m_Label;
        float m_LabelUntil;
        Transform m_Head;

        protected override void Awake()
        {
            base.Awake();
            if (Instance != null && Instance != this)
                Debug.LogError("[PowerUps] More than one in the scene; only the first is used.", this);
            else
                Instance = this;
            if (m_Anchor == null)
                m_Anchor = FindAnyObjectByType<SharedWorldAnchor>();
            m_Label = CreateLabel();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (Instance == this)
                Instance = null;
        }

        void Update()
        {
            if (m_Head == null && Camera.main != null)
                m_Head = Camera.main.transform;

            var game = HideAndSeekGame.Instance;
            var running = game != null && game.IsRunning;
            if (!running)
                m_InvisibleUntil = m_ImmuneUntil = -1f; // powers end with the game

            // The owner deals each game's tokens before it starts (demo day, 8 Dec): between games they're
            // dealt for the next round (Round + 1, which HideAndSeekGame.StartGame makes the current one),
            // so the pads already show their powers while players wait. Only dealt forward ("<"), so a
            // stale round on this headset never deals an older round that the others would ignore.
            var dealRound = game == null ? -1 : running ? game.Round : game.Round + 1;
            if (game != null && IsMine && m_Round < dealRound)
                ResetForRound(dealRound);

            var shown = game != null && m_Round == dealRound;
            var active = running && shown; // powers can only be taken during a game
            if (active && IsMine)
                RespawnTakenSpots();
            if (active)
                TryPickUp();

            UpdatePads(shown);
            EditorKeys();
        }

        void LateUpdate()
        {
            var show = Time.unscaledTime < m_LabelUntil && m_Head != null;
            if (m_Label.gameObject.activeSelf != show)
                m_Label.gameObject.SetActive(show);
            if (!show)
                return;
            var position = m_Head.position + m_Head.forward * 0.9f + Vector3.down * 0.1f;
            m_Label.transform.position = position;
            var away = position - m_Head.position;
            away.y = 0f;
            if (away.sqrMagnitude > 1e-6f)
                m_Label.transform.rotation = Quaternion.LookRotation(away, Vector3.up); // TMP reads facing away from the viewer
        }

        // ---------------------------------------------------------------- shared state

        void ResetForRound(int round)
        {
            m_Round = round;
            m_Seed = Random.Range(int.MinValue, int.MaxValue);
            m_TakenMask = 0;
            for (var i = 0; i < m_Generation.Length; i++)
                m_Generation[i] = 0;
            Debug.Log($"[PowerUps] Round {round}: {SpotCount} power-up pad(s), seed {m_Seed}.", this);
        }

        void RespawnTakenSpots()
        {
            var respawn = Mathf.Max(0f, TableTopSettings.Instance.PowerUpRespawnSeconds);
            var count = SpotCount;
            for (var i = 0; i < count; i++)
                if (IsTaken(i) && Time.unscaledTime - m_TakenAt[i] >= respawn)
                    m_TakenMask &= ~(1 << i);
        }

        bool IsTaken(int spot) => (m_TakenMask & (1 << spot)) != 0;

        /// <summary>How many pads take part (at most <see cref="MaxSpots"/>).</summary>
        static int SpotCount => Mathf.Min(PowerUpPad.All.Count, MaxSpots);

        void TryPickUp()
        {
            var controller = LocalModeController.Instance;
            if (controller == null || m_Anchor == null || !controller.TryGetTinyFeet(out var worldFeet))
                return;
            var scale = TableTopSettings.Instance.Scale;
            var feet = m_Anchor.WorldToAnchor(worldFeet);
            var pads = PowerUpPad.All;
            for (var i = 0; i < SpotCount; i++)
            {
                var spot = m_Anchor.WorldToAnchor(pads[i].transform.position);
                if (IsTaken(i) || !PowerUpMath.CanPickUp(feet, spot, PowerUpPad.CenterRadius, m_PickupHeight / scale))
                    continue;
                Take(i);
                return;
            }
        }

        void Take(int spot)
        {
            if (VelNetManager.InRoom && !IsMine)
                networkObject.TakeOwnership(); // applies locally at once; our state goes out next tick
            var kind = PowerUpMath.PowerFor(m_Seed, spot, m_Generation[spot]);
            m_TakenMask |= 1 << spot;
            m_Generation[spot]++;
            m_TakenAt[spot] = Time.unscaledTime;
            Grant(kind);
        }

        void Grant(PowerUpKind kind)
        {
            var until = Time.unscaledTime + Mathf.Max(0f, TableTopSettings.Instance.PowerUpSeconds);
            if (kind == PowerUpKind.Invisibility)
            {
                m_InvisibleUntil = until;
                ShowLabel("<color=#F9A8D4><b>INVISIBLE</b></color>\n<size=55%>15 s: the giant can't see you</size>");
            }
            else if (kind == PowerUpKind.Immunity)
            {
                m_ImmuneUntil = until;
                ShowLabel("<color=#93C5FD><b>IMMUNE</b></color>\n<size=55%>15 s: grabs can't catch you</size>");
            }
            Debug.Log($"[PowerUps] Got {kind}.", this);
            GameSounds.Play(GameSound.PowerUpPickup); // Task 33
            StartCoroutine(Buzz());
        }

        byte CurrentFlags()
        {
            var controller = LocalModeController.Instance;
            if (controller == null || controller.Mode != PlayerMode.Tiny)
                return 0;
            byte flags = 0;
            if (Time.unscaledTime < m_InvisibleUntil)
                flags |= PowerUpMath.InvisibleFlag;
            if (Time.unscaledTime < m_ImmuneUntil)
                flags |= PowerUpMath.ImmuneFlag;
            return flags;
        }

        /// <summary>Seconds of invisibility left on this headset, 0 if none (GameSounds plays the power-down sound when it hits 0).</summary>
        public float InvisibleSecondsLeft => (CurrentFlags() & PowerUpMath.InvisibleFlag) != 0 ? m_InvisibleUntil - Time.unscaledTime : 0f;

        /// <summary>Seconds of immunity left on this headset, 0 if none.</summary>
        public float ImmuneSecondsLeft => (CurrentFlags() & PowerUpMath.ImmuneFlag) != 0 ? m_ImmuneUntil - Time.unscaledTime : 0f;

        /// <summary>Wrist text for a tiny player with an active power, or null.</summary>
        public string TinyStatusLine()
        {
            var flags = CurrentFlags();
            if (flags == 0)
                return null;
            var line = "";
            if ((flags & PowerUpMath.InvisibleFlag) != 0)
                line += $"<color=#F9A8D4>Invisible {Mathf.CeilToInt(m_InvisibleUntil - Time.unscaledTime)} s</color>";
            if ((flags & PowerUpMath.ImmuneFlag) != 0)
                line += (line.Length > 0 ? "  " : "") + $"<color=#93C5FD>Immune {Mathf.CeilToInt(m_ImmuneUntil - Time.unscaledTime)} s</color>";
            return line;
        }

        protected override void SendState(NetworkWriter writer)
        {
            writer.Write(m_Round);
            writer.Write(m_Seed);
            writer.Write(m_TakenMask);
            for (var i = 0; i < m_Generation.Length; i++)
                writer.Write(m_Generation[i]);
        }

        protected override void ReceiveState(NetworkReader reader)
        {
            var round = reader.ReadInt32();
            var seed = reader.ReadInt32();
            var mask = reader.ReadInt32();
            var generations = new byte[MaxSpots];
            for (var i = 0; i < generations.Length; i++)
                generations[i] = reader.ReadByte();
            if (round < m_Round)
                return; // an older game's message arriving late

            var newRound = round != m_Round;
            m_Round = round;
            m_Seed = seed;
            for (var i = 0; i < generations.Length; i++)
            {
                // Per spot, the side that has seen more tokens taken there is newer: a stale state from
                // someone else must not put back a token this headset just took.
                if (!newRound && generations[i] < m_Generation[i])
                    continue;
                var takenThere = (mask & (1 << i)) != 0;
                if (takenThere && !IsTaken(i))
                    m_TakenAt[i] = Time.unscaledTime;
                m_Generation[i] = generations[i];
                if (takenThere)
                    m_TakenMask |= 1 << i;
                else
                    m_TakenMask &= ~(1 << i);
            }
        }

        // ---------------------------------------------------------------- pads on the board

        bool m_WarnedTooMany;

        /// <summary>Tells each pad what to show: its power or that it's taken once tokens are dealt (also before a game), else nothing.</summary>
        void UpdatePads(bool active)
        {
            var pads = PowerUpPad.All;
            if (pads.Count > MaxSpots && !m_WarnedTooMany)
            {
                m_WarnedTooMany = true;
                Debug.LogWarning($"[PowerUps] {pads.Count} power-up pads; only the first {MaxSpots} (Hierarchy order) work.", this);
            }
            for (var i = 0; i < pads.Count; i++)
            {
                if (!active || i >= MaxSpots)
                    pads[i].Show(PowerUpKind.None, false);
                else
                    pads[i].Show(PowerUpMath.PowerFor(m_Seed, i, m_Generation[i]), IsTaken(i));
            }
        }

        // ---------------------------------------------------------------- feedback

        void ShowLabel(string text)
        {
            m_Label.text = text;
            m_LabelUntil = Time.unscaledTime + 2f;
        }

        TextMeshPro CreateLabel()
        {
            var labelObject = new GameObject("Power-up Label");
            labelObject.transform.SetParent(transform, false);
            var label = labelObject.AddComponent<TextMeshPro>();
            label.fontSize = 0.5f;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.rectTransform.sizeDelta = new Vector2(1.2f, 0.4f);
            label.color = Color.white;
            labelObject.SetActive(false);
            return label;
        }

        static IEnumerator Buzz()
        {
            OVRInput.SetControllerVibration(1f, 0.7f, OVRInput.Controller.LTouch);
            OVRInput.SetControllerVibration(1f, 0.7f, OVRInput.Controller.RTouch);
            yield return new WaitForSecondsRealtime(0.25f);
            OVRInput.SetControllerVibration(0f, 0f, OVRInput.Controller.LTouch);
            OVRInput.SetControllerVibration(0f, 0f, OVRInput.Controller.RTouch);
        }

        // ---------------------------------------------------------------- test keys (Editor only)

        void EditorKeys()
        {
#if UNITY_EDITOR
            var keyboard = Keyboard.current;
            if (keyboard == null)
                return;
            var tiny = LocalModeController.Instance != null && LocalModeController.Instance.Mode == PlayerMode.Tiny;
            if (tiny && keyboard.iKey.wasPressedThisFrame)
                Grant(PowerUpKind.Invisibility);
            if (tiny && keyboard.uKey.wasPressedThisFrame)
                Grant(PowerUpKind.Immunity);
#endif
        }
    }
}
