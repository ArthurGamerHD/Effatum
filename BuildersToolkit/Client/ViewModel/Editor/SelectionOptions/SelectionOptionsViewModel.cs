using System;
using Acrux.Core.Input;
using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel.Editor.SelectionOptions
{
    /// <summary>
    /// Axiom's Selection Options window (<see cref="View.Editor.SelectionOptions.SelectionOptionsView"/>): shown while
    /// cells are confirmed; copies, cuts or duplicates them. A new confirmation opens it again.
    /// </summary>
    public sealed partial class SelectionOptionsViewModel : EditorWindowViewModel
    {
        public SelectionOptionsViewModel(SelectionOptionsCommands commands) : base("SELECTION OPTIONS")
        {
            ClearSelectionCommand = new DelegateCommand(_ => commands.ClearSelection());
            CopyEmptyCommand = new DelegateCommand(_ => commands.ToggleCopyEmpty());
            CopyCommand = new DelegateCommand(_ => commands.Copy());
            CutCommand = new DelegateCommand(_ => commands.Cut());
            DuplicateCommand = new DelegateCommand(_ => commands.Duplicate());
        }

        public ICommand ClearSelectionCommand { get; }
        public ICommand CopyEmptyCommand { get; }
        public ICommand CopyCommand { get; }
        public ICommand CutCommand { get; }
        public ICommand DuplicateCommand { get; }

        /// <summary>
        /// Copy Air (the placement options' Copy Empty): a copy takes the selection's empty cells too.
        /// </summary>
        [PreviewWith("Copy Air: No")] [ObservableProperty]
        string _copyEmptyText;
    }

    /// <summary>What the Selection Options window's commands do, given by the editor.</summary>
    public sealed class SelectionOptionsCommands
    {
        public Action ClearSelection = () => { };
        public Action ToggleCopyEmpty = () => { };
        public Action Copy = () => { };
        public Action Cut = () => { };
        public Action Duplicate = () => { };
    }
}
