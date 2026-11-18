using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FinalProject.Anchoring
{
    /// <summary>
    /// Aligns the <see cref="SharedWorldAnchor"/> to two AprilTags on the table (design §5.2).
    ///
    /// Why two tags and not one tag's orientation: a single tag's rotation is the noisiest part of
    /// its pose (a few degrees of yaw error is several centimeters at the far side of the board).
    /// Two positions half a meter apart give yaw to well under a degree, and the anchor's tilt comes
    /// from gravity, which tracking already knows precisely; the table is assumed level.
    ///
    /// Flow: collect samples of each tag (only while the head is fairly still, because the camera
    /// image and the head pose aren't captured at exactly the same instant), reject outliers,
    /// average, compute the anchor pose, apply it, then stop the camera work. Re-align runs the same
    /// flow again; the old alignment stays in place until the new one is ready.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class AprilTagAnchorAligner : MonoBehaviour
    {
        public enum AlignmentState
        {
            Idle,
            Collecting,
            Aligned,
        }

        [Header("References")]
        [SerializeField] SharedWorldAnchor m_Anchor;

        [Tooltip("Tag sources to listen to. Leave empty to use every source on this GameObject and its children.")]
        [SerializeField] TagObservationSource[] m_Sources = Array.Empty<TagObservationSource>();

        [Tooltip("Head transform used for the stillness check. Defaults to the main camera.")]
        [SerializeField] Transform m_Head;

        [Header("Tag layout")]
        [Tooltip("Tag at one corner of the board. The anchor's +Z points from this tag toward tag B.")]
        [SerializeField] int m_TagIdA = 0;
        [SerializeField] int m_TagIdB = 1;

        [Tooltip("Extra yaw applied to the anchor after aligning +Z with A->B. Use it to line the anchor's axes up with the board's edges (for example 45 for tags on opposite corners of a square board).")]
        [SerializeField] float m_YawOffsetDegrees = 0f;

        [Header("Sampling")]
        [SerializeField, Range(5, 120)] int m_SamplesPerTag = 30;

        [Tooltip("Samples are discarded while the head turns faster than this (degrees per second).")]
        [SerializeField] float m_MaxHeadAngularSpeed = 30f;

        [Tooltip("Samples are discarded while the head moves faster than this (meters per second).")]
        [SerializeField] float m_MaxHeadLinearSpeed = 0.3f;

        [Tooltip("How long after fast head motion samples stay discarded (covers camera latency + processing).")]
        [SerializeField] float m_HeadMotionCooldown = 0.25f;

        [Tooltip("Samples farther than this from the median position are treated as outliers (meters).")]
        [SerializeField] float m_OutlierDistance = 0.02f;

        [Tooltip("Reject an alignment whose tags are closer together than this horizontally (meters).")]
        [SerializeField] float m_MinTagSeparation = 0.15f;

        [Header("Behaviour")]
        [SerializeField] bool m_AlignOnStart = true;

        [Tooltip("Stop the tag sources once aligned. Saves CPU/battery and stops jitter when hands cover the tags.")]
        [SerializeField] bool m_StopSourcesWhenAligned = true;

        [Tooltip("Starts a re-align when performed.")]
        [SerializeField] InputActionProperty m_RealignAction;

        public AlignmentState State { get; private set; } = AlignmentState.Idle;
        public SharedWorldAnchor Anchor => m_Anchor;
        public int TagIdA => m_TagIdA;
        public int TagIdB => m_TagIdB;
        public int SamplesPerTag => m_SamplesPerTag;
        public IReadOnlyList<TagObservationSource> Sources => m_Sources;

        /// <summary>True when recent head motion is fast enough that samples are being discarded.</summary>
        public bool IsHeadMovingTooFast => Time.unscaledTime - m_LastFastMotionTime < m_HeadMotionCooldown;

        /// <summary>True if the current alignment used simulated (made-up) tag poses rather than camera detections.</summary>
        public bool AlignedToSimulatedTags { get; private set; }

        /// <summary>False when no tag source can run here (for example the Editor over Quest Link, which has no camera images).</summary>
        public bool HasSupportedSource { get; private set; }

        /// <summary>Averaged tag poses that produced the current alignment.</summary>
        public Pose AlignedTagPoseA { get; private set; }
        public Pose AlignedTagPoseB { get; private set; }

        /// <summary>Raised whenever <see cref="State"/> changes.</summary>
        public event Action<AprilTagAnchorAligner> StateChanged;

        readonly Dictionary<int, List<Pose>> m_Samples = new Dictionary<int, List<Pose>>();
        readonly Dictionary<int, TagObservation> m_LatestObservations = new Dictionary<int, TagObservation>();
        Pose m_PreviousHeadPose;
        bool m_HasPreviousHeadPose;
        float m_LastFastMotionTime = float.NegativeInfinity;
        bool m_CollectedSimulatedSamples;

        void Awake()
        {
            if (m_Sources == null || m_Sources.Length == 0)
                m_Sources = GetComponentsInChildren<TagObservationSource>(true);
            if (m_Anchor == null)
                m_Anchor = FindAnyObjectByType<SharedWorldAnchor>();
            m_Samples[m_TagIdA] = new List<Pose>(m_SamplesPerTag);
            m_Samples[m_TagIdB] = new List<Pose>(m_SamplesPerTag);

            // Default re-align bindings if none were set in the Inspector:
            // left controller menu button on the headset, F5 in the Editor.
            var action = m_RealignAction.action;
            if (action == null || action.bindings.Count == 0)
            {
                action = new InputAction("Realign Anchor", InputActionType.Button);
                action.AddBinding("<XRController>{LeftHand}/{MenuButton}");
                action.AddBinding("<Keyboard>/f5");
                m_RealignAction = new InputActionProperty(action);
            }
        }

        void OnEnable()
        {
            foreach (var source in m_Sources)
                if (source != null)
                    source.TagObserved += OnTagObserved;

            if (m_RealignAction.action != null)
            {
                m_RealignAction.action.performed += OnRealignPerformed;
                m_RealignAction.action.Enable();
            }
        }

        void OnDisable()
        {
            foreach (var source in m_Sources)
                if (source != null)
                    source.TagObserved -= OnTagObserved;

            if (m_RealignAction.action != null)
            {
                m_RealignAction.action.performed -= OnRealignPerformed;
                // Only disable actions this component owns; referenced project-wide actions stay as they were.
                if (m_RealignAction.reference == null)
                    m_RealignAction.action.Disable();
            }
        }

        void Start()
        {
            if (m_Head == null && Camera.main != null)
                m_Head = Camera.main.transform;
            if (m_AlignOnStart)
                BeginAlignment();
        }

        void Update()
        {
            TrackHeadMotion();
            ReactToSourceAvailabilityChanges();
        }

        /// <summary>
        /// Source availability can change after startup: over Quest Link the headset's XR session only
        /// becomes active a few seconds in, which turns the Editor simulation off. Fake data must never
        /// outlive that, so drop simulated samples, or a simulated alignment, as soon as no simulation
        /// source can run any more.
        /// </summary>
        void ReactToSourceAvailabilityChanges()
        {
            if (State == AlignmentState.Collecting)
            {
                var anySupported = false;
                var simulationSupported = false;
                foreach (var source in m_Sources)
                {
                    if (source == null)
                        continue;
                    var supported = source.IsSupported;
                    source.SetRunning(supported);
                    anySupported |= supported;
                    simulationSupported |= supported && source.IsSimulation;
                }
                if (anySupported != HasSupportedSource && !anySupported)
                    Debug.LogWarning("[AprilTagAnchorAligner] No tag source can run here any more. Real tag detection needs a headset (Android) build: Quest Link gives no camera images.", this);
                HasSupportedSource = anySupported;

                if (m_CollectedSimulatedSamples && !simulationSupported)
                {
                    foreach (var list in m_Samples.Values)
                        list.Clear();
                    m_LatestObservations.Clear();
                    m_CollectedSimulatedSamples = false;
                }
            }
            else if (State == AlignmentState.Aligned && AlignedToSimulatedTags && !AnySimulationSupported())
            {
                Debug.Log("[AprilTagAnchorAligner] A headset became active; discarding the simulated alignment.", this);
                AlignedToSimulatedTags = false;
                m_Anchor.ClearAlignment();
                BeginAlignment();
            }
        }

        bool AnySimulationSupported()
        {
            foreach (var source in m_Sources)
                if (source != null && source.IsSimulation && source.IsSupported)
                    return true;
            return false;
        }

        /// <summary>Starts (or restarts) collecting tag samples. The current alignment is kept until the new one is ready.</summary>
        public void BeginAlignment()
        {
            if (m_Anchor == null)
            {
                Debug.LogError("[AprilTagAnchorAligner] No SharedWorldAnchor to align.", this);
                return;
            }

            foreach (var list in m_Samples.Values)
                list.Clear();
            m_LatestObservations.Clear();

            var anySupported = false;
            foreach (var source in m_Sources)
            {
                if (source == null)
                    continue;
                source.SetRunning(source.IsSupported);
                anySupported |= source.IsSupported;
            }
            HasSupportedSource = anySupported;
            m_CollectedSimulatedSamples = false;
            if (!anySupported)
                Debug.LogWarning("[AprilTagAnchorAligner] No tag source can run here, so alignment can't complete. Real tag detection needs a headset (Android) build: Quest Link gives no camera images.", this);

            SetState(AlignmentState.Collecting);
        }

        /// <summary>Stops collecting without changing the current alignment.</summary>
        public void CancelAlignment()
        {
            StopSources();
            SetState(m_Anchor != null && m_Anchor.IsAligned ? AlignmentState.Aligned : AlignmentState.Idle);
        }

        public int GetSampleCount(int tagId) => m_Samples.TryGetValue(tagId, out var list) ? list.Count : 0;

        /// <summary>Most recent raw sighting of a tag since alignment started (for debug display).</summary>
        public bool TryGetLatestObservation(int tagId, out TagObservation observation) =>
            m_LatestObservations.TryGetValue(tagId, out observation);

        void OnRealignPerformed(InputAction.CallbackContext _) => BeginAlignment();

        void OnTagObserved(TagObservation observation)
        {
            if (State != AlignmentState.Collecting)
                return;
            if (!m_Samples.TryGetValue(observation.Id, out var samples))
                return; // Not one of our anchor tags.

            m_LatestObservations[observation.Id] = observation;

            if (IsHeadMovingTooFast || samples.Count >= m_SamplesPerTag)
                return;

            samples.Add(observation.WorldPose);
            m_CollectedSimulatedSamples |= observation.IsSimulated;

            if (GetSampleCount(m_TagIdA) >= m_SamplesPerTag && GetSampleCount(m_TagIdB) >= m_SamplesPerTag)
                CompleteAlignment();
        }

        void CompleteAlignment()
        {
            var tagA = RobustAverage(m_Samples[m_TagIdA], m_TagIdA);
            var tagB = RobustAverage(m_Samples[m_TagIdB], m_TagIdB);

            var up = Vector3.up; // Gravity: XR tracking space is gravity-aligned on Quest.
            var horizontal = Vector3.ProjectOnPlane(tagB.position - tagA.position, up);
            if (horizontal.magnitude < m_MinTagSeparation)
            {
                Debug.LogWarning($"[AprilTagAnchorAligner] Tags {m_TagIdA} and {m_TagIdB} are only {horizontal.magnitude:F3} m apart; expected at least {m_MinTagSeparation} m. Collecting again.", this);
                foreach (var list in m_Samples.Values)
                    list.Clear();
                return;
            }

            var heightDifference = Mathf.Abs(tagB.position.y - tagA.position.y);
            if (heightDifference > 0.03f)
                Debug.LogWarning($"[AprilTagAnchorAligner] Tags differ in height by {heightDifference:F3} m. The table may not be level or a detection is off.", this);

            var rotation = Quaternion.LookRotation(horizontal.normalized, up) * Quaternion.Euler(0f, m_YawOffsetDegrees, 0f);
            var position = (tagA.position + tagB.position) * 0.5f;

            AlignedTagPoseA = tagA;
            AlignedTagPoseB = tagB;
            AlignedToSimulatedTags = m_CollectedSimulatedSamples;

            if (m_StopSourcesWhenAligned)
                StopSources();

            m_Anchor.SetAlignedPose(new Pose(position, rotation));
            Debug.Log($"[AprilTagAnchorAligner] Aligned{(AlignedToSimulatedTags ? " to SIMULATED tags" : "")}. Origin {position.ToString("F3")}, yaw {rotation.eulerAngles.y:F1} deg, tag separation {horizontal.magnitude:F3} m.", this);
            SetState(AlignmentState.Aligned);
        }

        /// <summary>
        /// Median-anchored mean: take the per-axis median, drop samples farther than the outlier
        /// distance from it, average the rest. The rotation comes from the sample nearest the median
        /// (only used for display; the anchor's rotation comes from the two positions).
        /// </summary>
        Pose RobustAverage(List<Pose> samples, int tagId)
        {
            var count = samples.Count;
            var xs = new float[count];
            var ys = new float[count];
            var zs = new float[count];
            for (var i = 0; i < count; i++)
            {
                xs[i] = samples[i].position.x;
                ys[i] = samples[i].position.y;
                zs[i] = samples[i].position.z;
            }
            Array.Sort(xs);
            Array.Sort(ys);
            Array.Sort(zs);
            var median = new Vector3(xs[count / 2], ys[count / 2], zs[count / 2]);

            var sum = Vector3.zero;
            var inliers = 0;
            var nearestDistance = float.MaxValue;
            var nearestRotation = samples[0].rotation;
            foreach (var sample in samples)
            {
                var distance = Vector3.Distance(sample.position, median);
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearestRotation = sample.rotation;
                }
                if (distance <= m_OutlierDistance)
                {
                    sum += sample.position;
                    inliers++;
                }
            }

            if (inliers < count / 2)
                Debug.LogWarning($"[AprilTagAnchorAligner] Tag {tagId}: only {inliers}/{count} samples agreed within {m_OutlierDistance} m. Detection is noisy; check the tag size and lighting.", this);

            var average = inliers > 0 ? sum / inliers : median;
            return new Pose(average, nearestRotation);
        }

        void TrackHeadMotion()
        {
            if (m_Head == null)
                return;
            var pose = new Pose(m_Head.position, m_Head.rotation);
            var dt = Time.unscaledDeltaTime;
            if (m_HasPreviousHeadPose && dt > 0f)
            {
                var angularSpeed = Quaternion.Angle(m_PreviousHeadPose.rotation, pose.rotation) / dt;
                var linearSpeed = Vector3.Distance(m_PreviousHeadPose.position, pose.position) / dt;
                if (angularSpeed > m_MaxHeadAngularSpeed || linearSpeed > m_MaxHeadLinearSpeed)
                    m_LastFastMotionTime = Time.unscaledTime;
            }
            m_PreviousHeadPose = pose;
            m_HasPreviousHeadPose = true;
        }

        void StopSources()
        {
            foreach (var source in m_Sources)
                if (source != null)
                    source.SetRunning(false);
        }

        void SetState(AlignmentState state)
        {
            if (State == state)
                return;
            State = state;
            StateChanged?.Invoke(this);
        }
    }
}
