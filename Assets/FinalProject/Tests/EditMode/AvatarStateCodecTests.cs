using FinalProject.Players;
using NUnit.Framework;
using UnityEngine;
using VelNet;

namespace FinalProject.Tests
{
    public class AvatarStateCodecTests
    {
        static void AssertPose(Pose expected, Pose actual, string name)
        {
            Assert.That(Vector3.Distance(expected.position, actual.position), Is.LessThan(1e-6f), name + " position");
            Assert.That(Quaternion.Angle(expected.rotation, actual.rotation), Is.LessThan(1e-3f), name + " rotation");
        }

        [Test]
        public void RoundTrip_PreservesAllFields()
        {
            var state = new AvatarState
            {
                Mode = PlayerMode.Tiny,
                IsAligned = true,
                Head = new Pose(new Vector3(0.12f, 0.034f, -0.05f), Quaternion.Euler(10f, 200f, -5f)),
                LeftHand = new Pose(new Vector3(-0.3f, 1.1f, 0.25f), Quaternion.Euler(-40f, 15f, 80f)),
                RightHand = new Pose(new Vector3(0.31f, 1.05f, 0.27f), Quaternion.Euler(30f, -60f, 170f)),
                LeftTracked = true,
                RightTracked = false,
                LeftGrip = 0.25f,
                RightGrip = 0.875f,
                LeftCurls = new HandCurls { Thumb = 0f, Index = 0.2f, Middle = 0.5f, Ring = 0.9f, Pinky = 1f },
                RightCurls = HandCurls.Uniform(0.35f),
                ColorIndex = 4,
                Powers = PowerUpMath.InvisibleFlag | PowerUpMath.ImmuneFlag,
            };

            var writer = new NetworkWriter();
            AvatarStateCodec.Write(writer, state);
            var read = AvatarStateCodec.Read(new NetworkReader(writer.ToArray()));

            Assert.AreEqual(state.Mode, read.Mode);
            Assert.AreEqual(state.IsAligned, read.IsAligned);
            AssertPose(state.Head, read.Head, "Head");
            AssertPose(state.LeftHand, read.LeftHand, "LeftHand");
            AssertPose(state.RightHand, read.RightHand, "RightHand");
            Assert.AreEqual(state.LeftTracked, read.LeftTracked);
            Assert.AreEqual(state.RightTracked, read.RightTracked);
            Assert.AreEqual(state.LeftGrip, read.LeftGrip);
            Assert.AreEqual(state.RightGrip, read.RightGrip);
            for (var i = 0; i < HandCurls.FingerCount; i++)
            {
                Assert.AreEqual(state.LeftCurls[i], read.LeftCurls[i], 0.5f / 255f + 1e-6f, "left curl " + i);
                Assert.AreEqual(state.RightCurls[i], read.RightCurls[i], 0.5f / 255f + 1e-6f, "right curl " + i);
            }
            Assert.AreEqual(state.ColorIndex, read.ColorIndex);
            Assert.AreEqual(state.Powers, read.Powers);
        }

        [Test]
        public void WireSize_Is108Bytes()
        {
            var writer = new NetworkWriter();
            AvatarStateCodec.Write(writer, new AvatarState());
            Assert.AreEqual(108, writer.ToArray().Length);
        }

        [Test]
        public void AvatarScale_GiantIsOne_TinyIsInverseScale()
        {
            Assert.AreEqual(1f, AvatarState.AvatarScale(PlayerMode.Giant, 45f));
            Assert.AreEqual(1f / 45f, AvatarState.AvatarScale(PlayerMode.Tiny, 45f));
            Assert.AreEqual(1f / 45f, AvatarState.AvatarScale(PlayerMode.Transitioning, 45f));
        }
    }
}
