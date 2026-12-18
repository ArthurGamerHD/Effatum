using System;
using System.Collections.Generic;
using Acrux.Core.Input;
using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel
{
    /// <summary>
    /// The full-screen editor (<see cref="View.EditorView"/>): the menu bar's commands, the tools grid with the current
    /// tool and the selection under it, the context grid's panel, the clipboard and the footer's hints and flight speed.
    /// </summary>
    public sealed partial class EditorViewModel : ObservableObject
    {
        public EditorViewModel(IReadOnlyList<EditorToolViewModel> tools, IReadOnlyList<EditorHintViewModel> hints,
            EditorCommands commands)
        {
            Tools = tools;
            Hints = hints;
            CloseCommand = new DelegateCommand(_ => commands.Close());
            UndoCommand = new DelegateCommand(_ => commands.Undo());
            RedoCommand = new DelegateCommand(_ => commands.Redo());
            KeybindsCommand = new DelegateCommand(_ => commands.Keybinds());
            SymmetryCommand = new DelegateCommand(_ => commands.ToggleSymmetry());
            ClearSelectionCommand = new DelegateCommand(_ => commands.ClearSelection());
            ConfirmSelectionCommand = new DelegateCommand(_ => commands.ConfirmSelection());
            UnconfirmCommand = new DelegateCommand(_ => commands.Unconfirm());
            CopySelectionCommand = new DelegateCommand(_ => commands.CopySelection());
            CopyEmptyCommand = new DelegateCommand(_ => commands.ToggleCopyEmpty());
            CloseSelectionOptionsCommand = new DelegateCommand(_ => commands.CloseSelectionOptions());
            CutCommand = new DelegateCommand(_ => commands.CutSelection());
            DuplicateCommand = new DelegateCommand(_ => commands.DuplicateSelection());
            PasteCommand = new DelegateCommand(_ => commands.Paste());
            PlacePasteCommand = new DelegateCommand(_ => commands.PlacePaste());
            PlacePasteCopyCommand = new DelegateCommand(_ => commands.PlacePasteCopy());
            CancelPlacementCommand = new DelegateCommand(_ => commands.CancelPlacement());
            KeepExistingCommand = new DelegateCommand(_ => commands.ToggleKeepExisting());
            ShrinkCommand = new DelegateCommand(_ => commands.Shrink());
        }

        [PreviewWith(1)]
        public IReadOnlyList<EditorToolViewModel> Tools { get; }

        [PreviewWith(6)]
        public IReadOnlyList<EditorHintViewModel> Hints { get; }

        public EditorClipboardViewModel Clipboard { get; } = new EditorClipboardViewModel();

        public ICommand CloseCommand { get; }
        public ICommand UndoCommand { get; }
        public ICommand RedoCommand { get; }
        public ICommand KeybindsCommand { get; }
        public ICommand SymmetryCommand { get; }
        public ICommand ClearSelectionCommand { get; }
        public ICommand ConfirmSelectionCommand { get; }
        public ICommand UnconfirmCommand { get; }
        public ICommand CopySelectionCommand { get; }
        public ICommand CopyEmptyCommand { get; }
        public ICommand CloseSelectionOptionsCommand { get; }
        public ICommand CutCommand { get; }
        public ICommand DuplicateCommand { get; }
        public ICommand PasteCommand { get; }
        public ICommand PlacePasteCommand { get; }
        public ICommand PlacePasteCopyCommand { get; }
        public ICommand CancelPlacementCommand { get; }
        public ICommand KeepExistingCommand { get; }
        public ICommand ShrinkCommand { get; }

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

        /// <summary>Blocks float to be placed (Cut, Duplicate, Paste): Axiom's Placement Options window shows.</summary>
        [PreviewWith(false)] [ObservableProperty]
        bool _isPlacing;

        [PreviewWith("Keep Existing: Yes")] [ObservableProperty]
        string _keepExistingText;

        /// <summary>Axiom's Selection Options window: shown while cells are confirmed, until closed.</summary>
        [PreviewWith(true)] [ObservableProperty]
        bool _showSelectionOptions;

        /// <summary>Copy Air (the placement options' Copy Empty): a copy takes the selection's empty cells too.</summary>
        [PreviewWith("Copy Air: No")] [ObservableProperty]
        string _copyEmptyText;

        /// <summary>Axiom's selection modes, in its order; <see cref="SelectionModeIndex"/> picks one.</summary>
        [PreviewWith("Add")]
        public IReadOnlyList<string> SelectionModes { get; } = new[] { "Replace", "Add", "Subtract", "Intersect" };

        [PreviewWith(1)] [ObservableProperty]
        int _selectionModeIndex;

        /// <summary>A box is being made, to be confirmed into the selection.</summary>
        [PreviewWith(true)] [ObservableProperty]
        bool _hasBox;

        [PreviewWith(false)] [ObservableProperty]
        bool _canUnconfirm;

        [PreviewWith("BOX SELECT")] [ObservableProperty]
        string _toolName;

        [PreviewWith(true)] [ObservableProperty]
        bool _hasSelection;

        [PreviewWith("12 x 3 x 8, 214 blocks")] [ObservableProperty]
        string _selectionText;

        [PreviewWith("Static Grid 7727")] [ObservableProperty]
        string _gridName;

        [PreviewWith("Large grid, station - 1016 blocks")] [ObservableProperty]
        string _gridInfo;

        [PreviewWith("Symmetry: Off")] [ObservableProperty]
        string _symmetryText;

        [PreviewWith(false)] [ObservableProperty]
        bool _useSymmetry;

        /// <summary>The flight speed slider's place, 0 to 1 along a logarithmic scale (the screen maps it).</summary>
        [PreviewWith(0.4f)] [ObservableProperty]
        float _speedPosition;

        [PreviewWith("10 m/s")] [ObservableProperty]
        string _speedText;

        [PreviewWith(true)] [ObservableProperty]
        bool _canUndo;

        /// <summary>Cut, Copy and Duplicate have a confirmed selection to take, and no placement is under way.</summary>
        [PreviewWith(true)] [ObservableProperty]
        bool _canCopy;

        /// <summary>The clipboard holds blocks of the grid's size, and no placement is under way.</summary>
        [PreviewWith(false)] [ObservableProperty]
        bool _canPaste;

        [PreviewWith(false)] [ObservableProperty]
        bool _canRedo;
    }

    /// <summary>What the editor's commands do, given by the screen that hosts the view.</summary>
    public sealed class EditorCommands
    {
        public Action Close = () => { };
        public Action Undo = () => { };
        public Action Redo = () => { };
        public Action Keybinds = () => { };
        public Action ToggleSymmetry = () => { };
        public Action ClearSelection = () => { };
        public Action ConfirmSelection = () => { };
        public Action Unconfirm = () => { };
        public Action CopySelection = () => { };
        public Action ToggleCopyEmpty = () => { };
        public Action CloseSelectionOptions = () => { };
        public Action CutSelection = () => { };
        public Action DuplicateSelection = () => { };
        public Action Paste = () => { };
        public Action PlacePaste = () => { };
        public Action PlacePasteCopy = () => { };
        public Action CancelPlacement = () => { };
        public Action ToggleKeepExisting = () => { };
        public Action Shrink = () => { };
    }
}
