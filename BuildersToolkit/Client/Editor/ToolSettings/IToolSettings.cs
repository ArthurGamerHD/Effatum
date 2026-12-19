using Acrux.Controls;

namespace BuildersToolkit.Client.Editor.ToolSettings
{
    /// <summary>
    /// A section of the editor's tool settings window: its view, with its own view model, which it keeps in step with
    /// what it edits. A tool shows a list of them (<see cref="IEditorTool.Settings"/>); tools may share one.
    /// </summary>
    interface IToolSettings
    {
        UserControl View { get; }

        /// <summary>Each frame while shown: takes what was edited in the view, then shows the current values.</summary>
        void Refresh();
    }
}
