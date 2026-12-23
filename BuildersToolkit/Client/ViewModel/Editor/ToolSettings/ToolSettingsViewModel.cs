using System.Collections.Generic;
using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel.Editor.ToolSettings
{
    /// <summary>
    /// The editor's tool settings window (<see cref="View.Editor.ToolSettings.ToolSettingsView"/>), titled by the
    /// current tool, around the rows of that tool's sections.
    /// </summary>
    public sealed partial class ToolSettingsViewModel : EditorWindowViewModel
    {
        public ToolSettingsViewModel() : base("")
        {
            PropertyChanged += (_, property) =>
            {
                if (property == nameof(ToolName))
                    Title = ToolName ?? "";
            };
        }

        [PreviewWith("BOX SELECT")] [ObservableProperty]
        string _toolName;

        /// <summary>The current tool's rows, its sections' one after the other.</summary>
        [ObservableProperty]
        IReadOnlyList<SettingRowViewModel> _rows;
    }
}
