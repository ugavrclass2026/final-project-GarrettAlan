using System;
using UnityEngine;

namespace FinalProject.Anchoring
{
    /// <summary>
    /// One sighting of one fiducial tag, already converted to Unity world space.
    ///
    /// Pose convention: position = center of the tag on its printed surface. Rotation is set so that
    /// <c>rotation * Vector3.up</c> is the tag's surface normal (pointing out of the paper, toward the
    /// viewer) and <c>rotation * Vector3.forward</c> points toward the top edge of the printed tag.
    /// A tag lying flat on a table therefore has an identity-like rotation.
    /// </summary>
    public readonly struct TagObservation
    {
        public readonly int Id;
        public readonly Pose WorldPose;
        /// <summary>AprilTag tag size in meters: edge of the inner white square where it meets the black ring (5 of 9 cells for tagStandard41h12).</summary>
        public readonly float SizeMeters;
        /// <summary>Detector confidence (AprilTag decision margin). Higher is better; 0 for simulated tags.</summary>
        public readonly float DecisionMargin;
        /// <summary><see cref="Time.unscaledTime"/> when the image was captured.</summary>
        public readonly float CaptureTime;
        /// <summary>True when the pose is made up (Editor stand-in), not seen by a camera.</summary>
        public readonly bool IsSimulated;

        public TagObservation(int id, Pose worldPose, float sizeMeters, float decisionMargin, float captureTime, bool isSimulated = false)
        {
            Id = id;
            WorldPose = worldPose;
            SizeMeters = sizeMeters;
            DecisionMargin = decisionMargin;
            CaptureTime = captureTime;
            IsSimulated = isSimulated;
        }
    }

    /// <summary>
    /// Something that reports tag sightings: the passthrough camera detector on a headset, or a
    /// simulated source in the Editor. The aligner listens to every enabled source.
    /// </summary>
    public abstract class TagObservationSource : MonoBehaviour
    {
        /// <summary>Raised on the main thread for each tag seen.</summary>
        public event Action<TagObservation> TagObserved;

        /// <summary>Whether this source can produce observations on the current platform.</summary>
        public abstract bool IsSupported { get; }

        /// <summary>True for sources that make up tag poses instead of seeing real tags.</summary>
        public virtual bool IsSimulation => false;

        /// <summary>Short human-readable state, shown in debug UI.</summary>
        public abstract string StatusText { get; }

        /// <summary>True while the source is asked to look for tags.</summary>
        public bool IsRunning { get; private set; }

        /// <summary>Start or stop looking for tags. Sources should do no per-frame work while stopped.</summary>
        public void SetRunning(bool running)
        {
            if (IsRunning == running)
                return;
            IsRunning = running;
            OnRunningChanged(running);
        }

        protected virtual void OnRunningChanged(bool running) { }

        protected void RaiseTagObserved(in TagObservation observation) => TagObserved?.Invoke(observation);
    }
}
