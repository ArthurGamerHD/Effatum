using System;
using BuildersToolkit.Client.Editing;
using VRageMath;

namespace BuildersToolkit.Client.Editor.ToolSettings
{
    /// <summary>The selection's section, shared by the tools that select: what is selected, the mode and the actions.</summary>
    [ToolSettings]
    sealed partial class SelectionSettings
    {
        readonly EditorSelection _selection;
        readonly Action _confirm;
        readonly Action _unconfirm;
        readonly Action _clear;
        int _describedVersion = -1;
        string _description;

        public SelectionSettings(EditorSelection selection, Action confirm, Action unconfirm, Action clear)
        {
            _selection = selection;
            _confirm = confirm;
            _unconfirm = unconfirm;
            _clear = clear;
        }

        [Section("Selection")]
        [Text]
        public string Description
        {
            get
            {
                if (_selection.Version != _describedVersion)
                {
                    _describedVersion = _selection.Version;
                    _description = Describe(_selection);
                }
                return _description;
            }
        }

        /// <summary>Axiom's selection modes, in its order.</summary>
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
