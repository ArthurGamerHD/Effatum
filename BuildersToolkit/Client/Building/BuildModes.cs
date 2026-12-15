namespace BuildersToolkit.Client.Building
{
    /// <summary>
    /// The build modes for the vanilla block placer, toggled from the buttons over the vanilla toolbar (Alt + click)
    /// and kept for the session. <see cref="BuilderAssist"/> and <see cref="Building.NoClip"/> carry them out.
    /// </summary>
    public static class BuildModes
    {
        /// <summary>Holding the place click places a block every few frames.</summary>
        public static bool FastPlace;

        /// <summary>
        /// Holding the remove click removes a block every few frames; the game splits off what the removal leaves
        /// disconnected, unless <see cref="NoUpdate"/> is on too.
        /// </summary>
        public static bool Bulldoze;

        /// <summary>The remove click removes the block without the game testing the grid for a split.</summary>
        public static bool NoUpdate;

        /// <summary>The place click replaces the aimed block with the placer's block.</summary>
        public static bool Replace;

        /// <summary>Aimed at nothing, the place click puts the block in the nearest grid, in front of the camera.</summary>
        public static bool Angel;

        /// <summary>Flying with the jetpack goes through walls and blocks.</summary>
        public static bool NoClip;

        /// <summary>
        /// The jetpack moves only while a movement key is held, at the spectator camera's speed, with no momentum;
        /// without <see cref="NoClip"/> it stops at walls.
        /// </summary>
        public static bool CancelInertia;

        /// <summary>The remove click does the aimed block's quick action instead (a server job, TinkerEdit).</summary>
        public static bool Tinker;

        public static void Unload()
        {
            FastPlace = false;
            Bulldoze = false;
            NoUpdate = false;
            Replace = false;
            Angel = false;
            NoClip = false;
            CancelInertia = false;
            Tinker = false;
        }
    }
}
