namespace BuildersToolkit.Client.Editor.ToolSettings
{
    /// <summary>Link's progress: what is picked and what to click next.</summary>
    [ToolSettings]
    sealed partial class LinkSettings
    {
        readonly LinkTool _tool;

        public LinkSettings(LinkTool tool)
        {
            _tool = tool;
        }

        [Text]
        public string Status => _tool.Status;

        [Button("Clear Pick")]
        void ClearPick()
        {
            _tool.Cancel();
        }
    }
}
