using FinalProject.Players;
using NUnit.Framework;
using UnityEngine;

namespace FinalProject.Tests
{
    public class HandCurlsTests
    {
        // Hand frame for the finger tests: fingers point +Z, back of the hand +Y, so the curl axis
        // (back x forward) is +X and curling toward the palm swings the finger toward -Y.
        static readonly Vector3 k_Axis = Vector3.Cross(Vector3.up, Vector3.forward);

        /// <summary>A finger whose knuckles bend by the given angles (degrees) about <paramref name="axis"/>.</summary>
        static float Curl(float knuckle, float middle, float end, Vector3 axis)
        {
            var wrist = Vector3.zero;
            var p1 = new Vector3(0f, 0f, 0.09f);
            var d1 = Quaternion.AngleAxis(knuckle, axis) * Vector3.forward;
            var p2 = p1 + d1 * 0.045f;
            var d2 = Quaternion.AngleAxis(middle, axis) * d1;
            var p3 = p2 + d2 * 0.025f;
            var d3 = Quaternion.AngleAxis(end, axis) * d2;
            var tip = p3 + d3 * 0.02f;
            return HandCurls.FingerCurl(wrist, p1, p2, p3, tip, k_Axis);
        }

        [Test]
        public void Finger_Straight_IsZero() => Assert.AreEqual(0f, Curl(0f, 0f, 0f, k_Axis), 1e-4f);

        [Test]
        public void Finger_Fist_IsOne() => Assert.AreEqual(1f, Curl(90f, 100f, 60f, k_Axis), 1e-4f);

        [Test]
        public void Finger_HalfBent_IsBetween()
        {
            var curl = Curl(40f, 50f, 35f, k_Axis); // 125° total
            Assert.AreEqual((125f - HandCurls.FingerOpenDegrees) / (HandCurls.FingerFistDegrees - HandCurls.FingerOpenDegrees), curl, 1e-3f);
        }

        [Test]
        public void Finger_BentBackward_IsZero() => Assert.AreEqual(0f, Curl(-20f, -10f, 0f, k_Axis), 1e-4f);

        [Test]
        public void Finger_SidewaysSpread_Ignored() =>
            Assert.AreEqual(0f, Curl(25f, 0f, 0f, Vector3.up), 1e-4f); // knuckle spreads sideways, no curl

        [Test]
        public void Thumb_StraightAndFolded()
        {
            Vector3 Point(float bend1, float bend2, int joint)
            {
                var p = new[] { Vector3.zero, new Vector3(0f, 0f, 0.04f), Vector3.zero, Vector3.zero };
                var d = Quaternion.AngleAxis(bend1, Vector3.up) * Vector3.forward;
                p[2] = p[1] + d * 0.035f;
                p[3] = p[2] + Quaternion.AngleAxis(bend2, Vector3.up) * d * 0.03f;
                return p[joint];
            }
            float Thumb(float a, float b) => HandCurls.ThumbCurl(Point(a, b, 0), Point(a, b, 1), Point(a, b, 2), Point(a, b, 3));

            Assert.AreEqual(0f, Thumb(0f, 0f), 1e-4f);
            Assert.AreEqual(1f, Thumb(50f, 70f), 1e-4f);
            Assert.That(Thumb(30f, 30f), Is.GreaterThan(0.3f).And.LessThan(0.6f));
        }

        [Test]
        public void Controller_TriggerGripAndThumb()
        {
            var open = HandCurls.FromController(0f, false, 0f, false);
            Assert.AreEqual(0f, open.Index, 1e-4f);
            Assert.AreEqual(0f, open.Thumb, 1e-4f, "thumb lifted off the controller: thumbs-up");
            Assert.That(open.Middle, Is.LessThan(0.3f));

            var fist = HandCurls.FromController(1f, true, 1f, true);
            Assert.That(fist.Index, Is.GreaterThan(0.8f));
            Assert.AreEqual(1f, fist.Middle, 1e-4f);
            Assert.AreEqual(fist.Middle, fist.Ring);
            Assert.AreEqual(fist.Middle, fist.Pinky);
            Assert.That(fist.Thumb, Is.GreaterThan(0.5f));

            var point = HandCurls.FromController(0f, false, 1f, true);
            Assert.AreEqual(0f, point.Index, 1e-4f, "index off the trigger points");
        }

        [Test]
        public void Bytes_RoundTripWithinOneStep()
        {
            foreach (var curl in new[] { 0f, 0.1f, 0.5f, 0.77f, 1f })
                Assert.AreEqual(curl, HandCurls.FromByte(HandCurls.ToByte(curl)), 0.5f / 255f + 1e-6f);
            Assert.AreEqual(255, HandCurls.ToByte(2f));
            Assert.AreEqual(0, HandCurls.ToByte(-1f));
        }
    }
}
