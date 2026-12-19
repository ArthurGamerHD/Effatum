using System;
using System.Collections.Generic;
using Acrux.Core.Input;
using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel.Editor.ToolSettings
{
    /// <summary>
    /// The selection's section of the tool settings window (<see cref="View.Editor.ToolSettings.SelectionSettingsView"/>),
    /// shared by the tools that select: what is selected, the selection mode and the actions.
    /// </summary>
    public sealed partial class SelectionSettingsViewModel : ObservableObject
    {
        public SelectionSettingsViewModel(SelectionSettingsCommands commands)
        {
            ConfirmCommand = new DelegateCommand(_ => commands.Confirm());
            UnconfirmCommand = new DelegateCommand(_ => commands.Unconfirm());
            ClearSelectionCommand = new DelegateCommand(_ => commands.ClearSelection());
        }

        public ICommand ConfirmCommand { get; }
        public ICommand UnconfirmCommand { get; }
        public ICommand ClearSelectionCommand { get; }

        [PreviewWith(true)] [ObservableProperty]
        bool _hasSelection;

        [PreviewWith("Box: 12 x 3 x 8, 214 blocks")] [ObservableProperty]
        string _selectionText;

        /// <summary>A box is being made, to be confirmed into the selection.</summary>
        [PreviewWith(true)] [ObservableProperty]
        bool _hasBox;

        [PreviewWith(false)] [ObservableProperty]
        bool _canUnconfirm;

        /// <summary>Axiom's selection modes, in its order; <see cref="SelectionModeIndex"/> picks one.</summary>
        [PreviewWith("Add")]
        public IReadOnlyList<string> SelectionModes { get; } = new[] { "Replace", "Add", "Subtract", "Intersect" };

        [PreviewWith(1)] [ObservableProperty]
        int _selectionModeIndex;
    }

    /// <summary>What the selection section's commands do, given by the editor.</summary>
    public sealed class SelectionSettingsCommands
    {
        public Action Confirm = () => { };
        public Action Unconfirm = () => { };
        public Action ClearSelection = () => { };
    }
}
