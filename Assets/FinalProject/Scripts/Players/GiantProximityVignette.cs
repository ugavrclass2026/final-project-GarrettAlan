using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FinalProject.Players
{
    /// <summary>
    /// "A giant is near" for tiny players (Task 32, design §5.7), like Hello Neighbor when the neighbor
    /// is close: the edges of the view darken and close in as a giant's hand or head comes within
    /// <see cref="TableTopSettings.GiantNearDistance"/> (15 cm on the table, about 6.75 m at tiny size),
    /// strongest at <see cref="TableTopSettings.GiantNearFullDistance"/>. It eases in and out so it
    /// never flickers. Only while this headset is tiny; giants never see it.
    ///
    /// Heartbeat (Task 32, after the first look): the effect beats like a heart, "lub" then a softer
    /// "dub", from <see cref="m_SlowBeatsPerMinute"/> at the edge of the distance to
    /// <see cref="m_FastBeatsPerMinute"/> when the giant is on top of you. Each beat squeezes the clear
    /// circle in and thumps both controllers, stronger the closer the giant is. (A thump sound was tried
    /// and removed the same evening: the team didn't like it.)
    ///
    /// Drawn like <see cref="ScreenFader"/>: a quad in front of the camera with the
    /// "FinalProject/Vignette" material (an asset made by the scene builder, so the shader is in the
    /// build), just under the fade.
    ///
    /// Editor: hold N to preview the full effect (as if a giant's hand were on top of you), in any mode.
    /// </summary>
    public sealed class GiantProximityVignette : MonoBehaviour
    {
        static readonly int k_ColorId = Shader.PropertyToID("_Color");
        static readonly int k_InnerId = Shader.PropertyToID("_Inner");
        static readonly int k_OuterId = Shader.PropertyToID("_Outer");

        [Tooltip("The camera to cover (the rig's CenterEyeAnchor). Defaults to the main camera.")]
        [SerializeField] Camera m_Camera;
        [Tooltip("Material using the 'FinalProject/Vignette' shader (set by the scene builder).")]
        [SerializeField] Material m_Material;
        [SerializeField] LocalModeController m_ModeController;

        [Header("Shape (tangent of the angle from straight ahead: 1 = 45°)")]
        [Tooltip("Clear radius when a giant is just inside the distance: past the edge of the view, so it starts invisible.")]
        [SerializeField] float m_InnerFar = 1.6f;
        [Tooltip("Clear radius when a giant is as close as it gets: a small circle in the middle stays clear.")]
        [SerializeField] float m_InnerNear = 0.35f;
        [Tooltip("How soft the edge is (added to the clear radius).")]
        [SerializeField] float m_Softness = 0.7f;
        [Tooltip("How fast it closes in and opens again (fraction of the full effect per second).")]
        [SerializeField] float m_EaseSpeed = 2.5f;

        [Header("Heartbeat")]
        [SerializeField] float m_SlowBeatsPerMinute = 70f;
        [SerializeField] float m_FastBeatsPerMinute = 150f;
        [Tooltip("Seconds from the 'lub' to the softer 'dub' of each beat.")]
        [SerializeField] float m_DubDelay = 0.2f;
        [Tooltip("How far each beat squeezes the clear circle in at full strength (same units as the shape).")]
        [SerializeField] float m_PulseSqueeze = 0.35f;
        [Tooltip("Controller thump strength when the giant is on top of you (0 = no buzz).")]
        [SerializeField, Range(0f, 1f)] float m_MaxHaptic = 0.8f;

        /// <summary>0 = no vignette, 1 = a giant is as close as it gets.</summary>
        public float Intensity { get; private set; }

        Material m_Instance;
        GameObject m_Quad;
        float m_BeatPhase = 0.9f; // the first beat comes quickly once a giant is near
        float m_LastBeatTime = -10f;
        bool m_DubDone = true;

        void Awake()
        {
            if (m_Camera == null)
                m_Camera = Camera.main;
            if (m_ModeController == null)
                m_ModeController = FindAnyObjectByType<LocalModeController>();
            if (m_Material == null || m_Camera == null)
            {
                Debug.LogError("[GiantProximityVignette] Needs a camera and the Vignette material; no giant-near effect.", this);
                enabled = false;
                return;
            }

            m_Instance = new Material(m_Material);
            m_Quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            m_Quad.name = "Giant Near Vignette";
            Destroy(m_Quad.GetComponent<Collider>());
            m_Quad.transform.SetParent(m_Camera.transform, false);
            // As ScreenFader: just past the near clip plane, 8x as wide as its distance (the shader relies on it).
            var distance = Mathf.Max(m_Camera.nearClipPlane * 1.5f, 0.05f);
            m_Quad.transform.localPosition = new Vector3(0f, 0f, distance);
            m_Quad.transform.localScale = Vector3.one * distance * 8f;
            var quadRenderer = m_Quad.GetComponent<MeshRenderer>();
            quadRenderer.sharedMaterial = m_Instance;
            quadRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            quadRenderer.receiveShadows = false;
            m_Quad.SetActive(false);
        }

        void OnDestroy()
        {
            if (m_Instance != null)
                Destroy(m_Instance);
        }

        void Update()
        {
            var target = TargetIntensity();
            Intensity = Mathf.MoveTowards(Intensity, target, m_EaseSpeed * Time.unscaledDeltaTime);
            var show = Intensity > 0.001f;
            if (m_Quad.activeSelf != show)
                m_Quad.SetActive(show);
            if (!show)
            {
                m_BeatPhase = 0.9f;
                return;
            }

            var eased = Mathf.SmoothStep(0f, 1f, Intensity);
            var pulse = Heartbeat(eased);
            var inner = Mathf.Max(0.05f, Mathf.Lerp(m_InnerFar, m_InnerNear, eased) - m_PulseSqueeze * Mathf.Lerp(0.5f, 1f, eased) * pulse);
            var color = Color.black;
            color.a = Mathf.Clamp01(TableTopSettings.Instance.GiantNearDarkness) * Mathf.Lerp(0.8f, 1f, pulse);
            m_Instance.SetColor(k_ColorId, color);
            m_Instance.SetFloat(k_InnerId, inner);
            m_Instance.SetFloat(k_OuterId, inner + m_Softness);
        }

        /// <summary>
        /// Advances the heartbeat clock (faster the closer the giant), fires the lub and the dub (a
        /// controller thump each), and returns the pulse shape now: 1 at a lub, about 0.6 at a dub, decaying between.
        /// </summary>
        float Heartbeat(float eased)
        {
            var now = Time.unscaledTime;
            var beatsPerMinute = Mathf.Lerp(m_SlowBeatsPerMinute, m_FastBeatsPerMinute, eased);
            m_BeatPhase += Time.unscaledDeltaTime * beatsPerMinute / 60f;
            if (m_BeatPhase >= 1f)
            {
                m_BeatPhase -= Mathf.Floor(m_BeatPhase);
                m_LastBeatTime = now;
                m_DubDone = false;
                Thump(eased, 1f);
            }
            var since = now - m_LastBeatTime;
            if (!m_DubDone && since >= m_DubDelay)
            {
                m_DubDone = true;
                Thump(eased, 0.6f);
            }
            var pulse = Mathf.Exp(-since / 0.08f);
            if (since >= m_DubDelay)
                pulse += 0.6f * Mathf.Exp(-(since - m_DubDelay) / 0.08f);
            return Mathf.Clamp01(pulse);
        }

        void Thump(float eased, float strength)
        {
            if (m_MaxHaptic > 0f)
                StartCoroutine(Buzz(m_MaxHaptic * Mathf.Lerp(0.35f, 1f, eased) * strength, 0.07f));
        }

        static IEnumerator Buzz(float amplitude, float seconds)
        {
            OVRInput.SetControllerVibration(0.5f, amplitude, OVRInput.Controller.LTouch);
            OVRInput.SetControllerVibration(0.5f, amplitude, OVRInput.Controller.RTouch);
            yield return new WaitForSecondsRealtime(seconds);
            OVRInput.SetControllerVibration(0f, 0f, OVRInput.Controller.LTouch);
            OVRInput.SetControllerVibration(0f, 0f, OVRInput.Controller.RTouch);
        }

        /// <summary>How close the nearest giant's head or tracked hand is, as 0 (at the distance or farther) to 1 (at the full distance or closer).</summary>
        float TargetIntensity()
        {
#if UNITY_EDITOR
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.nKey.isPressed)
                return 1f; // preview without a second player
#endif
            if (m_ModeController == null || m_ModeController.Mode != PlayerMode.Tiny)
                return 0f;
            var me = PlayerRegistry.Local;
            if (me == null || !me.HasState)
                return 0f;
            var settings = TableTopSettings.Instance;
            var far = Mathf.Max(0.001f, settings.GiantNearDistance);
            var near = Mathf.Clamp(settings.GiantNearFullDistance, 0f, far - 0.0005f);
            var head = me.State.Head.position; // anchor space: table meters

            var nearest = float.PositiveInfinity;
            foreach (var avatar in PlayerRegistry.All)
            {
                if (avatar == null || avatar.IsLocal || !avatar.HasState)
                    continue;
                var state = avatar.State;
                if (!state.IsAligned || state.Mode != PlayerMode.Giant)
                    continue;
                nearest = Mathf.Min(nearest, Vector3.Distance(head, state.Head.position));
                if (state.LeftTracked)
                    nearest = Mathf.Min(nearest, Vector3.Distance(head, state.LeftHand.position));
                if (state.RightTracked)
                    nearest = Mathf.Min(nearest, Vector3.Distance(head, state.RightHand.position));
            }
            return nearest >= far ? 0f : Mathf.Clamp01((far - nearest) / (far - near));
        }
    }
}
