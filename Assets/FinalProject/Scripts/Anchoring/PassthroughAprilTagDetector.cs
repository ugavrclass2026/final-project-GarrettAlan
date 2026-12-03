using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Meta.XR;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif
using Interop = AprilTag.Interop;

namespace FinalProject.Anchoring
{
    /// <summary>
    /// Finds AprilTags in the Quest's passthrough camera and reports their world poses.
    ///
    /// Image source: Meta's Passthrough Camera Access (MR Utility Kit <see cref="PassthroughCameraAccess"/>).
    /// Until 3 Dec 2026 this used AR Foundation CPU images (Meta OpenXR "Camera Image Support"), but that
    /// provider stops delivering new images 2-5 s after it starts and only recovers ~30 s later
    /// (AImageReader -30001, see the implementation plan's progress log), so it was replaced.
    ///
    /// Pipeline per processed frame:
    ///   1. When the camera has a new image, record its world pose (Passthrough Camera Access gives the
    ///      camera pose at the image's own timestamp) and its intrinsics, and start a non-blocking GPU
    ///      readback of the camera texture.
    ///   2. When the readback is done, convert it to grayscale and run detection and pose estimation on
    ///      a worker thread (keeps the render loop smooth).
    ///   3. Back on the main thread, convert each tag from camera space to world space.
    ///
    /// Uses Keijiro's jp.keijiro.apriltag native library directly (its Interop layer) instead of its
    /// TagDetector wrapper, because the wrapper assumes a centered principal point and square pixels;
    /// the Quest camera's real intrinsics are used here instead.
    ///
    /// Tag family: tagStandard41h12 (the only family that package ships).
    /// Only runs in an Android build on the headset (Quest 3 / 3S).
    /// </summary>
    public sealed class PassthroughAprilTagDetector : TagObservationSource
    {
        public enum State
        {
            Stopped,
            Unsupported,
            WaitingForPermission,
            PermissionDenied,
            WaitingForCamera,
            Detecting,
        }

        [Header("References")]
        [Tooltip("Meta Passthrough Camera Access component (MR Utility Kit). Keep it disabled in the scene: this detector enables it while it is looking for tags and disables it when alignment stops, which frees the camera.")]
        [SerializeField] PassthroughCameraAccess m_CameraAccess;

        [Tooltip("The OVRCameraRig's TrackingSpace. Passthrough Camera Access gives camera poses in tracking space; this turns them into world space. Found automatically if empty.")]
        [SerializeField] Transform m_TrackingSpace;

        [Header("Tags")]
        [Tooltip("AprilTag 'tag size' in meters: the edge where the black ring meets the inner white square. For tagStandard41h12 that is 5 of the tag's 9 cells (a tag printed 18 cm across has a 10 cm tag size). Not the outside of the black ring or the whole printout. Measure the printout: this sets the distance scale of every detection.")]
        [SerializeField] float m_TagSizeMeters = 0.10f;

        [Tooltip("Ignore detections with a decision margin below this. Rejects false positives.")]
        [SerializeField] float m_MinDecisionMargin = 30f;

        [Header("Camera")]
        [Tooltip("Flip the camera image's rows before detection. Passthrough Camera Access textures store the bottom row first. If the camera runs but never finds a tag, the image may be mirrored: try toggling this.")]
        [SerializeField] bool m_FlipImageVertically = true;

        [Tooltip("Give up waiting for the first camera image after this many seconds.")]
        [SerializeField] float m_CameraStartTimeout = 10f;

        [Header("Performance")]
        [Tooltip("Upper limit on processed frames per second while detecting.")]
        [SerializeField, Range(1, 30)] int m_MaxDetectionsPerSecond = 15;

        [Tooltip("AprilTag quad decimation. 2 is a good speed/range balance; 1 sees tags from farther away but is ~4x slower.")]
        [SerializeField, Range(1, 4)] float m_QuadDecimate = 2f;

        public State CurrentState { get; private set; } = State.Stopped;
        public float TagSizeMeters => m_TagSizeMeters;

        public override bool IsSupported =>
#if UNITY_ANDROID && !UNITY_EDITOR
            true;
#else
            false;
#endif

        public override string StatusText => CurrentState switch
        {
            State.Stopped => "Camera: stopped",
            State.Unsupported => "Camera: unavailable (" + m_UnsupportedReason + ")",
            State.WaitingForPermission => "Camera: waiting for permission",
            State.PermissionDenied => "Camera: permission denied (enable it in Settings > Apps > Permissions)",
            State.WaitingForCamera => "Camera: starting",
            State.Detecting => "Camera: detecting",
            _ => CurrentState.ToString(),
        };

