namespace FinalProject.Players
{
    /// <summary>Which scale a player is at (design §5.4–5.6). Sent over the network as one byte.</summary>
    public enum PlayerMode : byte
    {
        /// <summary>At the table in MR, real size.</summary>
        Giant = 0,

        /// <summary>Inside the board in VR, 1/S size as seen by giants.</summary>
        Tiny = 1,

        /// <summary>Mid shrink or grow; the avatar is hidden so it never pops between sizes.</summary>
        Transitioning = 2,
    }
}
