using FinalProject.Players;
using NUnit.Framework;

namespace FinalProject.Tests
{
    public class StatusHudTests
    {
        [Test]
        public void NotInRoom_ShowsTheConnectionStatus()
        {
            Assert.That(StatusHud.PlayersLine(false, "Disconnected", 1, 2, 0), Is.EqualTo("Disconnected"));
        }

        [Test]
        public void InRoom_CountsGiantsAndTinyPlayers()
        {
            Assert.That(StatusHud.PlayersLine(true, "In room", 1, 2, 0), Is.EqualTo("1 giant, 2 tiny"));
            Assert.That(StatusHud.PlayersLine(true, "In room", 3, 0, 0), Is.EqualTo("3 giants, 0 tiny"));
        }

        [Test]
        public void InRoom_AddsPlayersStillJoining()
        {
            Assert.That(StatusHud.PlayersLine(true, "In room", 2, 1, 1), Is.EqualTo("2 giants, 1 tiny, 1 joining"));
        }
    }
}
