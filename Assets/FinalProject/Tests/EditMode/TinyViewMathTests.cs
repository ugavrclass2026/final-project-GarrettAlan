using FinalProject.Anchoring;
using FinalProject.Players;
using NUnit.Framework;
using UnityEngine;

namespace FinalProject.Tests
{
    public class TinyViewMathTests
    {
        GameObject m_Object;

        [TearDown]
        public void TearDown()
        {
            if (m_Object != null)
                Object.DestroyImmediate(m_Object);
        }

        [Test]
        public void BoardPoint_LandsUnderHead()
        {
            var rotation = Quaternion.Euler(0f, 30f, 0f);
            var boardPoint = new Vector3(0.1f, 0f, -0.05f);
            var head = new Vector3(1f, 1.6f, 2f);
            var pose = TinyViewMath.TinyAnchorPose(rotation, boardPoint, head, 0f, 45f);

            m_Object = new GameObject("Tiny anchor");
            m_Object.transform.SetPositionAndRotation(pose.position, pose.rotation);
            m_Object.transform.localScale = Vector3.one * 45f;

            var landed = m_Object.transform.TransformPoint(boardPoint);
            Assert.That(Vector3.Distance(landed, new Vector3(1f, 0f, 2f)), Is.LessThan(1e-4f));
        }

        [Test]
        public void Rotation_IsPreserved()
        {
            var rotation = Quaternion.Euler(0f, 123f, 0f);
            var pose = TinyViewMath.TinyAnchorPose(rotation, new Vector3(0.2f, 0f, 0.1f), new Vector3(-1f, 1.7f, 0.5f), 0f, 45f);
            Assert.That(Quaternion.Angle(pose.rotation, rotation), Is.LessThan(1e-3f));
        }

        [Test]
        public void ScaleOne_BoardOrigin_UnderHead()
        {
            var head = new Vector3(0.4f, 1.5f, -2f);
            var pose = TinyViewMath.TinyAnchorPose(Quaternion.Euler(0f, 70f, 0f), Vector3.zero, head, 0.05f, 1f);
            Assert.That(Vector3.Distance(pose.position, new Vector3(head.x, 0.05f, head.z)), Is.LessThan(1e-5f));
        }

        [Test]
        public void ClearOverride_RestoresAlignedPoseAndScale()
        {
            m_Object = new GameObject("Shared World Anchor (test)");
            var anchor = m_Object.AddComponent<SharedWorldAnchor>();
            var p1 = new Pose(new Vector3(0.2f, 0.75f, 1f), Quaternion.Euler(0f, -45f, 0f));
            var p2 = new Pose(new Vector3(3f, -1f, 4f), Quaternion.Euler(0f, -45f, 0f));

            anchor.SetAlignedPose(p1); // no AR running in EditMode: pinning logs and is skipped

            anchor.SetLocalViewOverride(p2, 45f);
            Assert.IsTrue(anchor.HasLocalViewOverride);
            Assert.That(Vector3.Distance(m_Object.transform.position, p2.position), Is.LessThan(1e-5f));
            Assert.That(Quaternion.Angle(m_Object.transform.rotation, p2.rotation), Is.LessThan(1e-3f));
            Assert.That(Vector3.Distance(m_Object.transform.localScale, Vector3.one * 45f), Is.LessThan(1e-5f));

            anchor.ClearLocalViewOverride();
            Assert.IsFalse(anchor.HasLocalViewOverride);
            Assert.That(Vector3.Distance(m_Object.transform.position, p1.position), Is.LessThan(1e-5f));
            Assert.That(Quaternion.Angle(m_Object.transform.rotation, p1.rotation), Is.LessThan(1e-3f));
            Assert.That(Vector3.Distance(m_Object.transform.localScale, Vector3.one), Is.LessThan(1e-5f));
            Assert.That(Vector3.Distance(anchor.AlignedWorldPose.position, p1.position), Is.LessThan(1e-5f));
            Assert.That(Quaternion.Angle(anchor.AlignedWorldPose.rotation, p1.rotation), Is.LessThan(1e-3f));
        }

        [Test]
        public void ConversionsIncludeScale_WhileOverridden()
        {
            // A head 1.6 m above the floor at S = 45 is about 3.6 cm above the board in anchor space:
            // what other headsets receive and draw as a tiny player.
            m_Object = new GameObject("Shared World Anchor (test)");
            var anchor = m_Object.AddComponent<SharedWorldAnchor>();
            anchor.SetAlignedPose(new Pose(new Vector3(0f, 0.75f, 1f), Quaternion.identity));
            var head = new Vector3(5f, 1.6f, 5f);
            var boardPoint = new Vector3(0.1f, 0f, 0.1f);
            anchor.SetLocalViewOverride(TinyViewMath.TinyAnchorPose(Quaternion.identity, boardPoint, head, 0f, 45f), 45f);

            var headInAnchor = anchor.WorldToAnchor(head);
            Assert.That(Vector3.Distance(headInAnchor, boardPoint + Vector3.up * (1.6f / 45f)), Is.LessThan(1e-4f));
        }
    }
}
