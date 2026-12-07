using System.Collections;
using FinalProject.Players;
using Oculus.Interaction;
using Oculus.Interaction.Locomotion;
using UnityEngine;

namespace FinalProject.Board
{
    /// <summary>
    /// Launch pad (Task 31, design §5.8). When this headset's tiny player steps into the pad's 1 cm
    /// center, they fly along an arc to <see cref="m_Target"/> (a child that can be put anywhere) and are
    /// set down there. During the flight their stick movement, jumping and gravity are off and the rig's
    /// comfort vignette (Meta's TunnelingEffect) narrows the view. The flight ignores walls. Growing out
    /// mid-flight (B, or being caught) ends it.
    ///
    /// Nothing is networked: this headset moves its own player, and the avatar sync shows the flight to
    /// everyone else. All sizes are in the pad's own units (board meters), so they scale with the board.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LaunchPad : MonoBehaviour
    {
        const float k_CenterRadius = 0.005f; // the lighter 1 cm center
        const float k_Below = 0.005f;
        const float k_Above = 0.01f;

        [Tooltip("Where the player lands (feet). A child of the pad; move it anywhere.")]
        [SerializeField] Transform m_Target;
        [Tooltip("Seconds from the pad to the target.")]
        [SerializeField, Min(0.1f)] float m_FlightSeconds = 1.5f;
        [Tooltip("How far the top of the flight is above the higher of the pad and the target, in board meters (0.03 = 1.35 m to a tiny player at S = 45).")]
        [SerializeField, Min(0f)] float m_ArcHeight = 0.03f;

        [Header("Comfort vignette")]
        [Tooltip("Field of view left clear by the vignette during the flight, in degrees.")]
        [SerializeField, Range(20f, 180f)] float m_VignetteFov = 70f;
        [Tooltip("Seconds for the vignette to fade in at the start and out at the end.")]
        [SerializeField, Min(0f)] float m_VignetteFadeSeconds = 0.15f;

        bool m_WasInside;
        Coroutine m_Flight;
        LocalModeController m_Player;
        TunnelingEffect m_Vignette;
        LocomotionTunneling m_AutoVignette;

        /// <summary>True while this pad is flying the local player.</summary>
        public bool IsFlying => m_Flight != null;

        void OnDisable()
        {
            if (m_Flight != null)
            {
                StopCoroutine(m_Flight);
                EndFlight();
            }
        }

        void Update()
        {
            var player = LocalModeController.Instance;
            if (player == null || !player.TryGetTinyFeet(out var feet))
            {
                m_WasInside = false;
                return;
            }
            var inside = PadMath.IsInCenter(transform.InverseTransformPoint(feet), k_CenterRadius, k_Below, k_Above);
            if (inside && !m_WasInside && m_Flight == null && m_Target != null)
                m_Flight = StartCoroutine(Fly(player, feet));
            m_WasInside = inside;
        }

        IEnumerator Fly(LocalModeController player, Vector3 start)
        {
            m_Player = player;
            GameSounds.Play(GameSound.LaunchPad); // Task 33 (Alan): a boing on take-off
            player.ModeChanged += OnModeChanged;
            player.SetTinyMovementEnabled(false);
            BeginVignette();

            var end = m_Target.position;
            var arcHeight = m_ArcHeight * transform.lossyScale.y; // board meters → world (the board is scaled up by S)
            var duration = m_FlightSeconds;
            var fade = Mathf.Min(m_VignetteFadeSeconds, duration * 0.5f);
            for (var time = 0f; time < duration; time += Time.deltaTime)
            {
                player.MoveTinyPlayerTo(PadMath.ArcPoint(start, end, arcHeight, time / duration), false);
                SetVignetteAlpha(fade > 0f ? Mathf.Clamp01(Mathf.Min(time, duration - time) / fade) : 1f);
                yield return null;
            }
            player.MoveTinyPlayerTo(end, true);
            EndFlight();
        }

        /// <summary>Leaving tiny mode (growing out, being caught) ends the flight where it is.</summary>
        void OnModeChanged(PlayerMode mode)
        {
            if (mode == PlayerMode.Tiny || m_Flight == null)
                return;
            StopCoroutine(m_Flight);
            EndFlight();
        }

        void EndFlight()
        {
            m_Flight = null;
            EndVignette();
            if (m_Player != null)
            {
                m_Player.ModeChanged -= OnModeChanged;
                if (m_Player.Mode == PlayerMode.Tiny)
                    m_Player.SetTinyMovementEnabled(true);
                m_Player = null;
            }
        }

        // ---- Comfort vignette: the rig's Meta TunnelingEffect, driven by hand during the flight ----

        void BeginVignette()
        {
            // The comfort vignette is the TunnelingEffect next to Meta's LocomotionTunneling
            // (Locomotor/SmoothMovementTunneling on the rig). The rig has a second TunnelingEffect for
            // WallPenetrationTunneling, which switches it off every frame, so don't just take any.
            // LocomotionTunneling would fade the effect out every frame (it only reacts to stick
            // movement), so it is off during the flight and back on afterwards.
            m_AutoVignette = FindAnyObjectByType<LocomotionTunneling>();
            m_Vignette = m_AutoVignette != null ? m_AutoVignette.GetComponent<TunnelingEffect>() : null;
            if (m_Vignette == null)
            {
                Debug.LogWarning("[LaunchPad] No LocomotionTunneling + TunnelingEffect on the rig (Locomotor/SmoothMovementTunneling); flying without the comfort vignette.", this);
                return;
            }
            if (m_AutoVignette != null)
                m_AutoVignette.enabled = false;
            m_Vignette.UseAimingTarget = false;
            m_Vignette.UserFOV = m_VignetteFov;
            m_Vignette.AlphaStrength = 0f;
            m_Vignette.enabled = true;
        }

        void SetVignetteAlpha(float alpha)
        {
            if (m_Vignette != null)
                m_Vignette.AlphaStrength = alpha;
        }

        void EndVignette()
        {
            if (m_Vignette != null)
            {
                m_Vignette.enabled = false;
                m_Vignette.UserFOV = 360f;
                m_Vignette.AlphaStrength = 1f;
                m_Vignette = null;
            }
            if (m_AutoVignette != null)
            {
                m_AutoVignette.enabled = true;
                m_AutoVignette = null;
            }
        }

        void OnDrawGizmosSelected()
        {
            if (m_Target == null)
                return;
            Gizmos.color = new Color(0.235f, 0.94f, 0.43f);
            var start = transform.position;
            var end = m_Target.position;
            var arcHeight = m_ArcHeight * transform.lossyScale.y;
            var previous = start;
            for (var i = 1; i <= 24; i++)
            {
                var point = PadMath.ArcPoint(start, end, arcHeight, i / 24f);
                Gizmos.DrawLine(previous, point);
                previous = point;
            }
            Gizmos.DrawWireSphere(end, 0.003f * transform.lossyScale.y);
        }
    }
}
