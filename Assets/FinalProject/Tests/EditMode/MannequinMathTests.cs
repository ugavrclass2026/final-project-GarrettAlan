using FinalProject.Players;
using NUnit.Framework;
using UnityEngine;

namespace FinalProject.Tests
{
    public class MannequinMathTests
    {
        const float k_Upper = 0.3f;
        const float k_Lower = 0.25f;

        [Test]
        public void Elbow_KeepsBoneLengths()
        {
            var shoulder = new Vector3(0.2f, 1.4f, 0f);
            var target = new Vector3(0.3f, 1.1f, 0.35f);
            var elbow = MannequinMath.SolveElbow(shoulder, target, k_Upper, k_Lower, Vector3.down, out var wrist);

            Assert.That(Vector3.Distance(shoulder, elbow), Is.EqualTo(k_Upper).Within(1e-4f));
            Assert.That(Vector3.Distance(elbow, wrist), Is.EqualTo(k_Lower).Within(1e-4f));
            Assert.That(Vector3.Distance(wrist, target), Is.LessThan(1e-4f), "a reachable target is reached exactly");
        }

        [Test]
        public void Elbow_BendsTowardPole()
        {
            var shoulder = Vector3.zero;
            var target = new Vector3(0f, 0f, 0.4f);
            var pole = new Vector3(0f, -1f, 0f);
            var elbow = MannequinMath.SolveElbow(shoulder, target, k_Upper, k_Lower, pole, out _);

            Assert.That(elbow.y, Is.LessThan(-0.05f), "elbow points down, toward the pole");
            Assert.That(Mathf.Abs(elbow.x), Is.LessThan(1e-4f), "and stays in the plane of the pole");
        }

        [Test]
        public void TooFar_ReachesAlongTheLine()
        {
            var shoulder = Vector3.zero;
            var target = new Vector3(0f, 0f, 2f);
            var elbow = MannequinMath.SolveElbow(shoulder, target, k_Upper, k_Lower, Vector3.down, out var wrist);

            Assert.That(wrist.z, Is.EqualTo(k_Upper + k_Lower).Within(0.01f), "the arm stretches straight toward the target");
            Assert.That(Mathf.Abs(wrist.y), Is.LessThan(0.02f));
            Assert.That(Vector3.Distance(shoulder, elbow), Is.EqualTo(k_Upper).Within(1e-4f));
        }

        [Test]
        public void TooClose_StaysValid()
        {
            var shoulder = Vector3.zero;
            var elbow = MannequinMath.SolveElbow(shoulder, shoulder, k_Upper, k_Lower, Vector3.down, out var wrist);

            Assert.That(Vector3.Distance(shoulder, elbow), Is.EqualTo(k_Upper).Within(1e-4f));
            Assert.That(Vector3.Distance(elbow, wrist), Is.EqualTo(k_Lower).Within(1e-4f));
            Assert.That(float.IsNaN(elbow.x) || float.IsNaN(wrist.x), Is.False);
        }

        [Test]
        public void Stance_InsideRect_PushedToNearestEdge()
        {
            // Board 1.25 x 0.85 m plus a 0.15 m margin: half extents 0.775 x 0.575.
            var half = new Vector2(0.775f, 0.575f);
            var pushed = MannequinMath.KeepOutsideRect(new Vector2(0.1f, -0.5f), half);
            Assert.That(pushed.x, Is.EqualTo(0.1f).Within(1e-5f));
            Assert.That(pushed.y, Is.EqualTo(-0.575f).Within(1e-5f));
        }

