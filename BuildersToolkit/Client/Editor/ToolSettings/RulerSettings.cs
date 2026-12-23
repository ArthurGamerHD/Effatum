using VRageMath;

namespace BuildersToolkit.Client.Editor.ToolSettings
{
    enum RulerMode
    {
        Line,
        Circle
    }

    enum RulerUnits
    {
        Blocks,
        Metres
    }

    /// <summary>
    /// The Ruler's options, its measurements, its picked node and the actions on its nodes. The options outlive the
    /// tool, which is made again for each context grid.
    /// </summary>
    [ToolSettings]
    sealed partial class RulerSettings
    {
        const int MAX_PARTS = 64;

        static RulerMode _mode = RulerMode.Line;
        static RulerUnits _units = RulerUnits.Blocks;
        static int _parts = 2;

        readonly RulerTool _tool;

        public RulerSettings(RulerTool tool)
        {
            _tool = tool;
        }

        [Section("Ruler")]
        [Choice("Mode", Tooltip = "Line: each node is joined to the one before, with the length between them. " +
                                  "Circle: each node after the first is on a circle about the node before it, the " +
                                  "length between them its radius")]
        public RulerMode Mode
        {
            get { return _mode; }
            set { _mode = value; }
        }

        [Choice("Units", Tooltip = "Blocks: the blocks a straight line of blocks takes, both ends included. " +
                                   "Metres: the straight distance between the blocks' centres")]
        public RulerUnits Units
        {
            get { return _units; }
            set { _units = value; }
        }

        [Section("Measurements")]
        [Text]
        public string Description => _tool.Describe();

        bool HasNodes => _tool.Nodes.Count > 0;

        bool HasLines => _tool.Nodes.Count > 1;

        bool PickedHasLine => _tool.Picked + 1 < _tool.Nodes.Count;

        string PickedLabel => "Node " + (_tool.Picked + 1);

        [Section("Picked Node", VisibleWhen = nameof(HasNodes))]
        [Cells("Node", LabelFrom = nameof(PickedLabel), VisibleWhen = nameof(HasNodes),
            Tooltip = "The picked node's cell. Click a node's cube to pick it; drag its arrows to move it")]
        public Vector3I PickedCell
        {
            get { return HasNodes ? _tool.Nodes[_tool.Picked] : Vector3I.Zero; }
            set
            {
                if (HasNodes)
                    _tool.MoveNode(_tool.Picked, value);
            }
        }

        [Button("Delete Node", VisibleWhen = nameof(HasNodes), Tooltip = "Deletes the picked node (Delete)")]
        void DeleteNode()
        {
            _tool.DeleteNode(_tool.Picked);
        }

        [Section("Split", VisibleWhen = nameof(HasLines))]
        [Number("Parts", Minimum = 2, Maximum = MAX_PARTS, VisibleWhen = nameof(HasLines),
            Tooltip = "How many lines a split makes of each; the nodes it adds go on the nearest blocks")]
        public int Parts
        {
            get { return _parts; }
            set { _parts = value < 2 ? 2 : value > MAX_PARTS ? MAX_PARTS : value; }
        }

        [Button("Split Picked Line", VisibleWhen = nameof(HasLines), EnabledWhen = nameof(PickedHasLine),
            Tooltip = "Splits the line from the picked node to the next")]
        void SplitPicked()
        {
            _tool.Split(_tool.Picked, _parts);
        }

        [Button("Split All Lines", VisibleWhen = nameof(HasLines))]
        void SplitAll()
        {
            _tool.SplitAll(_parts);
        }

        [Section("Actions")]
        [Button("Clear", EnabledWhen = nameof(HasNodes))]
        void Clear()
        {
            _tool.Cancel();
        }
    }
}
