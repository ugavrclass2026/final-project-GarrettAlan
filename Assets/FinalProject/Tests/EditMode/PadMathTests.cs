using FinalProject.Board;
using NUnit.Framework;
using UnityEngine;

namespace FinalProject.Tests
{
    public class PadMathTests
    {
        const float k_Radius = 0.005f, k_Below = 0.005f, k_Above = 0.01f;

        [Test]
        public void IsInCenter_AtCenter_True() =>
            Assert.IsTrue(PadMath.IsInCenter(Vector3.zero, k_Radius, k_Below, k_Above));

        [Test]
        public void IsInCenter_OnRimOutsideCenter_False() =>
            Assert.IsFalse(PadMath.IsInCenter(new Vector3(0.007f, 0f, 0f), k_Radius, k_Below, k_Above));

        [Test]
        public void IsInCenter_JustInsideDiagonal_True() =>
            Assert.IsTrue(PadMath.IsInCenter(new Vector3(0.0034f, 0.002f, 0.0034f), k_Radius, k_Below, k_Above));

        [Test]
        public void IsInCenter_TooHighOrTooLow_False()
        {
            Assert.IsFalse(PadMath.IsInCenter(new Vector3(0f, 0.011f, 0f), k_Radius, k_Below, k_Above), "jumping over it");
            Assert.IsFalse(PadMath.IsInCenter(new Vector3(0f, -0.006f, 0f), k_Radius, k_Below, k_Above), "on a floor below it");
        }

        [Test]
        public void ArcPoint_Ends_AreStartAndEnd()
        {
            var a = new Vector3(1f, 2f, 3f);
            var b = new Vector3(4f, 1f, -2f);
            Assert.That(Vector3.Distance(PadMath.ArcPoint(a, b, 5f, 0f), a), Is.LessThan(1e-5f));
            Assert.That(Vector3.Distance(PadMath.ArcPoint(a, b, 5f, 1f), b), Is.LessThan(1e-5f));
        }

        [Test]
        public void ArcPoint_LevelEnds_MiddleRisesArcHeight()
        {
            var a = new Vector3(0f, 1f, 0f);
            var b = new Vector3(10f, 1f, 0f);
            var mid = PadMath.ArcPoint(a, b, 3f, 0.5f);
            Assert.That(Vector3.Distance(mid, new Vector3(5f, 4f, 0f)), Is.LessThan(1e-5f));
        }

        [Test]
        public void ArcPoint_RaisedTarget_TopsArcHeightAboveTarget_ThenDropsOntoIt()
        {
            var a = new Vector3(0f, 0f, 0f);
            var b = new Vector3(10f, 2f, 0f);
            float top = float.MinValue, topT = 0f;
            for (var i = 0; i <= 1000; i++)
            {
                var p = PadMath.ArcPoint(a, b, 3f, i / 1000f);
                Assert.That(p.x, Is.EqualTo(i / 100f).Within(1e-4f), "constant sideways speed");
                if (p.y > top) { top = p.y; topT = i / 1000f; }
            }
            Assert.That(top, Is.EqualTo(2f + 3f).Within(1e-3f), "top is arcHeight above the higher (target) end");
            Assert.That(topT, Is.InRange(0.5f, 0.95f), "climbs past the middle, then comes down");
            Assert.Greater(PadMath.ArcPoint(a, b, 3f, 0.9f).y, b.y, "falls onto the target from above");
        }

        [Test]
        public void ArcPoint_LowerTarget_TopsArcHeightAboveStart()
        {
            var a = new Vector3(0f, 2f, 0f);
            var b = new Vector3(10f, 0f, 0f);
            var top = float.MinValue;
            for (var i = 0; i <= 1000; i++)
                top = Mathf.Max(top, PadMath.ArcPoint(a, b, 3f, i / 1000f).y);
            Assert.That(top, Is.EqualTo(2f + 3f).Within(1e-3f));
        }

        [Test]
        public void ArcPoint_ClampsT()
        {
            var a = Vector3.zero;
            var b = Vector3.one;
            Assert.That(Vector3.Distance(PadMath.ArcPoint(a, b, 1f, -1f), a), Is.LessThan(1e-5f));
            Assert.That(Vector3.Distance(PadMath.ArcPoint(a, b, 1f, 2f), b), Is.LessThan(1e-5f));
        }

        [Test]
        public void PickOther_FewerThanTwo_MinusOne()
        {
            Assert.AreEqual(-1, PadMath.PickOther(0, 0, 0.5f));
            Assert.AreEqual(-1, PadMath.PickOther(1, 0, 0.5f));
        }

        [Test]
        public void PickOther_NeverSelf_AndReachesEveryOther()
        {
            const int count = 4;
            for (var self = 0; self < count; self++)
            {
                var seen = new bool[count];
                for (var i = 0; i <= 100; i++)
                {
                    var pick = PadMath.PickOther(count, self, i / 100f);
                    Assert.AreNotEqual(self, pick);
                    Assert.That(pick, Is.InRange(0, count - 1));
                    seen[pick] = true;
                }
                for (var other = 0; other < count; other++)
                    Assert.AreEqual(other != self, seen[other], $"self {self}, other {other}");
            }
        }

        [Test]
        public void PickOther_EvenSplit()
        {
            // random01 evenly spread over [0, 1): each of the 3 others gets a third.
            var hits = new int[4];
            for (var i = 0; i < 300; i++)
                hits[PadMath.PickOther(4, 1, (i + 0.5f) / 300f)]++;
            Assert.AreEqual(0, hits[1]);
            Assert.AreEqual(100, hits[0]);
            Assert.AreEqual(100, hits[2]);
            Assert.AreEqual(100, hits[3]);
        }

        [Test]
        public void CompareSiblingPaths_HierarchyOrder()
        {
            Assert.Less(PadMath.CompareSiblingPaths(new[] { 0, 2, 1 }, new[] { 0, 2, 3 }), 0);
            Assert.Greater(PadMath.CompareSiblingPaths(new[] { 1, 0 }, new[] { 0, 5, 5 }), 0, "the first index that differs decides");
            Assert.Less(PadMath.CompareSiblingPaths(new[] { 0, 2 }, new[] { 0, 2, 0 }), 0, "a parent comes before its children");
            Assert.AreEqual(0, PadMath.CompareSiblingPaths(new[] { 3, 1 }, new[] { 3, 1 }));
        }
    }
}
