using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif
using Interop = AprilTag.Interop;

namespace FinalProject.Anchoring
{
    /// <summary>
    /// Finds AprilTags in the Quest's passthrough camera and reports their world poses.
    ///
    /// Pipeline per processed frame:
    ///   1. Acquire the latest CPU image from AR Foundation (Meta OpenXR "Camera Image Support").
    ///   2. Copy its luma (Y) plane into the AprilTag image buffer. No color conversion needed.
    ///   3. Run detection and pose estimation on a worker thread (keeps the render loop smooth).
    ///   4. Back on the main thread, convert each tag from camera space to world space using the
    ///      head pose captured with the image and the camera's offset on the headset.
    ///
    /// Uses Keijiro's jp.keijiro.apriltag native library directly (its Interop layer) instead of its
    /// TagDetector wrapper, because the wrapper assumes a centered principal point and square pixels;
    /// the Quest camera's real intrinsics are used here instead.
    ///
    /// Tag family: tagStandard41h12 (the only family that package ships).
    /// Only works in an Android build on the headset: Quest Link does not provide camera images.
    /// </summary>
    public sealed class PassthroughAprilTagDetector : TagObservationSource
    {
        const string k_HeadsetCameraPermission = "horizonos.permission.HEADSET_CAMERA";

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
        [Tooltip("The ARCameraManager on the XR Origin's camera. Found automatically if empty.")]
        [SerializeField] ARCameraManager m_CameraManager;

        [Tooltip("Head (center eye) transform. Defaults to the main camera.")]
        [SerializeField] Transform m_Head;

        [Header("Tags")]
        [Tooltip("AprilTag 'tag size' in meters: the edge where the black ring meets the inner white square. For tagStandard41h12 that is 5 of the tag's 9 cells (a tag printed 18 cm across has a 10 cm tag size). Not the outside of the black ring or the whole printout. Measure the printout: this sets the distance scale of every detection.")]
        [SerializeField] float m_TagSizeMeters = 0.10f;

        [Tooltip("Ignore detections with a decision margin below this. Rejects false positives.")]
        [SerializeField] float m_MinDecisionMargin = 30f;

        [Header("Camera")]
        [Tooltip("Which passthrough camera Unity's CPU image comes from. If tags appear shifted ~6 cm sideways from the real ones, try the other eye.")]
        [SerializeField] PassthroughCameraEye m_CameraEye = PassthroughCameraEye.Left;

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
            State.Detecting => m_UsingFallbackExtrinsics ? "Camera: detecting (APPROXIMATE camera offset!)" : "Camera: detecting",
            _ => CurrentState.ToString(),
        };

