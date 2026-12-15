using System.Collections.Generic;

namespace BuildersToolkit.Client.Tools
{
    /// <summary>
    /// A tool of the toolkit's toolbar slot: registered with a name and an icon (<see cref="ToolRegistry.Register"/>),
    /// it is the active tool while the slot is selected and the tool is the slot's current one.
    /// Edits are jobs sent to the server (<see cref="Networking.JobClient"/>); Ctrl+Z is the registry's.
    /// </summary>
    public interface IInGameTool
    {
        /// <summary>
        /// The tool became active: the slot was selected with it current, or it was picked while selected.
        /// <paramref name="selection"/> is this activation's block selection; it is disposed right after
        /// <see cref="OnDeselected"/>, so do not keep it past that.
        /// </summary>
        void OnSelected(SelectionContext selection);

        /// <summary>The tool stopped being active: the slot was deselected, another tool was picked, or the session ends.</summary>
        void OnDeselected();

        /// <summary>Each frame while active and the game takes input (no chat, terminal or menu open).</summary>
        void HandleInput();

        /// <summary>Each frame while active, from the session's Draw.</summary>
        void Draw();

        /// <summary>The control hints for the tool's current state (see <see cref="ToolHint"/> for where each shows).</summary>
        void GetHints(List<ToolHint> hints);
    }
}
