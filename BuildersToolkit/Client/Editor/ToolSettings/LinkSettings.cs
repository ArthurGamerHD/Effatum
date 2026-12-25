namespace BuildersToolkit.Client.Editor.ToolSettings
{
    /// <summary>
    /// Link's options, which outlive the tool: it is made again for each context grid.
    /// </summary>
    [ToolSettings]
    sealed partial class LinkSettings
    {
        readonly LinkTool _tool;

        public static bool IsForced { get; private set; }

        public static bool AreLoopsAllowed { get; private set; } = true;

        public LinkSettings(LinkTool tool)
        {
            _tool = tool;
        }

        [Text]
        public string Help => "Click a part, then the one it joins.";

        [Button("Clear Pick")]
        void ClearPick()
        {
            _tool.Cancel();
        }

        [Section("Options")]
        [Toggle("Allow loops", Tooltip = "Moves the joints between two parts of the same mechanism until they meet")]
        public bool AllowLoops
        {
            get { return AreLoopsAllowed; }
            set { AreLoopsAllowed = value; }
        }

        [Toggle("Force link", IsDanger = true, Tooltip = "Skips the safety checks: grids may be thrown about or break")]
        public bool ForceLink
        {
            get { return IsForced; }
            set { IsForced = value; }
        }
    }
}
