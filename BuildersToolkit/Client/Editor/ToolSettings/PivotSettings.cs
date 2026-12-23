using VRageMath;

namespace BuildersToolkit.Client.Editor.ToolSettings
{
    /// <summary>Move Pivot's new pivot: its cell.</summary>
    [ToolSettings]
    sealed partial class PivotSettings
    {
        readonly PivotTool _tool;

        public PivotSettings(PivotTool tool)
        {
            _tool = tool;
        }

        [Section("New Pivot")]
        [Cells("Cell", Tooltip = "The new pivot, in cells from the current one")]
        public Vector3I Cell
        {
            get { return _tool.Pending; }
            set { _tool.Pending = value; }
        }

        bool HasPending => _tool.Pending != Vector3I.Zero;

        [Section("Actions")]
        [Button("Confirm", EnabledWhen = nameof(HasPending))]
        void Confirm()
        {
            _tool.Confirm();
        }

        [Button("Reset", EnabledWhen = nameof(HasPending))]
        void Reset()
        {
            _tool.Cancel();
        }
    }
}
