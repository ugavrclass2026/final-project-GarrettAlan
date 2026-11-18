using System;
using UnityEngine;

namespace FinalProject.Anchoring
{
    /// <summary>
    /// Stand-in for the camera detector in the Editor (Play mode, XR Device Simulator, Quest Link),
    /// where passthrough camera images aren't available. Each entry is a scene transform pretending to
    /// be a printed tag, using the same pose convention as real detections (transform.up = out of the
    /// paper, transform.forward = toward the tag's top edge). Lets the whole alignment flow, the debug
    /// view, and later the networking be tested without a headset build.
    /// </summary>
    public sealed class SimulatedTagSource : TagObservationSource
    {
        [Serializable]
        public struct SimulatedTag
        {
            public int id;
            public Transform transform;
        }

        [SerializeField] SimulatedTag[] m_Tags = Array.Empty<SimulatedTag>();

        [Tooltip("Edge length reported for the simulated tags, in meters.")]
        [SerializeField] float m_TagSizeMeters = 0.10f;

        [Tooltip("Random position noise per observation (meters), to exercise the averaging.")]
        [SerializeField] float m_PositionNoise = 0.002f;

        [Tooltip("Observations per second.")]
        [SerializeField, Range(1, 60)] int m_Rate = 15;

        public enum Mode
        {
            /// <summary>Editor only, and only when no XR headset is active (desktop / XR Device Simulator).</summary>
            EditorWithoutHeadset,
            /// <summary>Editor, even with a headset on over Quest Link. The anchor lands on these fake tags, not the printed ones.</summary>
            EditorAlways,
            /// <summary>Everywhere, including player builds (for example a desktop test client).</summary>
            Always,
            Off,
        }

        [Tooltip("When to stand in for the camera. Over Quest Link the real tags can't be seen (no camera images), so by default the simulation is off whenever a headset is active rather than silently aligning to fake tags.")]
        [SerializeField] Mode m_Mode = Mode.EditorWithoutHeadset;

        float m_NextTime;

        public override bool IsSupported => m_Mode switch
        {
            Mode.EditorWithoutHeadset => Application.isEditor && !UnityEngine.XR.XRSettings.isDeviceActive,
            Mode.EditorAlways => Application.isEditor,
            Mode.Always => true,
            _ => false,
        };

        public override bool IsSimulation => true;

        public override string StatusText => !IsSupported ? "Simulated tags: off"
            : IsRunning ? "Simulated tags: emitting (FAKE positions)" : "Simulated tags: stopped";

        void Update()
        {
            if (!IsRunning || !IsSupported || Time.unscaledTime < m_NextTime)
                return;
            m_NextTime = Time.unscaledTime + 1f / m_Rate;

            foreach (var tag in m_Tags)
            {
                if (tag.transform == null || !tag.transform.gameObject.activeInHierarchy)
                    continue;
                var position = tag.transform.position + UnityEngine.Random.insideUnitSphere * m_PositionNoise;
                RaiseTagObserved(new TagObservation(tag.id, new Pose(position, tag.transform.rotation),
                    m_TagSizeMeters, 0f, Time.unscaledTime, isSimulated: true));
            }
        }
    }
}
