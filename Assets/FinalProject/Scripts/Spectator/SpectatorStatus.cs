using FinalProject.Players;
using UnityEngine;

namespace FinalProject.Spectator
{
    /// <summary>
    /// The one line of game status at the top of the spectator screen (Task 35). Pure, so it's unit
    /// tested (SpectatorStatusTests); <see cref="SpectatorOverlay"/> feeds it from HideAndSeekGame.
    /// </summary>
    public static class SpectatorStatus
    {
        const string k_Separator = "  ·  ";

        /// <param name="connection">NetworkBootstrap.StatusText, shown until the spectator is in the room.</param>
        /// <param name="countdownLeft">Seconds until seeking starts (during the countdown).</param>
        /// <param name="secondsLeft">Seconds of seeking left, or -1 for no time limit.</param>
        public static string Line(string connection, bool inRoom, bool running, bool countdown,
            float countdownLeft, float secondsLeft, int hiding, int giants)
        {
            if (!inRoom)
                return connection;
            if (!running)
                return $"Waiting for the next game{k_Separator}{Count(giants, "giant", "giants")}, {hiding} tiny";
            if (countdown)
                return $"Hiders are hiding!  Seeking starts in {Mathf.Max(0, Mathf.CeilToInt(countdownLeft))}";
            var hiders = $"{Count(hiding, "hider", "hiders")} still hiding";
            return secondsLeft < 0f ? hiders : $"{HideAndSeekGame.Clock(secondsLeft)} left{k_Separator}{hiders}";
        }

        static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
    }
}
