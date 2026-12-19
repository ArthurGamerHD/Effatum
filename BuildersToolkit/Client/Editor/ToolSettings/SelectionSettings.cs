using Acrux.Controls;
using BuildersToolkit.Client.Editing;
using BuildersToolkit.Client.View.Editor.ToolSettings;
using BuildersToolkit.Client.ViewModel.Editor.ToolSettings;
using VRageMath;

namespace BuildersToolkit.Client.Editor.ToolSettings
{
    /// <summary>The selection's section, shared by the tools that select: what is selected, the mode and the actions.</summary>
    sealed class SelectionSettings : IToolSettings
    {
        readonly EditorSelection _selection;
        readonly SelectionSettingsViewModel _model;
        int _shownVersion = -1;

        public SelectionSettings(EditorSelection selection, SelectionSettingsCommands commands)
        {
            _selection = selection;
            _model = new SelectionSettingsViewModel(commands);
            View = new SelectionSettingsView { DataContext = _model };
        }

        public UserControl View { get; }

        public void Refresh()
        {
            // The drop-down moved since the last refresh: it sets the mode; otherwise it shows the selection's.
            var picked = (SelectionMode)_model.SelectionModeIndex;
            if (_shownVersion >= 0 && picked != _selection.Mode)
                _selection.Mode = picked;
            if (_selection.Version == _shownVersion)
                return;
            _shownVersion = _selection.Version;
            _model.SelectionModeIndex = (int)_selection.Mode;
            _model.HasSelection = !_selection.IsEmpty;
            _model.HasBox = _selection.HasBox;
            _model.CanUnconfirm = _selection.CanUnconfirm;
            _model.SelectionText = Describe(_selection);
        }

        static string Describe(EditorSelection selection)
        {
            if (selection.IsEmpty)
                return "No selection";
            string text = selection.ConfirmedBlockCount > 0 || !selection.HasBox
                ? "Selected: " + Blocks(selection.ConfirmedBlockCount)
                : null;
            if (!selection.HasBox)
                return text;
            Vector3I size = selection.Size;
            string box = "Box: " + size.X + " x " + size.Y + " x " + size.Z + ", " + Blocks(selection.BoxBlockCount);
            return text == null ? box : text + "\n" + box;
        }

        static string Blocks(int count)
        {
            return count + (count == 1 ? " block" : " blocks");
        }
    }
}
