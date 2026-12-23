using System.Collections.Generic;
using BuildersToolkit.Client.ViewModel.Editor.ToolSettings;

namespace BuildersToolkit.Client.Editor.ToolSettings
{
    /// <summary>
    /// A section of the editor's tool settings window: its rows, kept in step with what they edit. A tool shows a list
    /// of them (<see cref="IEditorTool.Settings"/>); tools may share one. Implemented by the code generator for classes
    /// marked <see cref="ToolSettingsAttribute"/>.
    /// </summary>
    interface IToolSettings
    {
        IReadOnlyList<SettingRowViewModel> Rows { get; }

        /// <summary>Each frame while shown: takes what was edited in the rows, then shows the current values.</summary>
        void Refresh();
    }
}
