using System.Collections.Generic;
using FinalProject.Anchoring;
using UnityEngine;

namespace FinalProject.Players
{
    /// <summary>Every sound in the game (Task 33). The scene builder fills one clip per value from Assets/FinalProject/Audio/&lt;Name&gt;.*</summary>
    public enum GameSound
    {
        Music,          // loop, everyone during a game; giants hear it quieter
        Ambience,       // loop, tiny players: wind, traffic, birds
        CountdownTick,  // each second of the start countdown
        GameStart,      // gong at "Game has started!"
        ClockTick,      // the last 10 s of the time limit, speeding up
        PingWarning,    // hiders: a couple of seconds before each ping
        PingSonar,      // everyone: when a ping goes out
        Caught,         // the catching giant and the caught hider
        ImmuneClang,    // the giant: a grab fails on an immune hider
        GrabMiss,       // hiders: a giant's hand closed near them and missed (3D, from the hand)
        PowerUpPickup,  // the hider who takes a token
        PowerUpEnd,     // the hider's power runs out ("power down")
        LaunchPad,      // taking off from a launch pad
        TeleportPad,    // arriving through a teleport pad
    }

    /// <summary>
    /// Sound effects, ambience and music (Task 33, design §5.7). One component on "Tiny Mode" that
    /// watches the game and plays each sound on this headset; nothing here is networked, because every
    /// moment it reacts to (game start, pings, catches) already reaches every headset. Other scripts
    /// call <see cref="Play"/> for their own moments (power-up pickup, immunity clang, Garrett's pads).
    ///
    /// Clips: Assets/FinalProject/Audio/&lt;GameSound name&gt;.wav (or .ogg / .mp3), picked up by the scene
    /// builder; a missing file is silent. To change a sound, replace its file with one of the same name
    /// and rebuild the scene. The short effects shipped are placeholders made in code; Music has none.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GameSounds : MonoBehaviour
    {
        [Tooltip("One clip per GameSound, in its order (set by the scene builder from Assets/FinalProject/Audio). Empty = silent.")]
        [SerializeField] AudioClip[] m_Clips = new AudioClip[0];

        [Header("Volumes (0 to 1)")]
        [SerializeField, Range(0f, 1f)] float m_Effects = 0.9f;
        [SerializeField, Range(0f, 1f)] float m_Music = 0.45f;
        [Tooltip("Giants hear the music this much quieter: they're in the real room with people talking.")]
        [SerializeField, Range(0f, 1f)] float m_GiantMusicFactor = 0.3f;
        [SerializeField, Range(0f, 1f)] float m_Ambience = 0.4f;

        [Header("Timing")]
        [Tooltip("Hiders hear the ping warning this many seconds before each ping.")]
        [SerializeField] float m_PingWarningSeconds = 2f;
        [Tooltip("A giant's hand closing within this distance of a hider (table meters) and catching nobody plays the whoosh for that hider.")]
        [SerializeField] float m_GrabMissRadius = 0.15f;

        public static GameSounds Instance { get; private set; }

        AudioSource m_OneShots, m_MusicSource, m_AmbienceSource;
        bool m_HadInvisible, m_HadImmune;

        int m_Round = -1;
        int m_LastCountdownSecond = -1;
        bool m_StartPlayed;
        float m_NextClockTick;
        int m_LastPingCount;
        bool m_WarningPlayed;
        float m_CaughtAt = -10f;
        readonly Dictionary<int, Vector2> m_LastGrips = new Dictionary<int, Vector2>();
        readonly List<(float at, Vector3 anchorPoint)> m_PendingWhooshes = new List<(float, Vector3)>();

        /// <summary>Plays a sound on this headset, in your head (not from a place). Silent if its clip is missing.</summary>
        public static void Play(GameSound sound, float volume = 1f)
        {
            if (Instance != null)
                Instance.PlayHere(sound, volume);
        }

        /// <summary>Plays a sound from a board point (anchor space), so it comes from that direction.</summary>
        public static void PlayAtBoardPoint(GameSound sound, Vector3 anchorPoint, float volume = 1f)
        {
            if (Instance != null)
                Instance.PlayFrom(sound, anchorPoint, volume);
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
                Debug.LogError("[GameSounds] More than one in the scene; only the first is used.", this);
            else
                Instance = this;
            m_OneShots = MakeSource(null, false);
            m_MusicSource = MakeSource(Clip(GameSound.Music), true);
            m_AmbienceSource = MakeSource(Clip(GameSound.Ambience), true);
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        void OnEnable() => TableTopAvatarSync.Caught += OnCaught;

        void OnDisable() => TableTopAvatarSync.Caught -= OnCaught;

        AudioSource MakeSource(AudioClip clip, bool loop)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.clip = clip;
            source.spatialBlend = 0f;
            source.volume = loop ? 0f : 1f;
            return source;
        }

        AudioClip Clip(GameSound sound) => (int)sound < m_Clips.Length ? m_Clips[(int)sound] : null;

        void PlayHere(GameSound sound, float volume)
        {
            var clip = Clip(sound);
            if (clip != null)
                m_OneShots.PlayOneShot(clip, Mathf.Clamp01(volume) * m_Effects);
        }

        void PlayFrom(GameSound sound, Vector3 anchorPoint, float volume)
        {
            var clip = Clip(sound);
            var anchor = SharedWorldAnchor.Instance;
            if (clip == null || anchor == null)
                return;
            var go = new GameObject($"Sound {sound}");
            go.transform.position = anchor.AnchorToWorld(anchorPoint);
            var source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            // World meters: for a tiny player the board is scaled up by S, so a hand 15 cm away on the table is ~7 m away.
            source.minDistance = 2f;
            source.maxDistance = 60f;
            source.volume = Mathf.Clamp01(volume) * m_Effects;
            source.Play();
            Destroy(go, clip.length + 0.1f);
        }

        void Update()
        {
            var game = HideAndSeekGame.Instance;
            var controller = LocalModeController.Instance;
            var tiny = controller != null && controller.Mode == PlayerMode.Tiny;
            var running = game != null && game.IsRunning;

            Fade(m_MusicSource, running ? m_Music * (tiny ? 1f : m_GiantMusicFactor) : 0f, running ? 0.8f : 0.4f);
            Fade(m_AmbienceSource, tiny ? m_Ambience : 0f, 0.5f);
            PowerUpEnds(tiny, running);

            if (game != null)
                GameMoments(game);
            Pings(tiny);
            GrabMisses(tiny);
        }

        /// <summary>Moves a loop's volume toward <paramref name="target"/> (per second), starting and stopping it as needed.</summary>
        static void Fade(AudioSource source, float target, float speed)
        {
            if (source.clip == null)
                return;
            source.volume = Mathf.MoveTowards(source.volume, target, speed * Time.unscaledDeltaTime);
            if (source.volume > 0.001f && !source.isPlaying)
                source.Play();
            else if (source.volume <= 0.001f && source.isPlaying)
                source.Stop();
        }

        /// <summary>
        /// The "power down" sound when this hider's power runs out (Alan, 8 Dec: one sound on pickup, one at
        /// the end, nothing during the 15 s). Not when it ended because the game ended or the hider was
        /// caught or grew out: those moments have their own sounds.
        /// </summary>
        void PowerUpEnds(bool tiny, bool running)
        {
            var powers = PowerUps.Instance;
            var invisible = powers != null && powers.InvisibleSecondsLeft > 0f;
            var immune = powers != null && powers.ImmuneSecondsLeft > 0f;
            var ended = (m_HadInvisible && !invisible) || (m_HadImmune && !immune);
            if (ended && tiny && running && Time.unscaledTime - m_CaughtAt > 2f)
                Play(GameSound.PowerUpEnd);
            m_HadInvisible = invisible;
            m_HadImmune = immune;
        }

        void GameMoments(HideAndSeekGame game)
        {
            var now = Time.unscaledTime;
            if (game.Round != m_Round)
            {
                m_Round = game.Round;
                m_LastCountdownSecond = -1;
                m_StartPlayed = false;
            }
            if (game.IsCountdown)
            {
                var second = Mathf.CeilToInt(game.SeekStartedAtLocal - now);
                if (second != m_LastCountdownSecond)
                {
                    m_LastCountdownSecond = second;
                    Play(GameSound.CountdownTick);
                }
            }
            else if (game.IsSeeking && !m_StartPlayed)
            {
                m_StartPlayed = true;
                if (now - game.SeekStartedAtLocal < 1f) // not for someone joining mid-game
                    Play(GameSound.GameStart);
            }

            // The last 10 s: a clock ticking faster and faster (once a second down to three a second).
            var left = game.SecondsLeft;
            if (game.IsSeeking && left >= 0f && left <= 10f)
            {
                if (now >= m_NextClockTick)
                {
                    Play(GameSound.ClockTick);
                    m_NextClockTick = now + Mathf.Lerp(1f, 0.33f, 1f - left / 10f);
                }
            }
            else
            {
                m_NextClockTick = 0f;
            }
        }

        void Pings(bool tiny)
        {
            var pings = HiderPings.Instance;
            // Sonar when a ping goes out (counted, not read off the countdown: after the last ping of a
            // game there's no next one to count down to, Task 38).
            var count = pings != null ? pings.PingCount : 0;
            if (count > m_LastPingCount)
                Play(GameSound.PingSonar);
            m_LastPingCount = count;

            var left = pings != null ? pings.SecondsToNextPing : -1f;
            if (left < 0f || left > m_PingWarningSeconds)
                m_WarningPlayed = false;
            else if (tiny && !m_WarningPlayed)
            {
                m_WarningPlayed = true;
                Play(GameSound.PingWarning);
            }
        }

        void OnCaught(TableTopAvatarSync tiny, int giantUserId)
        {
            if (tiny == null)
                return;
            var me = PlayerRegistry.Local;
            if (tiny.IsLocal)
            {
                m_CaughtAt = Time.unscaledTime;
                Play(GameSound.Caught);
            }
            else if (me != null && me.UserId == giantUserId)
            {
                Play(GameSound.Caught);
            }
        }

        /// <summary>
        /// Hiders: a giant's hand that closes (grip from under 0.3 to 0.6 or more) within
        /// <see cref="m_GrabMissRadius"/> of you plays a whoosh from the hand 0.3 s later, unless you were
        /// caught meanwhile (then the catch sound plays instead).
        /// </summary>
        void GrabMisses(bool tiny)
        {
            if (!tiny)
            {
                m_LastGrips.Clear();
                m_PendingWhooshes.Clear();
                return;
            }
            var me = PlayerRegistry.Local;
            if (me == null || !me.HasState)
                return;
            var head = me.State.Head.position;
            foreach (var avatar in PlayerRegistry.All)
            {
                if (avatar == null || avatar.IsLocal || !avatar.HasState || !avatar.State.IsAligned || avatar.State.Mode != PlayerMode.Giant)
                    continue;
                var state = avatar.State;
                var last = m_LastGrips.TryGetValue(avatar.UserId, out var grips) ? grips : Vector2.one;
                if (state.LeftTracked && last.x < 0.3f && state.LeftGrip >= 0.6f && Vector3.Distance(head, state.LeftHand.position) <= m_GrabMissRadius)
                    m_PendingWhooshes.Add((Time.unscaledTime + 0.3f, state.LeftHand.position));
                if (state.RightTracked && last.y < 0.3f && state.RightGrip >= 0.6f && Vector3.Distance(head, state.RightHand.position) <= m_GrabMissRadius)
                    m_PendingWhooshes.Add((Time.unscaledTime + 0.3f, state.RightHand.position));
                m_LastGrips[avatar.UserId] = new Vector2(state.LeftGrip, state.RightGrip);
            }
            for (var i = m_PendingWhooshes.Count - 1; i >= 0; i--)
            {
                var (at, point) = m_PendingWhooshes[i];
                if (Time.unscaledTime < at)
                    continue;
                if (Time.unscaledTime - m_CaughtAt > 0.6f)
                    PlayAtBoardPoint(GameSound.GrabMiss, point);
                m_PendingWhooshes.RemoveAt(i);
            }
        }
    }
}
