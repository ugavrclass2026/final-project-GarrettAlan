using System.Collections;
using FinalProject.Anchoring;
using UnityEngine;
using UnityEngine.InputSystem;
using VelNet;

namespace FinalProject.Players
{
    /// <summary>
    /// One hide-and-seek game for the whole room (Task 25, design §5.7). A VelNet scene object
    /// ("Hide And Seek Game", scene id <see cref="SceneNetworkId"/>) holds whether a game is on, so
    /// every headset, late joiners included, agrees.
    ///
    /// Start / end: a giant holds X on the left controller for <see cref="m_HoldSeconds"/> (Editor: F11).
    /// A game starts only when at least one player is tiny (hiding). Whoever starts or ends it takes
    /// ownership and sends the new state.
    ///
    /// While a game is on, everyone is locked into their mode: giants can't shrink
    /// (<see cref="LocalModeController.ExperienceAllowsShrink"/>) and tiny players can't grow with B
    /// (<see cref="LocalModeController.ExperienceAllowsGrow"/>). The way out for a hider is being caught
    /// (GiantCatcher forces the grow); the caught player is then a giant like the rest and stays one.
    /// Safety valve: a tiny player who needs out (motion sickness) can still hold B for
    /// <see cref="LocalModeController"/>'s emergency hold time.
    ///
    /// The game ends by itself when nobody is hiding any more (all caught: giants win) or nobody is a
    /// giant (the seeker left); the owner checks this. All headsets show the result for a few seconds.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HideAndSeekGame : SyncState
    {
        /// <summary>
        /// VelNet scene network id (unique, non-zero, the same on every build). At least 100: VelNet's
        /// Editor check (EditorUtils.CheckDuplicateNetworkIds, run after every script reload) renumbers
        /// scene ids below 100 to the first free id from 100, which made builds disagree. 100–199 are
        /// the liftable pieces' (BoardBuilder.FirstRoofSceneNetworkId). static readonly, not const: a const
        /// is copied into the Editor assembly at compile time, and Unity didn't recompile the scene builder
        /// when it changed, so a rebuilt scene still got the old id.
        /// </summary>
        public static readonly int SceneNetworkId = 200;

        public enum EndReason : byte
        {
            None = 0,
            AllCaught = 1,
            StoppedByGiant = 2,
            NoGiantLeft = 3,
        }

        [Tooltip("How long a giant holds X (or F11 in the Editor) to start or end a game.")]
        [SerializeField] float m_HoldSeconds = 1.5f;
        [Tooltip("After a start, wait this long before checking whether the game is over (modes settle).")]
        [SerializeField] float m_StartGraceSeconds = 3f;
        [Tooltip("How long everyone sees the result after a game ends.")]
        [SerializeField] float m_ResultSeconds = 6f;

        public static HideAndSeekGame Instance { get; private set; }

        /// <summary>True while a game is on: everyone is locked into their mode.</summary>
        public bool IsRunning { get; private set; }

        /// <summary>Counts up with every game started, so an old message can't restart or end a newer game.</summary>
        public int Round { get; private set; }

        public EndReason LastEndReason { get; private set; }

        /// <summary>When this headset learned the current game started (unscaled time); HiderPings counts from it.</summary>
        public float StartedAtLocal => m_StartedAt;

        /// <summary>How far the start/end hold has got, 0 to 1 (StatusHud draws it).</summary>
        public float HoldProgress => m_HoldFired ? 0f : Mathf.Clamp01(m_Held / Mathf.Max(0.01f, m_HoldSeconds));

        float m_Held;
        bool m_HoldFired;
        float m_StartedAt;
        float m_EndedAt = -100f;
        string m_Refusal;
        float m_RefusalUntil;
        LocalModeController m_HookedController;

        protected override void Awake()
        {
            base.Awake();
            if (Instance != null && Instance != this)
                Debug.LogError("[HideAndSeekGame] More than one in the scene; only the first is used.", this);
            else
                Instance = this;
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (Instance == this)
                Instance = null;
            Unhook();
        }

        void Update()
        {
            HookModeController();
            HandleHold();
            if (IsRunning && IsMine)
                CheckForEnd();
        }

        // ---------------------------------------------------------------- locking

        void HookModeController()
        {
            var controller = LocalModeController.Instance;
            if (controller == m_HookedController)
                return;
            Unhook();
            m_HookedController = controller;
            if (controller == null)
                return;
            controller.ExperienceAllowsShrink = () => !IsRunning;
            controller.ExperienceAllowsGrow = () => !IsRunning;
        }

        void Unhook()
        {
            if (m_HookedController == null)
                return;
            m_HookedController.ExperienceAllowsShrink = () => true;
            m_HookedController.ExperienceAllowsGrow = () => true;
            m_HookedController = null;
        }

        // ---------------------------------------------------------------- start / end input

        void HandleHold()
        {
            var controller = LocalModeController.Instance;
            var anchor = SharedWorldAnchor.Instance;
            var giant = controller == null || controller.Mode == PlayerMode.Giant;
            var aligned = anchor != null && anchor.IsAligned;
            var keyboard = Keyboard.current;
            var held = giant && aligned &&
                       (OVRInput.Get(OVRInput.RawButton.X) || // by name: on LTouch alone, Button.Three maps to nothing (X is Button.One there)
                        (keyboard != null && keyboard.f11Key.isPressed));
            if (!held)
            {
                m_Held = 0f;
                m_HoldFired = false;
                return;
            }

            m_Held += Time.unscaledDeltaTime;
            if (m_HoldFired || m_Held < m_HoldSeconds)
                return;
            m_HoldFired = true;
            if (IsRunning)
                EndGame(EndReason.StoppedByGiant);
            else
                TryStartGame();
        }

        /// <summary>Starts a game if one isn't on and someone is hiding. Returns false (and says why on the HUD) otherwise.</summary>
        public bool TryStartGame()
        {
            if (IsRunning)
                return false;
            if (!VelNetManager.InRoom)
                return Refuse("Not connected yet");
            CountPlayers(out var hiding, out var giants, out var transitioning);
            if (transitioning > 0)
                return Refuse("Wait: someone is still shrinking");
            if (hiding == 0)
                return Refuse("Nobody is hiding yet: someone has to shrink in first");
            if (giants == 0)
                return Refuse("A game needs a giant");

            TakeOwnershipIfNeeded();
            Round++;
            IsRunning = true;
            LastEndReason = EndReason.None;
            m_StartedAt = Time.unscaledTime;
            Debug.Log($"[HideAndSeekGame] Round {Round} started: {hiding} hiding, {giants} giant(s).", this);
            Buzz();
            return true;
        }

        /// <summary>Ends the current game for everyone (anyone may call it; it takes ownership).</summary>
        public void EndGame(EndReason reason)
        {
            if (!IsRunning)
                return;
            TakeOwnershipIfNeeded();
            IsRunning = false;
            LastEndReason = reason;
            m_EndedAt = Time.unscaledTime;
            Debug.Log($"[HideAndSeekGame] Round {Round} over: {reason}.", this);
            Buzz();
        }

        void TakeOwnershipIfNeeded()
        {
            if (VelNetManager.InRoom && !IsMine)
                networkObject.TakeOwnership(); // applies locally at once
        }

        bool Refuse(string why)
        {
            m_Refusal = why;
            m_RefusalUntil = Time.unscaledTime + 3f;
            Debug.Log($"[HideAndSeekGame] Can't start: {why}.", this);
            return false;
        }

        void CheckForEnd()
        {
            if (Time.unscaledTime - m_StartedAt < m_StartGraceSeconds)
                return;
            CountPlayers(out var hiding, out var giants, out var transitioning);
            if (transitioning > 0)
                return; // someone is mid-grow (just caught); decide once they've landed
            if (hiding == 0)
                EndGame(EndReason.AllCaught);
            else if (giants == 0)
                EndGame(EndReason.NoGiantLeft);
        }

        /// <summary>Players in the room by mode (aligned ones only: an unaligned headset isn't at the table yet).</summary>
        public static void CountPlayers(out int hiding, out int giants, out int transitioning)
        {
            hiding = giants = transitioning = 0;
            foreach (var avatar in PlayerRegistry.All)
            {
                if (avatar == null || !avatar.HasState || !avatar.State.IsAligned)
                    continue;
                switch (avatar.State.Mode)
                {
                    case PlayerMode.Tiny: hiding++; break;
                    case PlayerMode.Giant: giants++; break;
                    default: transitioning++; break;
                }
            }
        }

        // ---------------------------------------------------------------- HUD text

        /// <summary>Game line for a giant's status text (StatusHud), or null for nothing.</summary>
        public string GiantStatusLine()
        {
            if (Time.unscaledTime < m_RefusalUntil)
                return $"<color=#FFB347>{m_Refusal}</color>";
            if (!IsRunning && Time.unscaledTime - m_EndedAt < m_ResultSeconds)
                return ResultLine();
            CountPlayers(out var hiding, out _, out _);
            if (IsRunning)
                return $"<color=#FF5555>Game on: {hiding} hiding</color>  <color=#AAAAAA>hold X to end</color>" + HoldBar();
            return hiding > 0
                ? $"<color=#FFFFFF>{hiding} hiding. Hold <b>X</b> to start the game</color>" + HoldBar()
                : "<color=#AAAAAA>Hiders: shrink in, then the giant holds X to start</color>";
        }

        /// <summary>Game line for a tiny player's wrist text, or null outside a game.</summary>
        public string TinyStatusLine()
        {
            if (!IsRunning && Time.unscaledTime - m_EndedAt < m_ResultSeconds)
                return ResultLine();
            if (!IsRunning)
                return null;
            var line = "<color=#FF5555>Game on! Hide, don't get caught</color>";
            var pings = HiderPings.Instance;
            if (pings != null && pings.SecondsToNextPing >= 0f)
                line += $"\n<color=#FFD27F>The giant sees where you are in {Mathf.CeilToInt(pings.SecondsToNextPing)} s</color>";
            return line;
        }

        string ResultLine()
        {
            switch (LastEndReason)
            {
                case EndReason.AllCaught: return "<color=#FFD700>Everyone was caught: the giant wins!</color>";
                case EndReason.StoppedByGiant: return "<color=#AAAAAA>Game stopped</color>";
                case EndReason.NoGiantLeft: return "<color=#AAAAAA>Game over: no giant left</color>";
                default: return null;
            }
        }

        string HoldBar()
        {
            var progress = HoldProgress;
            if (progress <= 0f)
                return string.Empty;
            const int cells = 10;
            var filled = Mathf.Clamp(Mathf.RoundToInt(progress * cells), 0, cells);
            return "\n<color=#33FF59>" + new string('|', filled * 2) + "</color><color=#555555>" +
                   new string('|', (cells - filled) * 2) + "</color>";
        }

        static void Buzz()
        {
            var host = Instance;
            if (host != null)
                host.StartCoroutine(BuzzRoutine());
        }

        static IEnumerator BuzzRoutine()
        {
            OVRInput.SetControllerVibration(1f, 0.6f, OVRInput.Controller.LTouch);
            OVRInput.SetControllerVibration(1f, 0.6f, OVRInput.Controller.RTouch);
            yield return new WaitForSecondsRealtime(0.3f);
            OVRInput.SetControllerVibration(0f, 0f, OVRInput.Controller.LTouch);
            OVRInput.SetControllerVibration(0f, 0f, OVRInput.Controller.RTouch);
        }

        // ---------------------------------------------------------------- network

        protected override void SendState(NetworkWriter writer)
        {
            writer.Write(Round);
            writer.Write(IsRunning);
            writer.Write((byte)LastEndReason);
        }

        protected override void ReceiveState(NetworkReader reader)
        {
            var round = reader.ReadInt32();
            var running = reader.ReadBool();
            var reason = (EndReason)reader.ReadByte();
            if (round < Round)
                return; // an older game's message arriving late

            var started = running && (!IsRunning || round != Round);
            var ended = !running && IsRunning;
            Round = round;
            IsRunning = running;
            LastEndReason = reason;
            if (started)
            {
                m_StartedAt = Time.unscaledTime;
                if (!receivingPackedState)
                    Buzz();
            }
            if (ended && !receivingPackedState)
            {
                m_EndedAt = Time.unscaledTime;
                Buzz();
            }
        }
    }
}
