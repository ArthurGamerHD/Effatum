using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel.Editor.ToolSettings
{
    /// <summary>
    /// The editor's tool settings window (<see cref="View.Editor.ToolSettings.ToolSettingsView"/>), titled by the
    /// current tool, around that tool's own section (each tool brings its section's view and view model).
    /// </summary>
    public sealed partial class ToolSettingsViewModel : EditorWindowViewModel
    {
        [PreviewWith("BOX SELECT")] [ObservableProperty]
        string _toolName;
    }
}
