using Acrux.Controls;
using BuildersToolkit.Client.View.Editor.ToolSettings;
using BuildersToolkit.Client.ViewModel.Editor.ToolSettings;

namespace BuildersToolkit.Client.Editor.ToolSettings
{
    /// <summary>Link's progress: what is picked and what to click next.</summary>
    sealed class LinkSettings : IToolSettings
    {
        readonly LinkTool _tool;
        readonly LinkSettingsViewModel _model;

        public LinkSettings(LinkTool tool)
        {
            _tool = tool;
            _model = new LinkSettingsViewModel(tool.Cancel);
            View = new LinkSettingsView { DataContext = _model };
        }

        public UserControl View { get; }

        public void Refresh()
        {
            _model.Text = _tool.Status;
        }
    }
}
