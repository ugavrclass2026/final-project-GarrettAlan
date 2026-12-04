using FinalProject.Board;
using NUnit.Framework;
using UnityEngine;

namespace FinalProject.Tests
{
    public class BoardDimensionsTests
    {
        const float k_Margin = 0.04f;

        [Test]
        public void HalfExtents_MatchTheCityModel()
        {
            // City.fbx is 1.25 x 0.85 m (ArtSource/City/build_city.py MAP_X x MAP_Y / S).
            Assert.That(BoardDimensions.HalfExtents.x, Is.EqualTo(0.625f).Within(1e-5f));
            Assert.That(BoardDimensions.HalfExtents.y, Is.EqualTo(0.425f).Within(1e-5f));
        }

        [Test]
        public void NearestEdge_ShortSide_WhenStandingOffTheEnd()
        {
            var p = BoardDimensions.NearestEdgePoint(new Vector3(0.9f, 1.6f, 0.1f), k_Margin);
            Assert.That(p.x, Is.EqualTo(0.625f + k_Margin).Within(1e-5f));
            Assert.That(p.y, Is.EqualTo(0f));
            Assert.That(p.z, Is.EqualTo(0.1f).Within(1e-5f));
        }

        [Test]
        public void NearestEdge_LongSide_EvenWhenXIsLargerThanZ()
        {
            // Beside the long side: |x| > |z|, but the long edge (z = -0.425) is the closer one.
            var p = BoardDimensions.NearestEdgePoint(new Vector3(0.5f, 1.6f, -0.7f), k_Margin);
            Assert.That(p.x, Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(p.z, Is.EqualTo(-(0.425f + k_Margin)).Within(1e-5f));
        }

        [Test]
        public void NearestEdge_ClampsAlongTheEdge()
        {
            // Off a corner, mostly past the short side: docks on the short side, at the corner.
            var p = BoardDimensions.NearestEdgePoint(new Vector3(-1.2f, 1.6f, 0.6f), k_Margin);
            Assert.That(p.x, Is.EqualTo(-(0.625f + k_Margin)).Within(1e-5f));
            Assert.That(p.z, Is.EqualTo(0.425f).Within(1e-5f));
        }
    }
}
