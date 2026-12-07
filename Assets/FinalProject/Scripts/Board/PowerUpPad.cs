using System.Collections.Generic;
using FinalProject.Players;
using UnityEngine;

namespace FinalProject.Board
{
    /// <summary>
    /// A power-up spot (Task 30 + 31, design §5.7): the same gray 2 cm disk and 1 cm center as the
    /// launch and teleport pads, placed by hand in the Board Extras prefab. During a game it shows the
    /// power waiting there (Alan's invisibility or immunity picture over it, pink or blue particles
    /// rising); while the spot is taken the icon and particles go and the center turns dark. Outside a
    /// game only the disk shows.
    ///
    /// Visual only: <see cref="PowerUps"/> runs the game (shared state, pickup, powers) and calls
    /// <see cref="Show"/> every frame. A spot's number in that shared state is its place in
    /// <see cref="All"/>, which is in Hierarchy order, so it's the same on every headset built from the
    /// same Board Extras prefab. Sizes are board meters.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PowerUpPad : MonoBehaviour
    {
        /// <summary>Half the lighter 1 cm center, as on the other pads: a hider takes the power by stepping in.</summary>
        public const float CenterRadius = 0.005f;

        static readonly int k_BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly List<PowerUpPad> s_All = new List<PowerUpPad>();
        static bool s_Sorted;

        /// <summary>Every enabled power-up pad, in Hierarchy order (the spot numbers PowerUps sends).</summary>
        public static IReadOnlyList<PowerUpPad> All
        {
            get
            {
                if (!s_Sorted)
                {
                    s_All.Sort((a, b) => PadMath.CompareSiblingPaths(SiblingPath(a.transform), SiblingPath(b.transform)));
                    s_Sorted = true;
                }
                return s_All;
            }
        }

        [Header("Look (set by the pad prefab)")]
        [SerializeField] GameObject m_Icon;
        [SerializeField] Renderer m_IconRenderer;
        [SerializeField] Renderer m_CenterRenderer;
        [SerializeField] ParticleSystem m_Particles;
        [SerializeField] Material m_InvisibilityIcon;
        [SerializeField] Material m_ImmunityIcon;
        [SerializeField] Color m_InvisibilityColor = new Color(0.93f, 0.28f, 0.60f); // as Alan's tokens
        [SerializeField] Color m_ImmunityColor = new Color(0.23f, 0.51f, 0.96f);
        [Tooltip("Center color while the spot is taken (waiting for a new power).")]
        [SerializeField] Color m_TakenColor = new Color(0.36f, 0.39f, 0.47f);

        MaterialPropertyBlock m_Block;
        bool m_HasShown;
        PowerUpKind m_ShownKind;
        bool m_ShownTaken;

        void OnEnable()
        {
            s_All.Add(this);
            s_Sorted = false;
        }

        void OnDisable()
        {
            s_All.Remove(this);
        }

        void Awake() => Show(PowerUpKind.None, false);

        /// <summary>
        /// What the pad shows: <paramref name="kind"/> None = no game (disk only); otherwise the power
        /// waiting here, or, when <paramref name="taken"/>, an empty spot with a dark center.
        /// </summary>
        public void Show(PowerUpKind kind, bool taken)
        {
            if (m_HasShown && kind == m_ShownKind && taken == m_ShownTaken)
                return;
            m_HasShown = true;
            m_ShownKind = kind;
            m_ShownTaken = taken;

            var available = kind != PowerUpKind.None && !taken;
            if (m_Icon != null && m_Icon.activeSelf != available)
                m_Icon.SetActive(available);
            if (available && m_IconRenderer != null)
                m_IconRenderer.sharedMaterial = kind == PowerUpKind.Invisibility ? m_InvisibilityIcon : m_ImmunityIcon;

            if (m_Particles != null)
            {
                var main = m_Particles.main;
                main.startColor = kind == PowerUpKind.Invisibility ? m_InvisibilityColor : m_ImmunityColor;
                var emission = m_Particles.emission;
                emission.enabled = available;
            }

            if (m_CenterRenderer != null)
            {
                if (kind != PowerUpKind.None && taken)
                {
                    m_Block ??= new MaterialPropertyBlock();
                    m_Block.SetColor(k_BaseColorId, m_TakenColor);
                    m_CenterRenderer.SetPropertyBlock(m_Block);
                }
                else
                    m_CenterRenderer.SetPropertyBlock(null);
            }
        }

        static List<int> SiblingPath(Transform t)
        {
            var path = new List<int>();
            for (; t != null; t = t.parent)
                path.Insert(0, t.GetSiblingIndex());
            return path;
        }
    }
}