        // Work handed to the worker thread. Native objects are only touched by one thread at a time:
        // the main thread never starts a new frame while a readback or task is running.
        struct RawDetection
        {
            public int Id;
            public float DecisionMargin;
            public Vector3 PositionCv;   // OpenCV camera frame: x right, y down, z forward
            public Vector3 TagYAxisCv;   // tag +Y (toward the bottom of the printed tag), camera frame
            public Vector3 TagZAxisCv;   // tag +Z (into the tag), camera frame
        }

        struct FrameJob
        {
            public int Width, Height;
            public bool FlipVertically;
            public double Fx, Fy, Cx, Cy;
            public double TagSize;
            public float MinDecisionMargin;
            public Pose CameraWorldPose; // Unity-convention camera frame (x right, y up, z forward) at the image's timestamp
            public float CaptureTime;
        }

        Interop.Detector m_Detector;
        Interop.Family m_Family;
        Interop.ImageU8 m_Image;
        NativeArray<Color32> m_ReadbackBuffer; // GPU readback target (persistent)
        Color32[] m_Pixels;                    // managed copy handed to the worker thread
        AsyncGPUReadbackRequest m_Readback;
        bool m_ReadbackPending;
        Task<List<RawDetection>> m_PendingTask;
        FrameJob m_PendingJob;
        DateTime m_LastImageTimestamp;
        float m_NextAcquireTime;
        bool m_LoggedFirstFrame;
        Coroutine m_StartupRoutine;
        // Why the state is Unsupported, shown in StatusText so the headset says what's actually wrong.
        string m_UnsupportedReason = k_ReasonHeadsetOnly;
        const string k_ReasonHeadsetOnly = "headset build only";

        void SetUnsupported(string reason)
        {
            m_UnsupportedReason = reason;
            CurrentState = State.Unsupported;
        }

        void Reset()
        {
            m_CameraAccess = FindAnyObjectByType<PassthroughCameraAccess>(FindObjectsInactive.Include);
        }

        protected override void OnRunningChanged(bool running)
        {
            if (running)
            {
                if (m_StartupRoutine == null && isActiveAndEnabled)
                    m_StartupRoutine = StartCoroutine(StartupRoutine());
            }
            else
            {
                if (m_StartupRoutine != null)
                {
                    StopCoroutine(m_StartupRoutine);
                    m_StartupRoutine = null;
                }
                StopCamera();
                if (IsSupported)
                    CurrentState = State.Stopped;
                else
                    SetUnsupported(k_ReasonHeadsetOnly);
            }
        }

        void OnEnable()
        {
            if (IsRunning && m_StartupRoutine == null)
                m_StartupRoutine = StartCoroutine(StartupRoutine());
        }

        void OnDisable()
        {
            m_StartupRoutine = null;
            StopCamera();
        }

        void OnDestroy()
        {
            StopCamera();
            DisposeNative();
            if (m_ReadbackBuffer.IsCreated)
                m_ReadbackBuffer.Dispose();
        }

        IEnumerator StartupRoutine()
        {
            if (!IsSupported)
            {
                SetUnsupported(k_ReasonHeadsetOnly);
                m_StartupRoutine = null;
                yield break;
            }

            if (m_CameraAccess == null)
                m_CameraAccess = FindAnyObjectByType<PassthroughCameraAccess>(FindObjectsInactive.Include);
            if (m_TrackingSpace == null)
            {
                var rig = FindAnyObjectByType<OVRCameraRig>();
                if (rig != null)
                    m_TrackingSpace = rig.trackingSpace;
            }
            if (m_CameraAccess == null)
            {
                Debug.LogError("[PassthroughAprilTagDetector] Needs a PassthroughCameraAccess component in the scene.", this);
                SetUnsupported("no PassthroughCameraAccess in the scene");
                m_StartupRoutine = null;
                yield break;
            }
            if (!PassthroughCameraAccess.IsSupported)
            {
                SetUnsupported("needs a Quest 3 or 3S with an up-to-date Horizon OS");
                m_StartupRoutine = null;
                yield break;
            }

#if UNITY_ANDROID
            // All runtime permission requests for the camera come from here (Meta recommends one place).
            var permission = OVRPermissionsRequester.PassthroughCameraAccessPermission;
            if (!Permission.HasUserAuthorizedPermission(permission))
            {
                CurrentState = State.WaitingForPermission;
                bool? granted = null;
                var callbacks = new PermissionCallbacks();
                callbacks.PermissionGranted += _ => granted = true;
                callbacks.PermissionDenied += _ => granted = false;
                Permission.RequestUserPermission(permission, callbacks);
                while (granted == null)
                    yield return null;

                if (granted == false)
                {
                    CurrentState = State.PermissionDenied;
                    m_StartupRoutine = null;
                    yield break;
                }
            }
#endif

            CurrentState = State.WaitingForCamera;
            m_CameraAccess.enabled = true; // starts the camera (it disables itself again if that fails)
            var deadline = Time.unscaledTime + m_CameraStartTimeout;
            while (!m_CameraAccess.IsPlaying)
            {
                if (!m_CameraAccess.enabled || Time.unscaledTime > deadline)
                {
                    Debug.LogError("[PassthroughAprilTagDetector] Passthrough Camera Access did not start. Check the log above for its own error.", this);
                    m_CameraAccess.enabled = false;
                    SetUnsupported("the passthrough camera did not start");
                    m_StartupRoutine = null;
                    yield break;
                }
                yield return null;
            }

            m_LastImageTimestamp = default;
            m_LoggedFirstFrame = false;
            CurrentState = State.Detecting;
            m_StartupRoutine = null;
        }

