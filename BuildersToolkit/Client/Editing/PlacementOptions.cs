namespace BuildersToolkit.Client.Editing
{
    /// <summary>
    /// The placement options shared by every tool for the session, set from the buttons over the vanilla toolbar
    /// (Alt + click); Ctrl+O also toggles <see cref="KeepExisting"/>.
    /// </summary>
    public static class PlacementOptions
    {
        /// <summary>
        /// Keep Existing: blocks of the grid where a copy lands stay and block it (Yes); else they are replaced (the
        /// override, after the undo snapshot).
        /// </summary>
        public static bool KeepExisting = true;

        /// <summary>Copy Empty: the selection's empty cells are copied too.</summary>
        public static bool CopyEmpty;

        /// <summary>
        /// Allow Partial (Stack, Smear): the blocks that fit are placed and the blocked ones left out; else one blocked
        /// block stops the whole edit. Move and Clone always need their whole destination.
        /// </summary>
        public static bool AllowPartial = true;

        public static bool CopyEntities;

        public static string YesNo(bool value)
        {
            return value ? "Yes" : "No";
        }
    }
}