        // Work handed to the worker thread. Native objects are only touched by one thread at a time:
        // the main thread never starts a new frame while a task is running.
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
            public double Fx, Fy, Cx, Cy;
            public double TagSize;
            public float MinDecisionMargin;
            public Pose CameraWorldPose; // Unity-convention camera frame at capture time
            public float CaptureTime;
        }

        Interop.Detector m_Detector;
        Interop.Family m_Family;
        Interop.ImageU8 m_Image;
        Task<List<RawDetection>> m_PendingTask;
        FrameJob m_PendingJob;
        double m_LastImageTimestamp = double.NaN;
        float m_NextAcquireTime;
        bool m_UsingFallbackExtrinsics;
        Coroutine m_StartupRoutine;
        // Why the state is Unsupported, shown in StatusText so the headset says what's actually wrong.
        string m_UnsupportedReason = k_ReasonHeadsetOnly;
        const string k_ReasonHeadsetOnly = "headset build only; Quest Link has no camera images";

        void SetUnsupported(string reason)
        {
            m_UnsupportedReason = reason;
            CurrentState = State.Unsupported;
        }

        void Reset()
        {
            m_CameraManager = FindAnyObjectByType<ARCameraManager>();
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
            WaitForPendingTask();
        }

        void OnDestroy()
        {
            WaitForPendingTask();
            DisposeNative();
        }

        IEnumerator StartupRoutine()
        {
            if (!IsSupported)
            {
                SetUnsupported(k_ReasonHeadsetOnly);
                m_StartupRoutine = null;
                yield break;
            }

            if (m_CameraManager == null)
                m_CameraManager = FindAnyObjectByType<ARCameraManager>();
            if (m_Head == null && Camera.main != null)
                m_Head = Camera.main.transform;
            if (m_CameraManager == null || m_Head == null)
            {
                Debug.LogError("[PassthroughAprilTagDetector] Needs an ARCameraManager and a head transform.", this);
                SetUnsupported("no ARCameraManager or head transform on the rig");
                m_StartupRoutine = null;
                yield break;
            }

            if (!IsCameraImageSupportEnabled())
            {
                Debug.LogError("[PassthroughAprilTagDetector] 'Camera Image Support' is off. Enable it under Project Settings > XR Plug-in Management > OpenXR (Android) > Meta Quest: Camera (Passthrough) gear icon.", this);
                SetUnsupported("Camera Image Support is off in the Android OpenXR settings");
                m_StartupRoutine = null;
                yield break;
            }

#if UNITY_ANDROID
            // The Meta camera subsystem checks this permission only when it starts. If we had to ask
            // for it, restart the ARCameraManager afterwards so camera images become available.
            if (!Permission.HasUserAuthorizedPermission(k_HeadsetCameraPermission))
            {
                CurrentState = State.WaitingForPermission;
                bool? granted = null;
                var callbacks = new PermissionCallbacks();
                callbacks.PermissionGranted += _ => granted = true;
                callbacks.PermissionDenied += _ => granted = false;
                Permission.RequestUserPermission(k_HeadsetCameraPermission, callbacks);
                while (granted == null)
                    yield return null;

                if (granted == false)
                {
                    CurrentState = State.PermissionDenied;
                    m_StartupRoutine = null;
                    yield break;
                }

                CurrentState = State.WaitingForCamera;
                m_CameraManager.enabled = false;
                yield return null;
                m_CameraManager.enabled = true;
            }
#endif

            CurrentState = State.WaitingForCamera;
            m_UsingFallbackExtrinsics = !PassthroughCameraExtrinsics.TryGetHeadFromCamera(m_CameraEye, out _);
            if (m_UsingFallbackExtrinsics)
                Debug.LogWarning("[PassthroughAprilTagDetector] Could not read the camera's position on the headset; using an approximate offset.", this);

            // Give the camera subsystem a moment to start before polling it (it logs a warning on
            // every call made before it's ready).
            while (m_CameraManager.subsystem == null || !m_CameraManager.subsystem.running)
                yield return null;
            yield return new WaitForSecondsRealtime(0.5f);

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

            if (!IsRunning || CurrentState != State.Detecting)
                return;
            if (Time.unscaledTime < m_NextAcquireTime)
                return;

            TryStartFrame();
        }

        void TryStartFrame()
        {
            if (!m_CameraManager.TryAcquireLatestCpuImage(out var image))
                return;

            using (image)
            {
                // Skip frames we've already processed (the render loop is faster than the camera).
                if (image.timestamp == m_LastImageTimestamp)
                    return;
                m_LastImageTimestamp = image.timestamp;
                m_NextAcquireTime = Time.unscaledTime + 1f / m_MaxDetectionsPerSecond;

                if (!m_CameraManager.TryGetIntrinsics(out var intrinsics))
                    return;

                // Capture the camera's world pose now, as close to the image's capture as we can get.
                PassthroughCameraExtrinsics.TryGetHeadFromCamera(m_CameraEye, out var headFromCamera);
                var cameraWorldPose = new Pose(
                    m_Head.TransformPoint(headFromCamera.position),
                    m_Head.rotation * headFromCamera.rotation);

                if (!CopyLumaPlane(image))
                    return;

                var job = new FrameJob
                {
                    TagSize = m_TagSizeMeters,
                    MinDecisionMargin = m_MinDecisionMargin,
                    CameraWorldPose = cameraWorldPose,
                    CaptureTime = Time.unscaledTime,
                };
                ScaleIntrinsics(intrinsics, image.width, image.height, ref job);

                m_Detector.QuadDecimate = m_QuadDecimate;
                m_PendingJob = job;
                var detector = m_Detector;
                var nativeImage = m_Image;
                m_PendingTask = Task.Run(() => DetectOnWorker(detector, nativeImage, job));
            }
        }

        bool CopyLumaPlane(XRCpuImage image)
        {
            if (image.planeCount < 1)
                return false;
            if (image.format != XRCpuImage.Format.AndroidYuv420_888 && image.format != XRCpuImage.Format.OneComponent8)
            {
                Debug.LogWarning($"[PassthroughAprilTagDetector] Unexpected camera image format {image.format}.", this);
                return false;
            }

            EnsureNative(image.width, image.height);

            var plane = image.GetPlane(0);
            if (plane.pixelStride != 1)
                return false;

            var source = plane.data.AsReadOnlySpan();
            var destination = m_Image.Buffer;
            var width = image.width;
            var destinationStride = m_Image.Stride;
            for (var y = 0; y < image.height; y++)
                source.Slice(y * plane.rowStride, width).CopyTo(destination.Slice(y * destinationStride, width));
            return true;
        }

        /// <summary>
        /// The intrinsics describe the sensor at its calibration resolution; the CPU image may be
        /// smaller. Scale uniformly by width and assume any aspect difference is a centered crop.
        /// </summary>
        static void ScaleIntrinsics(XRCameraIntrinsics intrinsics, int width, int height, ref FrameJob job)
        {
            var calibration = intrinsics.resolution;
            var scale = calibration.x > 0 ? (double)width / calibration.x : 1.0;
            var verticalCrop = calibration.y * scale - height;
            job.Fx = intrinsics.focalLength.x * scale;
            job.Fy = intrinsics.focalLength.y * scale;
            job.Cx = intrinsics.principalPoint.x * scale;
            job.Cy = intrinsics.principalPoint.y * scale - verticalCrop * 0.5;
        }

        static List<RawDetection> DetectOnWorker(Interop.Detector detector, Interop.ImageU8 image, FrameJob job)
        {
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

        void EnsureNative(int width, int height)
        {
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

        void WaitForPendingTask()
        {
            if (m_PendingTask == null)
                return;
            try { m_PendingTask.Wait(); }
            catch (AggregateException) { }
            m_PendingTask = null;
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

        static bool IsCameraImageSupportEnabled()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            var settings = UnityEngine.XR.OpenXR.OpenXRSettings.Instance;
            var feature = settings != null ? settings.GetFeature<UnityEngine.XR.OpenXR.Features.Meta.ARCameraFeature>() : null;
            return feature != null && feature.enabled && feature.cameraImageSupportEnabled;
#else
            return false;
#endif
        }
    }
}