        void Update()
        {
            if (m_PendingTask != null)
            {
                if (!m_PendingTask.IsCompleted)
                    return;
                ConsumeResults();
            }

            if (m_ReadbackPending)
            {
                if (!m_Readback.done)
                    return;
                m_ReadbackPending = false;
                if (m_Readback.hasError)
                    return;
                StartDetection();
                return;
            }

            if (!IsRunning || CurrentState != State.Detecting)
                return;
            if (Time.unscaledTime < m_NextAcquireTime)
                return;

            TryStartFrame();
        }

        void TryStartFrame()
        {
            var camera = m_CameraAccess;
            if (camera == null || !camera.enabled || !camera.IsPlaying)
                return;

            // Skip images we've already processed (the render loop is faster than the camera).
            var timestamp = camera.Timestamp;
            if (timestamp == m_LastImageTimestamp)
                return;
            m_LastImageTimestamp = timestamp;
            m_NextAcquireTime = Time.unscaledTime + 1f / m_MaxDetectionsPerSecond;

            var texture = camera.GetTexture();
            var resolution = camera.CurrentResolution;
            if (texture == null || resolution.x <= 0 || resolution.y <= 0)
                return;

            // Camera pose at the image's own timestamp, in tracking space, then in world space.
            var trackingPose = camera.GetCameraPose();
            var cameraWorldPose = m_TrackingSpace != null
                ? new Pose(m_TrackingSpace.TransformPoint(trackingPose.position), m_TrackingSpace.rotation * trackingPose.rotation)
                : trackingPose;

            var intrinsics = camera.Intrinsics;
            var job = new FrameJob
            {
                Width = resolution.x,
                Height = resolution.y,
                FlipVertically = m_FlipImageVertically,
                TagSize = m_TagSizeMeters,
                MinDecisionMargin = m_MinDecisionMargin,
                CameraWorldPose = cameraWorldPose,
                CaptureTime = Time.unscaledTime,
            };
            PassthroughImageMath.ImageIntrinsics(intrinsics.FocalLength, intrinsics.PrincipalPoint,
                intrinsics.SensorResolution, resolution, out job.Fx, out job.Fy, out job.Cx, out job.Cy);

            if (!m_LoggedFirstFrame)
            {
                m_LoggedFirstFrame = true;
                var head = Camera.main != null ? Camera.main.transform : null;
                var fromHead = head != null ? Vector3.Distance(head.position, cameraWorldPose.position) : float.NaN;
                // Sanity check for the headset log: the camera should be a few cm from the eyes. A large
                // distance means the tracking-space conversion is wrong.
                Debug.Log($"[PassthroughAprilTagDetector] Camera running: {resolution.x}x{resolution.y}, sensor {intrinsics.SensorResolution}, " +
                          $"f=({job.Fx:F1}, {job.Fy:F1}) c=({job.Cx:F1}, {job.Cy:F1}), camera {fromHead:F3} m from the head.", this);
            }

            EnsureBuffers(resolution.x, resolution.y);
            m_PendingJob = job;
            m_Readback = AsyncGPUReadback.RequestIntoNativeArray(ref m_ReadbackBuffer, texture);
            m_ReadbackPending = true;
        }

        void StartDetection()
        {
            var job = m_PendingJob;
            if (m_Pixels == null || m_Pixels.Length != job.Width * job.Height || !m_ReadbackBuffer.IsCreated)
                return;
            m_ReadbackBuffer.CopyTo(m_Pixels);

            m_Detector.QuadDecimate = m_QuadDecimate;
            var detector = m_Detector;
            var image = m_Image;
            var pixels = m_Pixels;
            m_PendingTask = Task.Run(() => DetectOnWorker(detector, image, pixels, job));
        }

