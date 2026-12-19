namespace BuildersToolkit.Client.Editing
{
    /// <summary>The editor's Move options, set in its tool settings and kept for the session.</summary>
    public static class MoveOptions
    {
        /// <summary>Grids held by connectors come along; else those connections open.</summary>
        public static bool IncludeConnected = true;

        /// <summary>Grids held by landing gear and magnetic plates come along; else those locks open.</summary>
        public static bool IncludeMagnetic;

        /// <summary>Grids on rotors, hinges, pistons and suspensions come along; else those parts detach.</summary>
        public static bool IncludeMechanical = true;

        /// <summary>A move that would put blocks into another grid or the terrain is refused.</summary>
        public static bool CheckCollision = true;

        /// <summary>The rings and rotation keys turn by any angle, not only in quarter turns.</summary>
        public static bool FreeRotation;
    }
}
