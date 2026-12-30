namespace BuildersToolkit.Common.Editing
{
    /// <summary>The editor's operations that add or remove a selection's blocks.</summary>
    public enum RegionBuild
    {
        /// <summary>Puts a block in the cells a <see cref="FillMode"/> takes.</summary>
        Fill,
        /// <summary>Puts in each empty cell a copy of the nearest armor block.</summary>
        FillNearest,
        /// <summary>Puts one block type in the place of another.</summary>
        Replace,
        /// <summary>Makes light armor heavy, or heavy armor light, whatever its shape.</summary>
        ConvertArmor,
        /// <summary>Removes the blocks no closer to the surface than the wall is thick.</summary>
        Hollow,
        /// <summary>Puts a block in the empty cells of narrow gaps.</summary>
        FillGaps,
        /// <summary>Puts a block in the empty cells nothing outside can reach.</summary>
        FillUnreachable
    }

    /// <summary>The editor's operations that only paint a selection's blocks.</summary>
    public enum RegionPainting
    {
        Paint,
        Gradient,
        Noise,
        Autoshade,
        Palette,
        /// <summary>Gives each block the colour of a picture there.</summary>
        Image
    }

    /// <summary>What the server takes for one operation on a selection.</summary>
    public static class RegionLimits
    {
        /// <summary>The most boxes one operation's selection may have.</summary>
        public const int MAX_REGIONS = 4096;

        /// <summary>The most cells it may cover.</summary>
        public const long MAX_CELLS = 16 * 1024 * 1024;

        /// <summary>The most cells the box around it, and its mirrors, may have.</summary>
        public const long MAX_BOUNDS = 256 * 1024 * 1024;

        public const int MAX_PALETTE = 256;
        public const int MAX_STEPS = 64;

        /// <summary>The most pixels a side of a picture sent to paint with has.</summary>
        public const int MAX_IMAGE = 256;

        /// <summary>How far a gradient or picture can be stretched over the selection.</summary>
        public const float MAX_STRETCH = 4f;

        public const int MAX_OCTAVES = 6;
        public const float MAX_SCALE = 256f;
    }
}