        static List<RawDetection> DetectOnWorker(Interop.Detector detector, Interop.ImageU8 image, Color32[] pixels, FrameJob job)
        {
            PassthroughImageMath.RgbaToLuma(pixels, job.Width, job.Height, job.FlipVertically, image.Buffer, image.Stride);

            var results = new List<RawDetection>();
            using var detections = detector.Detect(image);
            for (var i = 0; i < detections.Length; i++)
            {
                ref var detection = ref detections[i];
                if (detection.DecisionMargin < job.MinDecisionMargin || detection.Hamming > 1)
                    continue;

                var info = new Interop.DetectionInfo(ref detection, job.TagSize, job.Fx, job.Fy, job.Cx, job.Cy);
                var pose = new Interop.Pose(ref info);
                Interop.Matd3x3 r;
                Interop.Matd3x1 t;
                try
                {
                    r = pose.R;
                    t = pose.t;
                }
                finally
                {
                    pose.Dispose();
                }
                results.Add(new RawDetection
                {
                    Id = detection.ID,
                    DecisionMargin = detection.DecisionMargin,
                    PositionCv = new Vector3((float)t.e0, (float)t.e1, (float)t.e2),
                    TagYAxisCv = new Vector3((float)r.e01, (float)r.e11, (float)r.e21),
                    TagZAxisCv = new Vector3((float)r.e02, (float)r.e12, (float)r.e22),
                });
            }
            return results;
        }

        void ConsumeResults()
        {
            var task = m_PendingTask;
            m_PendingTask = null;
            if (task.IsFaulted)
            {
                Debug.LogException(task.Exception?.InnerException ?? task.Exception, this);
                return;
            }
            if (!IsRunning)
                return;

            var job = m_PendingJob;
            foreach (var raw in task.Result)
            {
                // OpenCV camera frame (y down) -> Unity camera frame (y up): flip Y on every vector.
                var position = CvToUnity(raw.PositionCv);
                var tagDown = CvToUnity(raw.TagYAxisCv);
                var tagInto = CvToUnity(raw.TagZAxisCv);

                var worldPosition = job.CameraWorldPose.position + job.CameraWorldPose.rotation * position;
                var worldForward = job.CameraWorldPose.rotation * -tagDown; // toward the tag's top edge
                var worldUp = job.CameraWorldPose.rotation * -tagInto;      // out of the paper
                var worldRotation = Quaternion.LookRotation(worldForward, worldUp);

                RaiseTagObserved(new TagObservation(raw.Id, new Pose(worldPosition, worldRotation),
                    (float)job.TagSize, raw.DecisionMargin, job.CaptureTime));
            }
        }

        static Vector3 CvToUnity(Vector3 v) => new Vector3(v.x, -v.y, v.z);

        void EnsureBuffers(int width, int height)
        {
            var pixelCount = width * height;
            if (!m_ReadbackBuffer.IsCreated || m_ReadbackBuffer.Length != pixelCount)
            {
                if (m_ReadbackBuffer.IsCreated)
                    m_ReadbackBuffer.Dispose();
                m_ReadbackBuffer = new NativeArray<Color32>(pixelCount, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                m_Pixels = new Color32[pixelCount];
            }

            if (m_Image != null && m_Image.Width == width && m_Image.Height == height)
                return;

            m_Image?.Dispose();
            m_Image = Interop.ImageU8.Create(width, height);

            if (m_Detector == null)
            {
                m_Detector = Interop.Detector.Create();
                m_Family = Interop.Family.CreateTagStandard41h12();
                // Leave a couple of cores for the render and game threads.
                m_Detector.ThreadCount = Mathf.Clamp(SystemInfo.processorCount - 2, 1, 4);
                m_Detector.QuadDecimate = m_QuadDecimate;
                m_Detector.AddFamily(m_Family);
            }
        }

        /// <summary>Finishes any in-flight readback and detection, then turns the camera off.</summary>
        void StopCamera()
        {
            if (m_ReadbackPending)
            {
                m_Readback.WaitForCompletion();
                m_ReadbackPending = false;
            }
            if (m_PendingTask != null)
            {
                try { m_PendingTask.Wait(); }
                catch (AggregateException) { }
                m_PendingTask = null;
            }
            if (m_CameraAccess != null && m_CameraAccess.enabled)
                m_CameraAccess.enabled = false;
        }

        void DisposeNative()
        {
            if (m_Detector != null && m_Family != null)
                m_Detector.RemoveFamily(m_Family);
            m_Detector?.Dispose();
            m_Family?.Dispose();
            m_Image?.Dispose();
            m_Detector = null;
            m_Family = null;
            m_Image = null;
        }
    }
}
