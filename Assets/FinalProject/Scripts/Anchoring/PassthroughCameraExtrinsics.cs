using UnityEngine;

namespace FinalProject.Anchoring
{
    /// <summary>Which of the two Quest 3 / 3S passthrough RGB cameras an image comes from.</summary>
    public enum PassthroughCameraEye
    {
        Left = 0,
        Right = 1,
    }

    /// <summary>
    /// Where the passthrough RGB camera sits on the headset, relative to the head (center eye) pose.
    ///
    /// Unity's Meta OpenXR package gives us camera pixels and intrinsics but not this offset, so it is
    /// read from Android Camera2 (LENS_POSE_TRANSLATION / LENS_POSE_ROTATION) using Meta's
    /// "com.meta.extra_metadata.*" keys to find the passthrough cameras. The coordinate conversion
    /// matches Meta's own PassthroughCameraUtils sample (Unity-PassthroughCameraApiSamples, 2025).
    ///
    /// The returned pose is a Unity-convention camera frame (x right, y up, z out of the lens),
    /// expressed in head space. Apply it with headWorldPose * headFromCamera.
    /// </summary>
    public static class PassthroughCameraExtrinsics
    {
        static readonly Pose?[] s_Cache = new Pose?[2];

        /// <summary>
        /// Rough fallback used only if Camera2 can't be queried. Off by a few centimeters at least;
        /// detections will look visibly shifted if this is ever used.
        /// </summary>
        public static Pose ApproximateFallback(PassthroughCameraEye eye) =>
            new Pose(new Vector3(eye == PassthroughCameraEye.Left ? -0.032f : 0.032f, -0.02f, 0.06f), Quaternion.identity);

        /// <summary>Returns the head-from-camera pose. Cached after the first successful query.</summary>
        public static bool TryGetHeadFromCamera(PassthroughCameraEye eye, out Pose headFromCamera)
        {
            var index = (int)eye;
            if (s_Cache[index].HasValue)
            {
                headFromCamera = s_Cache[index].Value;
                return true;
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                if (TryQueryCamera2(eye, out headFromCamera))
                {
                    s_Cache[index] = headFromCamera;
                    Debug.Log($"[PassthroughCameraExtrinsics] {eye} camera in head space: position {headFromCamera.position.ToString("F4")}, rotation {headFromCamera.rotation.eulerAngles.ToString("F2")}");
                    return true;
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[PassthroughCameraExtrinsics] Camera2 query failed: {e.Message}");
            }
#endif
            headFromCamera = ApproximateFallback(eye);
            return false;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static bool TryQueryCamera2(PassthroughCameraEye eye, out Pose headFromCamera)
        {
            headFromCamera = default;
            var activity = UnityEngine.Android.AndroidApplication.currentActivity;
            using var cameraManager = activity.Call<AndroidJavaObject>("getSystemService", "camera");
            if (cameraManager == null)
                return false;

            var cameraIds = cameraManager.Call<string[]>("getCameraIdList");
            foreach (var cameraId in cameraIds)
            {
                using var characteristics = cameraManager.Call<AndroidJavaObject>("getCameraCharacteristics", cameraId);
                if (!TryReadMetaCameraInfo(characteristics, out var source, out var position))
                    continue;
                const int passthroughSource = 0;
                if (source != passthroughSource || position != (int)eye)
                    continue;

                using var translationKey = characteristics.GetStatic<AndroidJavaObject>("LENS_POSE_TRANSLATION");
                using var rotationKey = characteristics.GetStatic<AndroidJavaObject>("LENS_POSE_ROTATION");
                var t = characteristics.Call<float[]>("get", translationKey);
                var r = characteristics.Call<float[]>("get", rotationKey);
                if (t == null || t.Length < 3 || r == null || r.Length < 4)
                    return false;

                // Android's right-handed frame -> Unity's left-handed frame (flip Z), then the
                // 180-degree turn about X that Meta applies so +Z looks out of the lens.
                var positionInHead = new Vector3(t[0], t[1], -t[2]);
                var cameraFromHead = new Quaternion(-r[0], -r[1], r[2], r[3]);
                var rotationInHead = Quaternion.Inverse(cameraFromHead) * Quaternion.Euler(180f, 0f, 0f);
                headFromCamera = new Pose(positionInHead, rotationInHead);
                return true;
            }
            return false;
        }

        static bool TryReadMetaCameraInfo(AndroidJavaObject characteristics, out int source, out int position)
        {
            source = -1;
            position = -1;
            using var keys = characteristics.Call<AndroidJavaObject>("getKeys");
            var count = keys.Call<int>("size");
            for (var i = 0; i < count; i++)
            {
                using var key = keys.Call<AndroidJavaObject>("get", i);
                var name = key.Call<string>("getName");
                // Both keys are byte arrays of length 1.
                if (string.Equals(name, "com.meta.extra_metadata.camera_source", System.StringComparison.OrdinalIgnoreCase))
                {
                    var value = characteristics.Call<sbyte[]>("get", key);
                    if (value != null && value.Length == 1) source = value[0];
                }
                else if (string.Equals(name, "com.meta.extra_metadata.position", System.StringComparison.OrdinalIgnoreCase))
                {
                    var value = characteristics.Call<sbyte[]>("get", key);
                    if (value != null && value.Length == 1) position = value[0];
                }
            }
            return source >= 0 && position >= 0;
        }
#endif
    }
}
