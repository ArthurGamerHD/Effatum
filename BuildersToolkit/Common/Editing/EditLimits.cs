namespace BuildersToolkit.Common.Editing
{
    /// <summary>
    /// How many blocks an edit may place: past a few thousand the editor asks first, and the server refuses only what
    /// no player means to do in one go.
    /// </summary>
    public static class EditLimits
    {
        /// <summary>Past this many blocks the editor asks before it sends the edit.</summary>
        public const int CONFIRM_BLOCKS = 8192;

        /// <summary>The most blocks one edit may place; the grid's collision shapes limit it well before, mostly.</summary>
        public const int MAX_BLOCKS = 262144;
    }
}
