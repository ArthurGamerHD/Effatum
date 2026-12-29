using System;
using BuildersToolkit.Client.Editing;

namespace BuildersToolkit.Client.Editor.ToolSettings
{
    /// <summary>The selection's section, shared by the tools that select: the mode and the actions.</summary>
    [ToolSettings]
    sealed partial class SelectionSettings
    {
        readonly EditorSelection _selection;
        readonly Action _confirm;
        readonly Action _unconfirm;
        readonly Action _clear;

        public SelectionSettings(EditorSelection selection, Action confirm, Action unconfirm, Action clear)
        {
            _selection = selection;
            _confirm = confirm;
            _unconfirm = unconfirm;
            _clear = clear;
        }

        /// <summary>Axiom's selection modes, in its order.</summary>
        [Section("Selection")]
        [Choice("Mode")]
        public SelectionMode Mode
        {
            get { return _selection.Mode; }
            set { _selection.Mode = value; }
        }

        bool HasBox => _selection.HasBox;

        bool CanUnconfirm => _selection.CanUnconfirm;

        bool HasSelection => !_selection.IsEmpty;

        [Section("Actions")]
        [Button("Confirm", VisibleWhen = nameof(HasBox))]
        void Confirm()
        {
            _confirm();
        }

        [Button("Unconfirm", VisibleWhen = nameof(CanUnconfirm))]
        void Unconfirm()
        {
            _unconfirm();
        }

        [Button("Clear Selection", EnabledWhen = nameof(HasSelection))]
        void ClearSelection()
        {
            _clear();
        }
    }
}
