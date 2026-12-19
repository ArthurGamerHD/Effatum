using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel.Editor.ToolSettings
{
    /// <summary>
    /// Move's section of the tool settings window (<see cref="View.Editor.ToolSettings.MoveSettingsView"/>): which
    /// joined grids come along, collision and free rotation.
    /// </summary>
    public sealed partial class MoveSettingsViewModel : ObservableObject
    {
        [PreviewWith(true)] [ObservableProperty]
        bool _includeConnected;

        [PreviewWith(false)] [ObservableProperty]
        bool _includeMagnetic;

        [PreviewWith(true)] [ObservableProperty]
        bool _includeMechanical;

        [PreviewWith(true)] [ObservableProperty]
        bool _checkCollision;

        [PreviewWith(false)] [ObservableProperty]
        bool _freeRotation;
    }
}
