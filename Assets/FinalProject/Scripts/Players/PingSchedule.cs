using UnityEngine;

namespace FinalProject.Players
{
    /// <summary>
    /// When the "last seen" pings go out during a game (Task 38, design §5.7). Times are seconds into
    /// seeking (after the countdown). With a time limit and a window, the first part of the game is quiet
    /// and pings come only in the last <c>window</c> seconds, every <c>interval</c>: with a 120 s game,
    /// a 30 s window and a 10 s interval, pings go out at 90, 100 and 110 s (0:30, 0:20 and 0:10 left),
    /// and none at the very end. Without a time limit or a window, pings go out every <c>interval</c>
    /// from the start, as before Task 38. Pure math, so EditMode tests can check it.
    /// </summary>
    public static class PingSchedule
    {
        const float k_Epsilon = 1e-4f;

        /// <summary>Whether pings wait for the last <paramref name="window"/> seconds.</summary>
        public static bool HasQuietStart(float duration, float window) => duration > 0f && window > 0f;

        /// <summary>Seconds into seeking of the first ping.</summary>
        public static float FirstPingAt(float duration, float window, float interval) =>
            HasQuietStart(duration, window) ? Mathf.Max(0f, duration - window) : interval;

        /// <summary>How many pings a game gets in all, or int.MaxValue without a time limit (0 when pings are off).</summary>
        public static int TotalPings(float duration, float window, float interval)
        {
            if (interval <= 0f)
                return 0;
            if (duration <= 0f)
                return int.MaxValue;
            var first = FirstPingAt(duration, window, interval);
            return Mathf.Max(0, Mathf.CeilToInt((duration - first) / interval - k_Epsilon));
        }

        /// <summary>How many pings have gone out after <paramref name="elapsed"/> seconds of seeking.</summary>
        public static int PingsDone(float elapsed, float duration, float window, float interval)
        {
            if (interval <= 0f)
                return 0;
            var first = FirstPingAt(duration, window, interval);
            if (elapsed + k_Epsilon < first)
                return 0;
            var done = Mathf.FloorToInt((elapsed - first) / interval + k_Epsilon) + 1;
            return Mathf.Min(done, TotalPings(duration, window, interval));
        }

        /// <summary>Seconds until the next ping, or -1 when no more pings will go out this game.</summary>
        public static float SecondsToNext(float elapsed, float duration, float window, float interval)
        {
            if (interval <= 0f)
                return -1f;
            var done = PingsDone(elapsed, duration, window, interval);
            if (done >= TotalPings(duration, window, interval))
                return -1f;
            var next = FirstPingAt(duration, window, interval) + done * interval;
            return Mathf.Max(0f, next - elapsed);
        }
    }
}
