namespace FinalProject.Players
{
    /// <summary>What one player sees on the end screen (Task 29).</summary>
    public enum PlayerOutcome
    {
        /// <summary>No winner screen: the game was stopped, or this player wasn't in it (joined late).</summary>
        None,
        Win,
        Lose,
    }

    /// <summary>
    /// Who wins a hide-and-seek game (Task 29, design §5.7). Pure, so it's unit tested (GameOutcomeTests).
    ///
    /// Hiders are the players who were tiny when seeking started; giants (seekers) the ones who were
    /// giants then. A hider who was caught, or left (emergency exit, disconnected), loses, even if other
    /// hiders survive. A hider still hiding at the end wins unless the giants caught everyone. The
    /// giants win only when everyone was caught; time running out, or the giants leaving, means they lose.
    /// A stopped game has no winner.
    /// </summary>
    public static class GameOutcome
    {
        public static PlayerOutcome For(HideAndSeekGame.EndReason reason, bool wasHider, bool wasGiant, bool caught, bool left)
        {
            if (reason == HideAndSeekGame.EndReason.None || reason == HideAndSeekGame.EndReason.StoppedByGiant)
                return PlayerOutcome.None;
            if (wasHider)
            {
                if (caught || left)
                    return PlayerOutcome.Lose;
                return reason == HideAndSeekGame.EndReason.AllCaught ? PlayerOutcome.Lose : PlayerOutcome.Win;
            }
            if (wasGiant)
                return reason == HideAndSeekGame.EndReason.AllCaught ? PlayerOutcome.Win : PlayerOutcome.Lose;
            return PlayerOutcome.None;
        }
    }
}
