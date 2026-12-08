using FinalProject.Spectator;
using NUnit.Framework;
using UnityEngine;

namespace FinalProject.Tests
{
    public class SpectatorCameraMathTests
    {
        const float k_Pitch = 65f;
        const float k_VerticalFov = 40f;

        static readonly Vector3 k_Center = new Vector3(0f, 0.25f, 0f);
        static readonly Vector3 k_HalfSize = new Vector3(0.9f, 0.25f, 0.7f);

        static Vector3[] Corners(Vector3 center, Vector3 halfSize)
        {
            var corners = new Vector3[8];
            for (var i = 0; i < 8; i++)
                corners[i] = center + Vector3.Scale(halfSize,
                    new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
            return corners;
        }

        // Camera-space point divided by depth: x and y must stay within tan(half FOV) to be on screen.
        static Vector2 ScreenSlope(Pose pose, Vector3 point, out float depth)
        {
            var local = Quaternion.Inverse(pose.rotation) * (point - pose.position);
            depth = local.z;
            return new Vector2(local.x / local.z, local.y / local.z);
        }

        [TestCase(16f / 9f)]
        [TestCase(4f / 3f)]
        [TestCase(21f / 9f)]
        public void EveryCorner_IsInsideTheView(float aspect)
        {
            var pose = SpectatorCameraMath.FramingPose(k_Center, k_HalfSize, k_Pitch, k_VerticalFov, aspect);
            var tanV = Mathf.Tan(k_VerticalFov * 0.5f * Mathf.Deg2Rad);
            var tanH = tanV * aspect;
            foreach (var corner in Corners(k_Center, k_HalfSize))
            {
                var slope = ScreenSlope(pose, corner, out var depth);
                Assert.That(depth, Is.GreaterThan(0f), $"corner {corner} is behind the camera");
                Assert.That(Mathf.Abs(slope.x), Is.LessThanOrEqualTo(tanH + 1e-4f), $"corner {corner} is off the side");
                Assert.That(Mathf.Abs(slope.y), Is.LessThanOrEqualTo(tanV + 1e-4f), $"corner {corner} is off the top or bottom");
            }
        }

        [Test]
        public void Framing_IsTight_SomeCornerTouchesAnEdge()
        {
            const float aspect = 16f / 9f;
            var pose = SpectatorCameraMath.FramingPose(k_Center, k_HalfSize, k_Pitch, k_VerticalFov, aspect);
            var tanV = Mathf.Tan(k_VerticalFov * 0.5f * Mathf.Deg2Rad);
            var tanH = tanV * aspect;
            var closest = float.MaxValue;
            foreach (var corner in Corners(k_Center, k_HalfSize))
            {
                var slope = ScreenSlope(pose, corner, out _);
                closest = Mathf.Min(closest, Mathf.Min(tanH - Mathf.Abs(slope.x), tanV - Mathf.Abs(slope.y)));
            }
            Assert.That(closest, Is.LessThan(1e-3f));
        }

        [Test]
        public void Camera_LooksAtTheBoxCenter_PitchedDown()
        {
            var pose = SpectatorCameraMath.FramingPose(k_Center, k_HalfSize, k_Pitch, k_VerticalFov, 16f / 9f);
            var forward = pose.rotation * Vector3.forward;
            Assert.That(Vector3.Angle(forward, k_Center - pose.position), Is.LessThan(0.01f));
            Assert.That(Mathf.Asin(-forward.y) * Mathf.Rad2Deg, Is.EqualTo(k_Pitch).Within(0.01f));
            Assert.That(forward.z, Is.GreaterThan(0f), "looks toward +Z");
            Assert.That(Mathf.Abs(forward.x), Is.LessThan(1e-5f));
        }

        [Test]
        public void BiggerBox_MovesTheCameraBack()
        {
            var near = SpectatorCameraMath.FramingPose(k_Center, k_HalfSize, k_Pitch, k_VerticalFov, 16f / 9f);
            var far = SpectatorCameraMath.FramingPose(k_Center, k_HalfSize * 1.5f, k_Pitch, k_VerticalFov, 16f / 9f);
            Assert.That(Vector3.Distance(far.position, k_Center), Is.GreaterThan(Vector3.Distance(near.position, k_Center)));
        }
    }
}