        [Test]
        public void Stance_InsideRect_NearestEdgeUsesDistanceNotCoordinate()
        {
            // |x| > |z|, but the long (x) edge is farther away than the short (z) one.
            var half = new Vector2(0.775f, 0.575f);
            var pushed = MannequinMath.KeepOutsideRect(new Vector2(0.5f, 0.45f), half);
            Assert.That(pushed.x, Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(pushed.y, Is.EqualTo(0.575f).Within(1e-5f));

            pushed = MannequinMath.KeepOutsideRect(new Vector2(-0.7f, 0.1f), half);
            Assert.That(pushed.x, Is.EqualTo(-0.775f).Within(1e-5f));
            Assert.That(pushed.y, Is.EqualTo(0.1f).Within(1e-5f));
        }

        [Test]
        public void Stance_OutsideRect_Unchanged()
        {
            var half = new Vector2(0.775f, 0.575f);
            var point = new Vector2(0.3f, 0.6f);
            Assert.That(MannequinMath.KeepOutsideRect(point, half), Is.EqualTo(point));
        }

        [Test]
        public void Stance_FollowsOnlyBeyondMaxLean()
        {
            var stance = Vector2.zero;
            Assert.That(MannequinMath.FollowWithin(stance, new Vector2(0.2f, 0f), 0.3f), Is.EqualTo(stance),
                "a lean inside the limit leaves the hips where they are");
            var moved = MannequinMath.FollowWithin(stance, new Vector2(0.5f, 0f), 0.3f);
            Assert.That(moved.x, Is.EqualTo(0.2f).Within(1e-5f), "a longer lean drags the hips to the limit");
        }

        [Test]
        public void StretchyArm_InReach_NormalIk()
        {
            var shoulder = new Vector3(0.2f, 1.4f, 0f);
            var target = shoulder + new Vector3(0.1f, -0.3f, 0.25f);
            var elbow = MannequinRig.SolveStretchyArm(shoulder, target, k_Upper, k_Lower, Vector3.down, out var wrist, out var stretch);
            var ikElbow = MannequinMath.SolveElbow(shoulder, target, k_Upper, k_Lower, Vector3.down, out var ikWrist);
            Assert.AreEqual(1f, stretch);
            Assert.That(Vector3.Distance(elbow, ikElbow), Is.LessThan(1e-6f));
            Assert.That(Vector3.Distance(wrist, ikWrist), Is.LessThan(1e-6f));
        }

        [Test]
        public void StretchyArm_TooFar_StretchesToReachExactly()
        {
            var shoulder = new Vector3(0.2f, 1.4f, 0f);
            var target = shoulder + new Vector3(0.6f, 0.2f, 0.5f); // about 0.8 m, beyond 0.55 m of arm
            var elbow = MannequinRig.SolveStretchyArm(shoulder, target, k_Upper, k_Lower, Vector3.down, out var wrist, out var stretch);
            var reach = Vector3.Distance(shoulder, target);
            Assert.That(Vector3.Distance(wrist, target), Is.LessThan(1e-6f), "hand exactly on target");
            Assert.AreEqual(reach / (k_Upper + k_Lower), stretch, 1e-5f);
            Assert.AreEqual(k_Upper * stretch, Vector3.Distance(shoulder, elbow), 1e-5f, "upper arm stretched by the same factor");
            Assert.AreEqual(k_Lower * stretch, Vector3.Distance(elbow, wrist), 1e-5f, "lower arm stretched by the same factor");
        }

        [Test]
        public void StretchyArm_NoJumpAtFullReach()
        {
            var shoulder = Vector3.zero;
            var dir = new Vector3(0.3f, -0.5f, 0.8f).normalized;
            var full = k_Upper + k_Lower;
            var inside = MannequinRig.SolveStretchyArm(shoulder, dir * (full - 1e-4f), k_Upper, k_Lower, Vector3.down, out var w1, out var s1);
            var outside = MannequinRig.SolveStretchyArm(shoulder, dir * (full + 1e-4f), k_Upper, k_Lower, Vector3.down, out var w2, out var s2);
            // Plain IK this close to straight still bends the elbow a few mm (SolveElbow keeps a 0.01%
            // margin), so the elbow moves under 6 mm as the stretch takes over: invisible on a 55 cm arm.
            Assert.That(Vector3.Distance(inside, outside), Is.LessThan(6e-3f));
            Assert.That(Vector3.Distance(w1, w2), Is.LessThan(1e-3f));
            Assert.AreEqual(s1, s2, 1e-3f);
        }
    }
}
