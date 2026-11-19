using FinalProject.Anchoring;
using NUnit.Framework;
using UnityEngine;

namespace FinalProject.Tests
{
    public class AnchorMathTests
    {
        [Test]
        public void Midpoint_IsOrigin()
        {
            Assert.IsTrue(AnchorMath.TryPoseFromTwoPoints(new Vector3(0, 0.75f, 0), new Vector3(0, 0.75f, 0.6f), 0f, 0.15f, out var p, out _));
            Assert.That(Vector3.Distance(p.position, new Vector3(0, 0.75f, 0.3f)), Is.LessThan(1e-5f));
        }

        [Test]
        public void PlusZ_PointsFromAToB_Horizontally()
        {
            AnchorMath.TryPoseFromTwoPoints(Vector3.zero, new Vector3(1, 0.02f, 0), 0f, 0.15f, out var p, out _);
            Assert.That(Vector3.Angle(p.rotation * Vector3.forward, Vector3.right), Is.LessThan(0.01f));
            Assert.That(Vector3.Angle(p.rotation * Vector3.up, Vector3.up), Is.LessThan(0.01f));
        }

        [Test]
        public void YawOffset_RotatesAboutUp()
        {
            AnchorMath.TryPoseFromTwoPoints(Vector3.zero, Vector3.forward, 45f, 0.15f, out var p, out _);
            Assert.That(p.rotation.eulerAngles.y, Is.EqualTo(45f).Within(0.01f));
        }

        [Test]
        public void TooClose_ReturnsFalse_AndReportsSeparation()
        {
            Assert.IsFalse(AnchorMath.TryPoseFromTwoPoints(Vector3.zero, new Vector3(0.1f, 0.5f, 0), 0f, 0.15f, out _, out var sep));
            Assert.That(sep, Is.EqualTo(0.1f).Within(1e-5f));
        }
    }
}
