using System.Collections.Generic;
using FinalProject.Players;
using UnityEngine;

namespace FinalProject.Board
{
    /// <summary>
    /// Teleport pad (Task 31, design §5.8). When this headset's tiny player steps into the pad's 1 cm
    /// center, they move at once (no effect) to the center of another teleport pad, picked at random
    /// from <see cref="All"/>. The pad they arrive at turns off for <see cref="m_CooldownSeconds"/>
    /// (particles stop, icon and center gray) so they can't bounce straight back. Pads fire only when the player
    /// steps in, never while they stand there.
    ///
    /// Nothing is networked: this headset moves its own player and runs its own cooldowns; the avatar
    /// sync shows the jump to everyone else. Sizes are in the pad's own units (board meters).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TeleportPad : MonoBehaviour
    {
        const float k_CenterRadius = 0.005f; // the lighter 1 cm center
        const float k_Below = 0.005f;
        const float k_Above = 0.01f;

        static readonly List<TeleportPad> s_All = new List<TeleportPad>();

        /// <summary>Every enabled teleport pad in the scene.</summary>
        public static IReadOnlyList<TeleportPad> All => s_All;

        [Tooltip("Seconds this pad stays off after a player arrives on it.")]
        [SerializeField, Min(0f)] float m_CooldownSeconds = 15f;

        [Header("Look (set by the pad prefab)")]
        [SerializeField] PadIcon m_Icon;
        [SerializeField] PadCenter m_Center;
        [SerializeField] ParticleSystem m_Particles;

        bool m_WasInside;
        float m_CooldownEnd = float.NegativeInfinity;
        bool m_ShownCooling;

        /// <summary>True while the pad is off after a player arrived on it.</summary>
        public bool IsCoolingDown => Time.time < m_CooldownEnd;

        void OnEnable() => s_All.Add(this);

        void OnDisable() => s_All.Remove(this);

        void Update()
        {
            ShowCooldown(IsCoolingDown);

            var player = LocalModeController.Instance;
            if (player == null || !player.TryGetTinyFeet(out var feet))
            {
                m_WasInside = false;
                return;
            }
            var inside = PadMath.IsInCenter(transform.InverseTransformPoint(feet), k_CenterRadius, k_Below, k_Above);
            var entered = inside && !m_WasInside;
            m_WasInside = inside;
            if (!entered || IsCoolingDown)
                return;

            var index = PadMath.PickOther(s_All.Count, s_All.IndexOf(this), Random.value);
            if (index < 0)
                return; // no other pad
            var destination = s_All[index];
            player.MoveTinyPlayerTo(destination.transform.position, true);
            GameSounds.Play(GameSound.TeleportPad); // Task 33 (Alan): a whoosh-pop on arrival
            destination.Arrive();
        }

        /// <summary>The player just landed here: count them as inside (so this pad doesn't fire) and start the cooldown.</summary>
        void Arrive()
        {
            m_WasInside = true;
            m_CooldownEnd = Time.time + m_CooldownSeconds;
            ShowCooldown(true);
        }

        void ShowCooldown(bool cooling)
        {
            if (cooling == m_ShownCooling)
                return;
            m_ShownCooling = cooling;
            if (m_Icon != null)
                m_Icon.SetDimmed(cooling);
            if (m_Center != null)
                m_Center.SetOff(cooling);
            if (m_Particles != null)
            {
                var emission = m_Particles.emission;
                emission.enabled = !cooling;
            }
        }
    }
}
