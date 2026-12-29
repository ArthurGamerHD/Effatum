using System.Collections.Generic;
using BuildersToolkit.Client.Editor.ToolSettings;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>One of the full-screen editor's tools: it works on the world under the cursor while it is current.</summary>
    interface IEditorTool
    {
        string Name { get; }

        /// <summary>For the tools grid: an LCD texture name, or a single character, drawn in the game's font.</summary>
        string Icon { get; }

        string Description { get; }

        /// <summary>The tool settings window's sections while this tool is current, top to bottom; may be empty.</summary>
        IReadOnlyList<IToolSettings> Settings { get; }

        /// <summary>
        /// A short line for the footer: what the tool counts or measures, or the click it waits for; null for none.
        /// The settings window holds settings only.
        /// </summary>
        string Status { get; }

        /// <param name="aim">The block under the cursor, unset over the panels or during a camera drag.</param>
        /// <param name="free">No panel or camera drag has the mouse: a click is the tool's.</param>
        void HandleInput(EditorAim aim, bool free);

        /// <summary>Each frame with the world's billboards, while current.</summary>
        void Draw(EditorAim aim);

        /// <summary>The confirm key or button: whether the tool took it, so it does not confirm the selection.</summary>
        bool Confirm();

        /// <summary>Drops what is half done: another tool is picked, the selection is cleared or the editor closes.</summary>
        void Cancel();
    }
}
