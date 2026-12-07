namespace FinalProject.Players
{
    /// <summary>Why a shrink was refused (Task 7). <see cref="None"/> means it may go ahead.</summary>
    public enum ShrinkBlock
    {
        None,
        /// <summary>This headset isn't aligned to the table yet, so growing out couldn't find the table again.</summary>
        NotAligned,
        /// <summary>Tiny mode is controllers only (design §5.6): a tiny player must always be able to move and get out.</summary>
        NotHoldingControllers,
        /// <summary>Already tiny, or in the middle of shrinking or growing.</summary>
        AlreadyTiny,
        /// <summary>The experience on top (design §5.7) says not right now.</summary>
        ExperienceBlocked,
        /// <summary>The player wasn't pointing at a street or sidewalk.</summary>
        NotOnBoard,
    }

    /// <summary>
    /// The one "may this player shrink right now?" check (design §5.6, §5.7 hooks). Pure logic, so it
    /// is unit tested (ShrinkGateTests). Checks run in a fixed order and the first failing reason wins,
    /// so the player is told about the most basic problem first.
    /// </summary>
    public static class ShrinkGate
    {
        public static ShrinkBlock Evaluate(bool isAligned, bool holdingControllers, PlayerMode mode,
            bool experienceAllowsShrink, bool dropPointOnWalkableBoard)
        {
            if (!isAligned)
                return ShrinkBlock.NotAligned;
            if (!holdingControllers)
                return ShrinkBlock.NotHoldingControllers;
            if (mode != PlayerMode.Giant)
                return ShrinkBlock.AlreadyTiny;
            if (!experienceAllowsShrink)
                return ShrinkBlock.ExperienceBlocked;
            if (!dropPointOnWalkableBoard)
                return ShrinkBlock.NotOnBoard;
            return ShrinkBlock.None;
        }

        /// <summary>The short label the figure shows when a shrink is refused.</summary>
        public static string Message(ShrinkBlock block)
        {
            switch (block)
            {
                case ShrinkBlock.NotAligned: return "Align the board first";
                case ShrinkBlock.NotHoldingControllers: return "Pick up your controllers to shrink";
                case ShrinkBlock.AlreadyTiny: return "Already tiny";
                case ShrinkBlock.ExperienceBlocked: return "A game is on: wait for the next one";
                case ShrinkBlock.NotOnBoard: return "Point at a street";
                default: return string.Empty;
            }
        }
    }
}
