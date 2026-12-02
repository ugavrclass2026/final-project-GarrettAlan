using FinalProject.Players;
using NUnit.Framework;

namespace FinalProject.Tests
{
    public class ShrinkGateTests
    {
        [Test]
        public void AllGood_ReturnsNone() =>
            Assert.AreEqual(ShrinkBlock.None, ShrinkGate.Evaluate(true, true, PlayerMode.Giant, true, true));

        [Test]
        public void NotAligned_WinsOverEverything() =>
            Assert.AreEqual(ShrinkBlock.NotAligned, ShrinkGate.Evaluate(false, false, PlayerMode.Tiny, false, false));

        [Test]
        public void HandsOnly_Blocked() =>
            Assert.AreEqual(ShrinkBlock.NotHoldingControllers, ShrinkGate.Evaluate(true, false, PlayerMode.Giant, true, true));

        [Test]
        public void AlreadyTiny_Blocked() =>
            Assert.AreEqual(ShrinkBlock.AlreadyTiny, ShrinkGate.Evaluate(true, true, PlayerMode.Tiny, true, true));

        [Test]
        public void Transitioning_CountsAsAlreadyTiny() =>
            Assert.AreEqual(ShrinkBlock.AlreadyTiny, ShrinkGate.Evaluate(true, true, PlayerMode.Transitioning, true, true));

        [Test]
        public void ExperienceVeto_Blocked() =>
            Assert.AreEqual(ShrinkBlock.ExperienceBlocked, ShrinkGate.Evaluate(true, true, PlayerMode.Giant, false, true));

        [Test]
        public void OffBoard_Blocked() =>
            Assert.AreEqual(ShrinkBlock.NotOnBoard, ShrinkGate.Evaluate(true, true, PlayerMode.Giant, true, false));

        [Test]
        public void EveryBlock_HasAMessage()
        {
            foreach (ShrinkBlock block in System.Enum.GetValues(typeof(ShrinkBlock)))
                if (block != ShrinkBlock.None)
                    Assert.IsNotEmpty(ShrinkGate.Message(block), block.ToString());
        }
    }
}
