using FinalProject.Players;
using NUnit.Framework;
using Reason = FinalProject.Players.HideAndSeekGame.EndReason;

namespace FinalProject.Tests
{
    public class GameOutcomeTests
    {
        [Test]
        public void AllCaught_GiantWins() =>
            Assert.AreEqual(PlayerOutcome.Win, GameOutcome.For(Reason.AllCaught, false, true, false, false));

        [Test]
        public void AllCaught_CaughtHiderLoses() =>
            Assert.AreEqual(PlayerOutcome.Lose, GameOutcome.For(Reason.AllCaught, true, false, true, false));

        [Test]
        public void TimeUp_SurvivorWins() =>
            Assert.AreEqual(PlayerOutcome.Win, GameOutcome.For(Reason.TimeUp, true, false, false, false));

        [Test]
        public void TimeUp_GiantLoses() =>
            Assert.AreEqual(PlayerOutcome.Lose, GameOutcome.For(Reason.TimeUp, false, true, false, false));

        [Test]
        public void TimeUp_CaughtHiderLosesEvenIfOthersSurvive() =>
            Assert.AreEqual(PlayerOutcome.Lose, GameOutcome.For(Reason.TimeUp, true, false, true, false));

        [Test]
        public void HiderWhoLeft_Loses() =>
            Assert.AreEqual(PlayerOutcome.Lose, GameOutcome.For(Reason.TimeUp, true, false, false, true));

        [Test]
        public void NoGiantLeft_SurvivorWins() =>
            Assert.AreEqual(PlayerOutcome.Win, GameOutcome.For(Reason.NoGiantLeft, true, false, false, false));

        [Test]
        public void Stopped_NoWinner()
        {
            Assert.AreEqual(PlayerOutcome.None, GameOutcome.For(Reason.StoppedByGiant, false, true, false, false));
            Assert.AreEqual(PlayerOutcome.None, GameOutcome.For(Reason.StoppedByGiant, true, false, false, false));
        }

        [Test]
        public void LateJoiner_NoWinner() =>
            Assert.AreEqual(PlayerOutcome.None, GameOutcome.For(Reason.TimeUp, false, false, false, false));
    }
}
