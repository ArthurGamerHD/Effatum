namespace BuildersToolkit.Client.Editor.ToolSettings
{
    /// <summary>
    /// Magic Select's options, as Axiom's: what makes a block like the one clicked, how many at most, how far the
    /// search may jump, and which ways it spreads. They outlive the tool, which is made again for each context grid.
    /// </summary>
    [ToolSettings]
    sealed partial class MagicSelectSettings
    {
        const int DEFAULT_LIMIT = 10000;

        static MagicCompare _compare = MagicCompare.Block;
        static int _limit = DEFAULT_LIMIT;
        static int _range = 1;
        static bool _surfaceOnly;
        static bool _up = true;
        static bool _down = true;
        static bool _horizontal = true;
        static bool _corners;

        [Section("Magic Select")]
        [Choice("Compare", Items = new[]
        {
            "Block", "Block Variants", "Block Type", "Category", "Color", "Skin", "Armor Only", "Any (Whole Grid)"
        }, Tooltip = "What makes a block like the one clicked: the same block, one of its variants (as the G menu " +
                     "groups them), the same type at any size, the G menu's category, colour, skin, any armor, or " +
                     "any block")]
        public MagicCompare Compare
        {
            get { return _compare; }
            set { _compare = value; }
        }

        [Number("Limit", Minimum = 1, Maximum = 100000, Increment = 1000, Tooltip = "The most blocks one click selects")]
        public int Limit
        {
            get { return _limit; }
            set { _limit = value < 1 ? 1 : value; }
        }

        [Number("Range", Minimum = 1, Maximum = 5,
            Tooltip = "How far apart, in cells, two blocks may be and still be joined: 1 for touching blocks")]
        public int Range
        {
            get { return _range; }
            set { _range = value < 1 ? 1 : value > 5 ? 5 : value; }
        }

        [Toggle("Surface Only", Tooltip = "Only blocks with a face open to empty cells")]
        public bool SurfaceOnly
        {
            get { return _surfaceOnly; }
            set { _surfaceOnly = value; }
        }

        [Toggle("Up", Tooltip = "The search spreads up, along the grid's +Y")]
        public bool Up
        {
            get { return _up; }
            set { _up = value; }
        }

        [Toggle("Down", Tooltip = "The search spreads down, along the grid's -Y")]
        public bool Down
        {
            get { return _down; }
            set { _down = value; }
        }

        [Toggle("Horizontal", Tooltip = "The search spreads across, along the grid's X and Z")]
        public bool Horizontal
        {
            get { return _horizontal; }
            set { _horizontal = value; }
        }

        [Toggle("Corners", Tooltip = "Blocks touching only by an edge or corner are joined too")]
        public bool Corners
        {
            get { return _corners; }
            set { _corners = value; }
        }

        /// <summary>What the last click selected.</summary>
        [Text]
        public string LastResult { get; set; } = "Click a block to select the blocks like it";
    }
}
