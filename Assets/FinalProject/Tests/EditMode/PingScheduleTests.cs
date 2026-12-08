using FinalProject.Players;
using NUnit.Framework;

namespace FinalProject.Tests.EditMode
{
    public sealed class PingScheduleTests
    {
        // The demo settings (Task 38): a 2-minute game, pings in the last 30 s, every 10 s.
        const float k_Duration = 120f, k_Window = 30f, k_Interval = 10f;

        [Test]
        public void NoPingsBeforeTheLastThirtySeconds()
        {
            Assert.AreEqual(0, PingSchedule.PingsDone(0f, k_Duration, k_Window, k_Interval));
            Assert.AreEqual(0, PingSchedule.PingsDone(89.9f, k_Duration, k_Window, k_Interval));
            Assert.AreEqual(90f, PingSchedule.SecondsToNext(0f, k_Duration, k_Window, k_Interval), 1e-3f);
        }

        [Test]
        public void PingsAtThirtyTwentyAndTenSecondsLeft()
        {
            Assert.AreEqual(1, PingSchedule.PingsDone(90f, k_Duration, k_Window, k_Interval));
            Assert.AreEqual(1, PingSchedule.PingsDone(99.9f, k_Duration, k_Window, k_Interval));
            Assert.AreEqual(2, PingSchedule.PingsDone(100f, k_Duration, k_Window, k_Interval));
            Assert.AreEqual(3, PingSchedule.PingsDone(110f, k_Duration, k_Window, k_Interval));
            Assert.AreEqual(10f, PingSchedule.SecondsToNext(90f, k_Duration, k_Window, k_Interval), 1e-3f);
        }

        [Test]
        public void NoPingAtTheVeryEnd()
        {
            Assert.AreEqual(3, PingSchedule.TotalPings(k_Duration, k_Window, k_Interval));
            Assert.AreEqual(3, PingSchedule.PingsDone(120f, k_Duration, k_Window, k_Interval));
            Assert.AreEqual(-1f, PingSchedule.SecondsToNext(110f, k_Duration, k_Window, k_Interval));
        }

        [Test]
        public void WindowThatIsNotAMultipleOfTheInterval()
        {
            // 25 s window: pings at 95, 105 and 115 s.
            Assert.AreEqual(3, PingSchedule.TotalPings(k_Duration, 25f, k_Interval));
            Assert.AreEqual(0, PingSchedule.PingsDone(94f, k_Duration, 25f, k_Interval));
            Assert.AreEqual(1, PingSchedule.PingsDone(95f, k_Duration, 25f, k_Interval));
        }

        [Test]
        public void WithoutAWindowPingsGoOutAllGame()
        {
            Assert.AreEqual(0, PingSchedule.PingsDone(14f, k_Duration, 0f, 15f));
            Assert.AreEqual(1, PingSchedule.PingsDone(15f, k_Duration, 0f, 15f));
            Assert.AreEqual(7, PingSchedule.TotalPings(k_Duration, 0f, 15f)); // 15, 30 … 105
        }

        [Test]
        public void WithoutATimeLimitPingsNeverStop()
        {
            Assert.AreEqual(int.MaxValue, PingSchedule.TotalPings(0f, k_Window, k_Interval));
            Assert.AreEqual(3, PingSchedule.PingsDone(30f, 0f, k_Window, k_Interval));
            Assert.AreEqual(10f, PingSchedule.SecondsToNext(30f, 0f, k_Window, k_Interval), 1e-3f);
        }

        [Test]
        public void PingsOff()
        {
            Assert.AreEqual(0, PingSchedule.PingsDone(100f, k_Duration, k_Window, 0f));
            Assert.AreEqual(-1f, PingSchedule.SecondsToNext(100f, k_Duration, k_Window, 0f));
        }
    }
}
