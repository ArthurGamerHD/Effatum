using System.Collections.Generic;
using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel.Editor.Tools
{
    /// <summary>
    /// The editor's Tools window (<see cref="View.Editor.Tools.ToolsView"/>): a grid of the tools' icons.
    /// </summary>
    public sealed partial class ToolsViewModel : EditorWindowViewModel
    {
        public ToolsViewModel(IReadOnlyList<ToolItemViewModel> tools) : base("TOOLS")
        {
            Tools = tools;
        }

        [PreviewWith(1)]
        public IReadOnlyList<ToolItemViewModel> Tools { get; }
    }
}
