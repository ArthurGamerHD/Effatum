using System;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>
    /// Blocks floating on the context grid to be placed, moved by a gizmo until pasted or dropped: a clipboard's
    /// (<see cref="EditorPlacement"/>), a shape's (<see cref="ShapePlacement"/>) or a text's
    /// (<see cref="TextPlacement"/>). While one is active it has the mouse and the confirm key, and the Placement Options window shows.
    /// </summary>
    interface IEditorPlacement : IDisposable
    {
        bool IsActive { get; }

        /// <summary>Whether the preview is still loading: the editor shows a loading wheel.</summary>
        bool IsLoading { get; }

        /// <returns>Whether the gizmo has the mouse.</returns>
        bool HandleInput(EditorAim aim, bool free);

        /// <param name="keepPlacing">Axiom's Paste Copy: the blocks stay floating for another paste.</param>
        void Paste(bool keepPlacing);

        void End();

        /// <summary>Each frame with the world's billboards, while active.</summary>
        void Draw();
    }
}
