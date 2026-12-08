using System.Collections;
using System.Collections.Generic;
using System.Text;
using FinalProject.Anchoring;
using TMPro;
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
            /// <summary>The time limit ran out with hiders still hiding (Task 29): they win.</summary>
            TimeUp = 4,
        }

        [Tooltip("How long a giant holds X (or F11 in the Editor) to start or end a game.")]
        [SerializeField] float m_HoldSeconds = 1.5f;
        [Tooltip("After a start, wait this long before checking whether the game is over (modes settle).")]
        [SerializeField] float m_StartGraceSeconds = 3f;
        [Tooltip("How long everyone sees the end screen (winner/loser and stats) after a game ends.")]
        [SerializeField] float m_ResultSeconds = 10f;
        [Tooltip("The last this-many seconds of the time limit count down in big numbers above everyone's view.")]
        [SerializeField] float m_FinalCountdownSeconds = 10f;

        public static HideAndSeekGame Instance { get; private set; }

        /// <summary>True while a game is on: everyone is locked into their mode.</summary>
        public bool IsRunning { get; private set; }

        /// <summary>Counts up with every game started, so an old message can't restart or end a newer game.</summary>
        public int Round { get; private set; }

        public EndReason LastEndReason { get; private set; }

        /// <summary>When this headset learned the current game started (unscaled time); HiderPings counts from it.</summary>
        public float StartedAtLocal => m_StartedAt;

        /// <summary>
        /// The first <see cref="TableTopSettings.GameCountdownSeconds"/> of a game (Task 27): everyone is
        /// already locked into their mode, but hiders are invisible to giants, nobody can be caught and
        /// there are no pings, so hiders can get away and hide. Each headset counts from when it learned
        /// the game started.
        /// </summary>
        public bool IsCountdown => IsRunning && Time.unscaledTime - m_StartedAt < CountdownSeconds;

        /// <summary>True once the countdown is over and the giant may seek: catching and pings are on.</summary>
        public bool IsSeeking => IsRunning && !IsCountdown;

        /// <summary>When seeking started (or will start) on this headset (unscaled time); HiderPings counts from it.</summary>
        public float SeekStartedAtLocal => m_StartedAt + CountdownSeconds;

        static float CountdownSeconds => Mathf.Max(0f, TableTopSettings.Instance.GameCountdownSeconds);

        /// <summary>The time limit in seconds after the countdown (Task 29), or 0 for none.</summary>
        public static float GameDuration => Mathf.Max(0f, TableTopSettings.Instance.GameDurationSeconds);

        /// <summary>Seconds of seeking left on this headset's clock, or -1 when there's no time limit or no game.</summary>
        public float SecondsLeft => !IsRunning || GameDuration <= 0f ? -1f
            : Mathf.Clamp(SeekStartedAtLocal + GameDuration - Time.unscaledTime, 0f, GameDuration);

        /// <summary>This player's result in the last game that ended (end screen), None if none.</summary>
        public PlayerOutcome LocalOutcome { get; private set; }

        /// <summary>
        /// The end screen's text (result and stats) while it's shown on this machine, else null. On the
        /// spectator screen (Task 35) there's no local player, so it reads "GAME OVER" with the stats.
        /// </summary>
        public string ResultText => !IsRunning && m_ResultText != null && Time.unscaledTime - m_EndedAt < m_ResultSeconds
            ? m_ResultText : null;

        /// <summary>m:ss</summary>
        public static string Clock(float seconds)
        {
            var whole = Mathf.Max(0, Mathf.CeilToInt(seconds - 0.001f));
            return $"{whole / 60}:{whole % 60:00}";
        }

        /// <summary>How far the start/end hold has got, 0 to 1 (StatusHud draws it).</summary>
        public float HoldProgress => m_HoldFired ? 0f : Mathf.Clamp01(m_Held / Mathf.Max(0.01f, m_HoldSeconds));

        float m_Held;
        bool m_HoldFired;
        float m_StartedAt;
        float m_EndedAt = -100f;
        string m_Refusal;
        float m_RefusalUntil;
        LocalModeController m_HookedController;
        TextMeshPro m_Banner;
        Transform m_Head;
        int m_LastCountdownSecond = -1;
        int m_LastFinalSecond = -1;
        bool m_GoShown;

        // Game record (Task 29). Every headset keeps its own: who was hiding and seeking when seeking
        // started, and every catch it hears (TableTopAvatarSync.Caught reaches every headset). No extra
        // network traffic; a player who joins mid-game only knows the catches since they joined.
        sealed class HiderRecord
        {
            public int UserId;
            public byte Color;
            public bool Caught;
            public float CaughtAt;      // seconds into seeking
            public int CaughtBy = -1;
            public byte CaughtByColor;
            public bool Left;           // emergency exit or disconnected
        }

        readonly List<HiderRecord> m_Hiders = new List<HiderRecord>();
        readonly List<int> m_Seekers = new List<int>();
        int m_RecordRound = -1;         // the Round m_Hiders / m_Seekers belong to
        float m_SeekDuration;
        string m_ResultText;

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

        void OnEnable() => TableTopAvatarSync.Caught += OnCaught;

        void OnDisable() => TableTopAvatarSync.Caught -= OnCaught;

        void Update()
        {
            HookModeController();
            if (!Spectator.SpectatorMode.IsActive) // the spectator screen watches, it never starts or ends a game
                HandleHold();
            if (IsSeeking && m_RecordRound != Round)
                StartRecord();
            if (IsRunning && IsMine)
                CheckForEnd();
        }

        // The spectator screen (Task 35) has no face to put a banner in front of; SpectatorOverlay shows the result.
        void LateUpdate()
        {
            if (!Spectator.SpectatorMode.IsActive)
                UpdateBanner();
        }

        // ---------------------------------------------------------------- countdown banner (Task 27)

        /// <summary>
        /// Big text in front of every player: "Game starting in N" through the countdown (a tick buzz each
        /// second), then "Game has started!" for a couple of seconds (a strong buzz), and the result when a
        /// game ends. It follows the head lazily, a meter ahead and a little above eye level, so it doesn't
        /// cover the table or the street.
        /// </summary>
        void UpdateBanner()
        {
            if (m_Head == null && Camera.main != null)
                m_Head = Camera.main.transform;
            if (m_Banner == null)
                m_Banner = CreateBanner();

            var text = BannerText(out var minor);
            var show = text != null && m_Head != null;
            if (m_Banner.gameObject.activeSelf != show)
            {
                m_Banner.gameObject.SetActive(show);
                if (show)
                    PlaceBanner(1f, minor); // appear in front of the player, then follow smoothly
            }
            if (!show)
                return;
            m_Banner.text = text;
            PlaceBanner(1f - Mathf.Exp(-4f * Time.unscaledDeltaTime), minor);
        }

        /// <param name="minor">True for the last seconds of the time limit: smaller and higher, so the giant can still see the city.</param>
        string BannerText(out bool minor)
        {
            minor = false;
            var tiny = LocalModeController.Instance != null && LocalModeController.Instance.Mode == PlayerMode.Tiny;
            if (IsCountdown)
            {
                var left = Mathf.CeilToInt(SeekStartedAtLocal - Time.unscaledTime);
                if (left != m_LastCountdownSecond)
                {
                    m_LastCountdownSecond = left;
                    Buzz(0.25f, 0.06f);
                }
                m_GoShown = false;
                return $"Game starting in <size=150%><b>{left}</b></size>\n<size=55%>" +
                       (tiny ? "Run and hide! The giant can't see you yet" : "Hiders are hiding. No peeking!") + "</size>";
            }
            m_LastCountdownSecond = -1;
            if (IsSeeking && Time.unscaledTime - SeekStartedAtLocal < 2.5f)
            {
                if (!m_GoShown)
                {
                    m_GoShown = true;
                    Buzz(0.9f, 0.35f);
                }
                return "<color=#FF5555><b>Game has started!</b></color>\n<size=55%>" +
                       (tiny ? "Don't get caught" : "Find them and grab them") + "</size>";
            }
            // The last seconds of the time limit (Task 29).
            var timeLeft = SecondsLeft; // not "left": the countdown block above already uses that name
            if (IsSeeking && timeLeft >= 0f && timeLeft <= m_FinalCountdownSeconds)
            {
                var second = Mathf.CeilToInt(timeLeft);
                if (second != m_LastFinalSecond)
                {
                    m_LastFinalSecond = second;
                    Buzz(0.2f, 0.05f);
                }
                minor = true;
                return $"<size=50%><color=#FFD27F><size=150%><b>{second}</b></size>\n" +
                       (tiny ? "Hang on! Almost there" : "Hurry! Time's almost up") + "</color></size>";
            }
            m_LastFinalSecond = -1;

            // End screen: winner / loser and stats (Task 29).
            if (!IsRunning && m_ResultText != null && Time.unscaledTime - m_EndedAt < m_ResultSeconds)
                return m_ResultText;
            return null;
        }

        void PlaceBanner(float t, bool minor)
        {
            var forward = Vector3.ProjectOnPlane(m_Head.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f)
                forward = Vector3.ProjectOnPlane(m_Head.up, Vector3.up); // looking straight down
            forward.Normalize();
            var target = m_Head.position + forward * 1f + Vector3.up * (minor ? 0.4f : 0.12f);
            var bannerTransform = m_Banner.transform;
            bannerTransform.position = Vector3.Lerp(bannerTransform.position, target, t);
            var away = bannerTransform.position - m_Head.position;
            away.y = 0f;
            if (away.sqrMagnitude > 1e-6f)
                bannerTransform.rotation = Quaternion.LookRotation(away, Vector3.up); // TMP reads facing away from the viewer
        }

        TextMeshPro CreateBanner()
        {
            var bannerObject = new GameObject("Game Banner");
            bannerObject.transform.SetParent(transform, false);
            var banner = bannerObject.AddComponent<TextMeshPro>();
            banner.fontSize = 0.6f;
            banner.alignment = TextAlignmentOptions.Center;
            banner.textWrappingMode = TextWrappingModes.NoWrap;
            banner.rectTransform.sizeDelta = new Vector2(1.5f, 0.5f);
            banner.color = Color.white;
            banner.outlineWidth = 0.15f;
            banner.outlineColor = new Color32(0, 0, 0, 200);
            bannerObject.SetActive(false);
            return banner;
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
            ResetRecord();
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
            FinishRecord();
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
            if (Time.unscaledTime - SeekStartedAtLocal < m_StartGraceSeconds)
                return; // not during the countdown, nor right after it while modes settle
            CountPlayers(out var hiding, out var giants, out var transitioning);
            if (transitioning > 0)
                return; // someone is mid-grow (just caught); decide once they've landed
            if (hiding == 0)
                EndGame(EndReason.AllCaught);
            else if (giants == 0)
                EndGame(EndReason.NoGiantLeft);
            else if (GameDuration > 0f && SecondsLeft <= 0f)
                EndGame(EndReason.TimeUp); // hiders still hiding when time runs out win (Task 29)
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

        // ---------------------------------------------------------------- game record and end screen (Task 29)

        void ResetRecord()
        {
            m_Hiders.Clear();
            m_Seekers.Clear();
            m_RecordRound = -1;
            m_ResultText = null;
            LocalOutcome = PlayerOutcome.None;
        }

        /// <summary>When seeking starts: who is hiding and who is seeking (aligned players only).</summary>
        void StartRecord()
        {
            ResetRecord();
            m_RecordRound = Round;
            foreach (var avatar in PlayerRegistry.All)
            {
                if (avatar == null || !avatar.HasState || !avatar.State.IsAligned || avatar.UserId < 0)
                    continue;
                if (avatar.State.Mode == PlayerMode.Tiny)
                    m_Hiders.Add(new HiderRecord { UserId = avatar.UserId, Color = avatar.State.ColorIndex });
                else if (avatar.State.Mode == PlayerMode.Giant)
                    m_Seekers.Add(avatar.UserId);
            }
        }

        void OnCaught(TableTopAvatarSync tiny, int giantUserId)
        {
            if (tiny == null || !IsRunning || m_RecordRound != Round)
                return;
            var record = m_Hiders.Find(h => h.UserId == tiny.UserId);
            if (record == null || record.Caught)
                return;
            record.Caught = true;
            record.CaughtAt = Mathf.Max(0f, Time.unscaledTime - SeekStartedAtLocal);
            record.CaughtBy = giantUserId;
            if (PlayerRegistry.TryGet(giantUserId, out var giant) && giant.HasState)
                record.CaughtByColor = giant.State.ColorIndex;
        }

        /// <summary>At the end: who survived or left, this player's outcome, and the end screen text.</summary>
        void FinishRecord()
        {
            var recorded = m_RecordRound == Round;
            m_SeekDuration = recorded ? Mathf.Max(0f, Time.unscaledTime - SeekStartedAtLocal) : 0f;
            if (GameDuration > 0f)
                m_SeekDuration = Mathf.Min(m_SeekDuration, GameDuration);
            foreach (var hider in m_Hiders)
            {
                if (hider.Caught)
                    continue;
                var stillHiding = PlayerRegistry.TryGet(hider.UserId, out var avatar) && avatar.HasState &&
                                  avatar.State.Mode == PlayerMode.Tiny;
                hider.Left = !stillHiding;
            }

            var me = PlayerRegistry.Local;
            var myId = me != null ? me.UserId : -1;
            var mine = recorded ? m_Hiders.Find(h => h.UserId == myId) : null;
            var wasSeeker = recorded && m_Seekers.Contains(myId);
            LocalOutcome = GameOutcome.For(LastEndReason, mine != null, wasSeeker,
                mine != null && mine.Caught, mine != null && mine.Left);
            m_ResultText = BuildResultText(myId, mine, wasSeeker, recorded);
            Debug.Log($"[HideAndSeekGame] Round {Round}: {LocalOutcome} ({LastEndReason}, {m_SeekDuration:F0} s).", this);
        }

        string BuildResultText(int myId, HiderRecord mine, bool wasSeeker, bool recorded)
        {
            var text = new StringBuilder();
            switch (LocalOutcome)
            {
                case PlayerOutcome.Win: text.Append("<size=130%><color=#FFD700><b>YOU WIN!</b></color></size>\n"); break;
                case PlayerOutcome.Lose: text.Append("<size=130%><color=#FF4D4D><b>YOU LOSE</b></color></size>\n"); break;
                default: text.Append(LastEndReason == EndReason.StoppedByGiant ? "<b>Game stopped</b>\n" : "<b>GAME OVER</b>\n"); break;
            }

            var survivors = 0;
            foreach (var h in m_Hiders)
                if (!h.Caught && !h.Left)
                    survivors++;

            string why;
            if (mine != null && mine.Caught)
                why = $"Caught by {Named(mine.CaughtByColor)} at {Clock(mine.CaughtAt)}" +
                      (survivors > 0 ? $". {survivors} hider{(survivors == 1 ? "" : "s")} got away" : "");
            else if (mine != null && mine.Left)
                why = "You left the game";
            else if (mine != null)
                why = LastEndReason == EndReason.NoGiantLeft ? "The giant left. You survived!" : "You survived until time ran out!";
            else if (wasSeeker && LastEndReason == EndReason.AllCaught)
                why = $"You caught everyone in {Clock(m_SeekDuration)}!";
            else if (wasSeeker && LastEndReason == EndReason.TimeUp)
                why = $"Time's up! {survivors} hider{(survivors == 1 ? "" : "s")} got away";
            else if (LastEndReason == EndReason.StoppedByGiant)
                why = "A giant stopped the game";
            else
                why = StripTags(ResultLine());
            if (!string.IsNullOrEmpty(why))
                text.Append("<size=55%>").Append(why).Append("</size>\n");

            if (recorded && m_Hiders.Count > 0)
            {
                text.Append("<size=40%><color=#DDDDDD>Time: ").Append(Clock(m_SeekDuration)).Append("</color>\n");

                // Survivors first, then the caught from latest to earliest, then those who left.
                var order = new List<HiderRecord>(m_Hiders);
                order.Sort((a, b) => Rank(b).CompareTo(Rank(a)));
                foreach (var h in order)
                {
                    text.Append(Named(h.Color)).Append(h.UserId == myId ? " (you)" : "").Append(": ");
                    if (h.Caught)
                        text.Append("caught at ").Append(Clock(h.CaughtAt)).Append(" by ").Append(Named(h.CaughtByColor));
                    else if (h.Left)
                        text.Append("left the game");
                    else
                        text.Append("<color=#FFD700>survived</color>");
                    text.Append('\n');
                }

                if (m_Hiders.Count > 1)
                {
                    HiderRecord longest = null;
                    foreach (var h in m_Hiders)
                        if (!h.Left && (longest == null || HiddenFor(h) > HiddenFor(longest)))
                            longest = h;
                    if (longest != null)
                        text.Append("Longest hidden: ").Append(Named(longest.Color)).Append(" (").Append(Clock(HiddenFor(longest))).Append(")\n");
                }

                // Catches per giant (caught players who joined the seekers included).
                var catches = new Dictionary<byte, int>();
                foreach (var h in m_Hiders)
                    if (h.Caught)
                        catches[h.CaughtByColor] = catches.TryGetValue(h.CaughtByColor, out var n) ? n + 1 : 1;
                if (catches.Count > 0)
                {
                    text.Append("Catches: ");
                    var first = true;
                    foreach (var pair in catches)
                    {
                        text.Append(first ? "" : ", ").Append(Named(pair.Key)).Append(' ').Append(pair.Value);
                        first = false;
                    }
                    text.Append('\n');
                }
                text.Append("</size>");
            }
            return text.ToString();
        }

        float HiddenFor(HiderRecord h) => h.Caught ? h.CaughtAt : m_SeekDuration;

        // Sort key for the end screen (higher first): survivors, then the caught (later catches higher), then those who left.
        float Rank(HiderRecord h) => h.Left ? -1f : h.Caught ? h.CaughtAt : 100000f;

        static string Named(byte colorIndex) =>
            $"<color=#{ColorUtility.ToHtmlStringRGB(TableTopAvatarView.PaletteColor(colorIndex))}>{TableTopAvatarView.PaletteName(colorIndex)}</color>";

        static string StripTags(string richText) =>
            richText == null ? null : System.Text.RegularExpressions.Regex.Replace(richText, "<[^>]+>", "");

        // ---------------------------------------------------------------- HUD text

        /// <summary>Game line for a giant's status text (StatusHud), or null for nothing.</summary>
        public string GiantStatusLine()
        {
            if (Time.unscaledTime < m_RefusalUntil)
                return $"<color=#FFB347>{m_Refusal}</color>";
            if (!IsRunning && Time.unscaledTime - m_EndedAt < m_ResultSeconds)
                return ResultLine();
            CountPlayers(out var hiding, out _, out _);
            if (IsCountdown)
                return $"<color=#FFD27F>Starting in {Mathf.CeilToInt(SeekStartedAtLocal - Time.unscaledTime)} s: {hiding} hiding</color>  <color=#AAAAAA>hold X to cancel</color>" + HoldBar();
            if (IsRunning)
                return $"<color=#FF5555>Game on: {hiding} hiding" + (SecondsLeft >= 0f ? $", {Clock(SecondsLeft)} left" : "") +
                       "</color>  <color=#AAAAAA>hold X to end</color>" + HoldBar();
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
            if (IsCountdown)
                return $"<color=#FFD27F>Hide! Seeking starts in {Mathf.CeilToInt(SeekStartedAtLocal - Time.unscaledTime)} s</color>";
            var line = "<color=#FF5555>Game on! Hide, don't get caught" + (SecondsLeft >= 0f ? $" ({Clock(SecondsLeft)} left)" : "") + "</color>";
            var pings = HiderPings.Instance;
            var pingWindow = TableTopSettings.Instance.HiderPingWindowSeconds;
            if (pings != null && pings.PingCount == 0 && PingSchedule.HasQuietStart(GameDuration, pingWindow) &&
                pings.SecondsToNextPing > TableTopSettings.Instance.HiderPingSeconds)
                line += $"\n<color=#AAAAAA>No pings until {Clock(pingWindow)} left</color>"; // the quiet start (Task 38)
            else if (pings != null && pings.SecondsToNextPing >= 0f)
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
                case EndReason.TimeUp: return "<color=#FFD700>Time's up: the hiders win!</color>";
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

        static void Buzz(float amplitude = 0.6f, float seconds = 0.3f)
        {
            var host = Instance;
            if (host != null)
                host.StartCoroutine(BuzzRoutine(amplitude, seconds));
        }

        static IEnumerator BuzzRoutine(float amplitude, float seconds)
        {
            OVRInput.SetControllerVibration(1f, amplitude, OVRInput.Controller.LTouch);
            OVRInput.SetControllerVibration(1f, amplitude, OVRInput.Controller.RTouch);
            yield return new WaitForSecondsRealtime(seconds);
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
                ResetRecord();
                if (!receivingPackedState)
                    Buzz();
            }
            if (ended && !receivingPackedState)
            {
                m_EndedAt = Time.unscaledTime;
                FinishRecord();
                Buzz();
            }
        }
    }
}
