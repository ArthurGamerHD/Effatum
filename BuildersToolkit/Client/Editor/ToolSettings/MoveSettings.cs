using Acrux.Controls;
using BuildersToolkit.Client.Editing;
using BuildersToolkit.Client.View.Editor.ToolSettings;
using BuildersToolkit.Client.ViewModel.Editor.ToolSettings;

namespace BuildersToolkit.Client.Editor.ToolSettings
{
    /// <summary>Move's options (<see cref="MoveOptions"/>), set by the section's switches.</summary>
    sealed class MoveSettings : IToolSettings
    {
        readonly MoveSettingsViewModel _model;

        public MoveSettings()
        {
            _model = new MoveSettingsViewModel
            {
                IncludeConnected = MoveOptions.IncludeConnected,
                IncludeMagnetic = MoveOptions.IncludeMagnetic,
                IncludeMechanical = MoveOptions.IncludeMechanical,
                CheckCollision = MoveOptions.CheckCollision,
                FreeRotation = MoveOptions.FreeRotation
            };
            View = new MoveSettingsView { DataContext = _model };
        }

        public UserControl View { get; }

        public void Refresh()
        {
            MoveOptions.IncludeConnected = _model.IncludeConnected;
            MoveOptions.IncludeMagnetic = _model.IncludeMagnetic;
            MoveOptions.IncludeMechanical = _model.IncludeMechanical;
            MoveOptions.CheckCollision = _model.CheckCollision;
            MoveOptions.FreeRotation = _model.FreeRotation;
        }
    }
}
