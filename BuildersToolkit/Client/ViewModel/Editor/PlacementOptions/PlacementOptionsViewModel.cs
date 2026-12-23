using System;
using Acrux.Core.Input;
using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel.Editor.PlacementOptions
{
    /// <summary>
    /// Axiom's Placement Options window (<see cref="View.Editor.PlacementOptions.PlacementOptionsView"/>): shown while
    /// blocks float to be placed (Cut, Duplicate, Paste), opening again with each placement; Cancel drops them.
    /// </summary>
    public sealed partial class PlacementOptionsViewModel : EditorWindowViewModel
    {
        public PlacementOptionsViewModel(PlacementOptionsCommands commands) : base("PLACEMENT OPTIONS")
        {
            CancelCommand = new DelegateCommand(_ => commands.Cancel());
            KeepExistingCommand = new DelegateCommand(_ => commands.ToggleKeepExisting());
            PasteCommand = new DelegateCommand(_ => commands.Paste());
            PasteCopyCommand = new DelegateCommand(_ => commands.PasteCopy());
        }

        public ICommand CancelCommand { get; }
        public ICommand KeepExistingCommand { get; }
        public ICommand PasteCommand { get; }
        public ICommand PasteCopyCommand { get; }

        [PreviewWith("Keep Existing: Yes")] [ObservableProperty]
        string _keepExistingText;
    }

    /// <summary>What the Placement Options window's commands do, given by the editor.</summary>
    public sealed class PlacementOptionsCommands
    {
        public Action Cancel = () => { };
        public Action ToggleKeepExisting = () => { };
        public Action Paste = () => { };
        public Action PasteCopy = () => { };
    }
}
