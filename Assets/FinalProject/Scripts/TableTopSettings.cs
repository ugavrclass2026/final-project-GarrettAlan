using UnityEngine;

namespace FinalProject
{
    /// <summary>
    /// Tunable values shared by the whole Table Top Scene, in one asset so values tuned on a headset
    /// (scale, comfort speeds, send rates) live in one place and survive scene rebuilds. The asset is
    /// Assets/FinalProject/Resources/TableTopSettings.asset, created by the scene builder if missing
    /// and never overwritten by it. The board's own size comes from the city model (Board.BoardDimensions, 1.25 x 0.85 m).
    /// </summary>
    [CreateAssetMenu(menuName = "Final Project/Table Top Settings", fileName = ResourceName)]
    public sealed class TableTopSettings : ScriptableObject
    {
        public const string ResourceName = "TableTopSettings";

        [Tooltip("Miniature ratio S: tiny players see the board scaled up by this (design §5.1). Lock after the headset test (Task 8).")]
        [Range(40f, 50f)] public float Scale = 45f;

        [Tooltip("Anchor-space meters. Radius of a tiny avatar's ground ring and of a giant's grab-a-tiny-player check.")]
        public float PickRadius = 0.03f;

        [Tooltip("How long the grow button must be held (seconds).")]
        public float GrowHoldSeconds = 1f;

        [Tooltip("Tiny-mode joystick speed in meters per second at human scale, on the ground and (with air control) in the air. Applied every frame while tiny, so it can be tuned in Play mode.")]
        public float TinyMoveSpeed = 5f;

        [Tooltip("Tiny-mode steering in the air (per second): how fast the horizontal velocity turns toward the stick direction at TinyMoveSpeed while jumping or falling. 0 = no steering in the air (Meta's default: the stick does nothing off the ground).")]
        public float TinyAirControl = 8f;

        [Tooltip("Tiny-mode step height (m): Meta's CharacterController.MaxStep while tiny. Must stay below the capsule radius (0.25): an upright capsule touches a wall at radius height, so a higher value makes every wall a 'step' and Meta's step climb throws away the slide along it (players stick to walls). 0.2 still climbs the 0.15 m curbs.")]
        public float TinyMaxStep = 0.2f;

        [Tooltip("Tiny-mode ground snap (m): after a stick move that left the ground (not a jump), the player is put back on ground up to this far below, so they walk down ramps, stairs and curbs instead of running off the top and falling. Meta's locomotor only snaps after head movement. 0 = off.")]
        public float TinyGroundSnap = 0.2f;
        [Tooltip("Tiny-mode snap-turn angle (degrees).")]
        public float SnapTurnDegrees = 45f;

        [Tooltip("How often each player's avatar state is sent (Hz).")]
        public float AvatarSendRateHz = 30f;

        [Tooltip("How often a roof's pose is sent while it is moving (Hz). Roofs at rest send nothing.")]
        public float RoofSendRateHz = 30f;

        [Tooltip("Fade to/from black when shrinking or growing (seconds).")]
        public float FadeSeconds = 0.25f;

        [Header("Hide and seek (Task 26)")]
        [Tooltip("After a giant starts a game, this many seconds of countdown before seeking starts: hiders are invisible to giants, nobody can be caught, no pings.")]
        public float GameCountdownSeconds = 10f;

        [Tooltip("How long the giant has to catch everyone, in seconds after the countdown (Task 29). Hiders still hiding when it runs out win. 0 = no time limit.")]
        public float GameDurationSeconds = 120f;

        [Tooltip("During a game, giants see a marker where each hider was, refreshed this often (seconds). 0 = no pings. 10 since 8 Dec 2026, inside the window below (Task 38; was 15 all game).")]
        public float HiderPingSeconds = 10f;

        [Tooltip("Pings go out only in the last this-many seconds of a timed game (Task 38): with 120 s, 30 and a 10 s interval, at 0:30, 0:20 and 0:10 left. 0 = pings all game.")]
        public float HiderPingWindowSeconds = 30f;

        [Tooltip("Tiny players' screen edges start to darken when a giant's hand or head is this close, in table meters (Task 32). 0.15 = 15 cm on the table, about 6.75 m at tiny size.")]
        public float GiantNearDistance = 0.15f;

        [Tooltip("At this distance or closer (table meters) the darkening is strongest (Task 32).")]
        public float GiantNearFullDistance = 0.03f;

        [Tooltip("How dark the edges get at most, 0 to 1 (Task 32).")]
        [Range(0f, 1f)] public float GiantNearDarkness = 0.9f;

        [Tooltip("How long a power-up (invisibility or immunity) lasts after a hider takes its token, in seconds (Task 30).")]
        public float PowerUpSeconds = 15f;

        [Tooltip("After a token is taken, a new random token appears on that spot this many seconds later (Task 30).")]
        public float PowerUpRespawnSeconds = 20f;

        [Tooltip("During a game, giants don't see hiders' live avatars, only the pings. Off = live avatars and pings.")]
        public bool HideHidersFromGiants = false;

        [Header("Hand cutaway (Task 28)")]
        [Tooltip("Table meters. On a giant's headset, towers (with their roofs and balconies) and bridges within this distance of the point HandCutawayForward in front of each palm are hidden, so the giant sees inside: a hole opens as the hand nears a wall and reaches this radius once that point touches it. 0 = off.")]
        [Min(0f)] public float HandCutawayRadius = 0.10f;

        [Tooltip("Table meters. How far in front of the palm (along the hand's or controller's pointing direction) each hole is centered.")]
        public float HandCutawayForward = 0.08f;

        [Tooltip("Table meters. Width of the faded (dithered) rim at the outside of each hole; the rest of the hole is fully open. Capped at HandCutawayRadius.")]
        [Min(0f)] public float HandCutawayEdge = 0.03f;

        static TableTopSettings s_Instance;

        /// <summary>The settings asset from Resources, or defaults (with a warning) if it is missing.</summary>
        public static TableTopSettings Instance
        {
            get
            {
                if (s_Instance != null)
                    return s_Instance;
                s_Instance = Resources.Load<TableTopSettings>(ResourceName);
                if (s_Instance == null)
                {
                    Debug.LogWarning($"[TableTopSettings] No Resources/{ResourceName} asset found; using defaults. Rebuild the FinalProject scene to create it.");
                    s_Instance = CreateInstance<TableTopSettings>();
                    s_Instance.hideFlags = HideFlags.DontSave;
                }
                return s_Instance;
            }
        }
    }
}
