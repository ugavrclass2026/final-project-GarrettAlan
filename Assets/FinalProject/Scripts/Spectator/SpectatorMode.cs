using System;
using FinalProject.Anchoring;
using UnityEngine;
using UnityEngine.XR.Management;

namespace FinalProject.Spectator
{
    /// <summary>
    /// Turns this copy of the app into the spectator screen for the demo crowd (Task 35, design §5.11):
    /// a Windows build of the same scene that watches the room instead of playing. Same scene, so every
    /// VelNet scene object (game, power-ups) is the same as on the headsets.
    ///
    /// When spectating, before any other script wakes up: XR is stopped, the headset-only objects
    /// (XR rig, alignment, tiny mode, AR session, debug visuals) are deactivated before their own Awake,
    /// and the spectator camera is switched on. The board's anchor is put at the origin and counts as
    /// aligned, so the board shows and every player's anchor-space pose lands on it. NetworkBootstrap
    /// spawns no avatar, so headsets never see the spectator. The Windows player starts fullscreen at the
    /// monitor's resolution (<see cref="WantsWindowed"/>), F11 switches to a resizable window and back,
    /// Escape quits.
    /// </summary>
    [DefaultExecutionOrder(-32000)]
    [DisallowMultipleComponent]
    public sealed class SpectatorMode : MonoBehaviour
    {
        [Tooltip("Editor only: Play as the spectator screen instead of a headset player. Windows builds always spectate.")]
        [SerializeField] bool m_SpectateInEditor;

        [Tooltip("Headset-only objects switched off when spectating (XR rig, alignment, tiny mode, AR session, debug visuals).")]
        [SerializeField] GameObject[] m_DisableWhenSpectating = new GameObject[0];

        [Tooltip("The spectator camera, inactive in the scene; switched on when spectating.")]
        [SerializeField] GameObject m_SpectatorCamera;

        [Tooltip("Optional. Uses SharedWorldAnchor.Instance if left empty.")]
        [SerializeField] SharedWorldAnchor m_Anchor;

        /// <summary>True on the spectator screen: there is no local player, and the view sees everyone.</summary>
        public static bool IsActive { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => IsActive = false; // in case domain reload is off in the Editor

        /// <summary>
        /// Whether this run is the spectator: a Windows player, or any player started with -spectator;
        /// -player forces a normal player. In the Editor only <paramref name="editorToggle"/> counts (Quest
        /// Link play in the Editor is a headset player).
        /// </summary>
        public static bool ShouldSpectate(RuntimePlatform platform, string[] args, bool editorToggle)
        {
            if (platform == RuntimePlatform.WindowsEditor || platform == RuntimePlatform.OSXEditor ||
                platform == RuntimePlatform.LinuxEditor)
                return editorToggle;
            if (args != null)
            {
                if (Array.IndexOf(args, "-player") >= 0)
                    return false;
                if (Array.IndexOf(args, "-spectator") >= 0)
                    return true;
            }
            return platform == RuntimePlatform.WindowsPlayer;
        }

        void Awake()
        {
            IsActive = ShouldSpectate(Application.platform, Environment.GetCommandLineArgs(), m_SpectateInEditor);
            if (!IsActive)
            {
                if (m_SpectatorCamera != null)
                    m_SpectatorCamera.SetActive(false);
                return;
            }

            Debug.Log("[SpectatorMode] Spectator screen: no XR, no player; watching room from the origin.", this);
            StopXR();
            foreach (var go in m_DisableWhenSpectating)
                if (go != null)
                    go.SetActive(false);
            if (m_SpectatorCamera != null)
                m_SpectatorCamera.SetActive(true);
            Application.runInBackground = true; // keep receiving while the window isn't focused
            if (!Application.isEditor && !WantsWindowed(Environment.GetCommandLineArgs()))
                GoFullscreen();
        }

        /// <summary>
        /// True when the command line asks for a window (-windowed, or Unity's own -screen-fullscreen).
        /// Otherwise the spectator always starts fullscreen at the monitor's resolution, whatever size
        /// Windows remembered from an earlier run (Unity keeps the last window size per app in the registry).
        /// </summary>
        public static bool WantsWindowed(string[] args) =>
            args != null && (Array.IndexOf(args, "-windowed") >= 0 || Array.IndexOf(args, "-screen-fullscreen") >= 0);

        static void GoFullscreen()
        {
            var display = Display.main;
            Screen.SetResolution(display.systemWidth, display.systemHeight, FullScreenMode.FullScreenWindow);
        }

        /// <summary>F11: fullscreen (monitor resolution) ↔ a resizable window at 3/4 of the monitor.</summary>
        static void ToggleFullscreen()
        {
            if (Screen.fullScreenMode == FullScreenMode.Windowed)
            {
                GoFullscreen();
                return;
            }
            var display = Display.main;
            Screen.SetResolution(display.systemWidth * 3 / 4, display.systemHeight * 3 / 4, FullScreenMode.Windowed);
        }

        void Start()
        {
            if (!IsActive)
                return;
            var anchor = m_Anchor != null ? m_Anchor : SharedWorldAnchor.Instance;
            if (anchor != null)
                anchor.SetAlignedPose(Pose.identity);
            else
                Debug.LogError("[SpectatorMode] No SharedWorldAnchor; the board can't be shown.", this);
        }

        void Update()
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (!IsActive || Application.isEditor || keyboard == null)
                return;
            if (keyboard.escapeKey.wasPressedThisFrame)
                Application.Quit();
            if (keyboard.f11Key.wasPressedThisFrame)
                ToggleFullscreen();
        }

        void OnDestroy()
        {
            IsActive = false;
        }

        static void StopXR()
        {
            var manager = XRGeneralSettings.Instance != null ? XRGeneralSettings.Instance.Manager : null;
            if (manager == null || manager.activeLoader == null)
                return;
            manager.StopSubsystems();
            manager.DeinitializeLoader();
            Debug.Log("[SpectatorMode] Stopped XR.");
        }
    }
}
