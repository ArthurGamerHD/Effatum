using System;
using System.Collections.Generic;
using Acrux.Core.Input;
using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel.Editor.ToolSettings
{
    /// <summary>
    /// The editor's tool settings window (<see cref="View.Editor.ToolSettings.ToolSettingsView"/>), titled by the
    /// current tool: the selection, Box Select's box as numbers, the selection mode and the selection's actions.
    /// </summary>
    public sealed partial class ToolSettingsViewModel : EditorWindowViewModel
    {
        public ToolSettingsViewModel(ToolSettingsCommands commands)
        {
            ShrinkCommand = new DelegateCommand(_ => commands.Shrink());
            ConfirmSelectionCommand = new DelegateCommand(_ => commands.ConfirmSelection());
            UnconfirmCommand = new DelegateCommand(_ => commands.Unconfirm());
            ClearSelectionCommand = new DelegateCommand(_ => commands.ClearSelection());
        }

        public ICommand ShrinkCommand { get; }
        public ICommand ConfirmSelectionCommand { get; }
        public ICommand UnconfirmCommand { get; }
        public ICommand ClearSelectionCommand { get; }

        [PreviewWith("BOX SELECT")] [ObservableProperty]
        string _toolName;

        [PreviewWith(true)] [ObservableProperty]
        bool _hasSelection;

        [PreviewWith("12 x 3 x 8, 214 blocks")] [ObservableProperty]
        string _selectionText;

        /// <summary>How Box Select's two rows of numbers give the box, as Axiom's Input.</summary>
        [PreviewWith("Position & Size")]
        public IReadOnlyList<string> BoxInputs { get; } = new[] { "Position & Size", "Start & End" };

        [PreviewWith(0)] [ObservableProperty]
        int _boxInputIndex;

        [PreviewWith("Position")] [ObservableProperty]
        string _boxFirstLabel;

        [PreviewWith("Size")] [ObservableProperty]
        string _boxSecondLabel;

        // The box's two rows, X Y Z each: its lowest cell and size, or its two ends.
        [PreviewWith(-3.0)] [ObservableProperty]
        double _boxFirst0;

        [PreviewWith(1.0)] [ObservableProperty]
        double _boxFirst1;

        [PreviewWith(4.0)] [ObservableProperty]
        double _boxFirst2;

        [PreviewWith(12.0)] [ObservableProperty]
        double _boxSecond0;

        [PreviewWith(3.0)] [ObservableProperty]
        double _boxSecond1;

        [PreviewWith(8.0)] [ObservableProperty]
        double _boxSecond2;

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

    /// <summary>What the tool settings window's commands do, given by the editor.</summary>
    public sealed class ToolSettingsCommands
    {
        public Action Shrink = () => { };
        public Action ConfirmSelection = () => { };
        public Action Unconfirm = () => { };
        public Action ClearSelection = () => { };
    }
}
