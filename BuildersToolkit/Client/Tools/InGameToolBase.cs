using BuildersToolkit.Client.Keybinding;
using System.Collections.Generic;

namespace BuildersToolkit.Client.Tools
{
    /// <summary>
    /// An <see cref="IInGameTool"/> that picks a selection and does nothing else: tools override only what they use.
    /// </summary>
    public abstract class InGameToolBase : IInGameTool
    {
        protected SelectionContext Selection { get; private set; }

        public void OnSelected(SelectionContext selection)
        {
            Selection = selection;
            OnActivated();
        }

        public void OnDeselected()
        {
            OnDeactivated();
            Selection = null;
        }

        protected virtual void OnActivated()
        {
        }

        protected virtual void OnDeactivated()
        {
        }

        public virtual void HandleInput()
        {
        }

        public virtual void Draw()
        {
        }

        /// <summary>By default, how to pick the selection's corners.</summary>
        public virtual void GetHints(List<ToolHint> hints)
        {
            AddSelectionHints(hints);
        }

        protected static void AddSelectionHints(List<ToolHint> hints)
        {
            Keybinds.Selection.FirstCorner.AddHint(hints, "First Corner");
            Keybinds.Selection.SecondCorner.AddHint(hints, "Second Corner");
        }
    }
}
