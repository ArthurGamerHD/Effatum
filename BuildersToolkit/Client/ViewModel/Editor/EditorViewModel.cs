using System;
using Acrux.Core.Input;
using Adk.Mvvm;
using BuildersToolkit.Client.Dock.Model;
using BuildersToolkit.Client.ViewModel.Editor.Clipboard;
using BuildersToolkit.Client.ViewModel.Editor.ContextGrid;
using BuildersToolkit.Client.ViewModel.Editor.Fill;
using BuildersToolkit.Client.ViewModel.Editor.Footer;
using BuildersToolkit.Client.ViewModel.Editor.Operations;
using BuildersToolkit.Client.ViewModel.Editor.PlacementOptions;
using BuildersToolkit.Client.ViewModel.Editor.SelectionOptions;
using BuildersToolkit.Client.ViewModel.Editor.Tools;
using BuildersToolkit.Client.ViewModel.Editor.ToolSettings;
using EnvironmentViewModel = BuildersToolkit.Client.ViewModel.Editor.Environment.EnvironmentViewModel;

namespace BuildersToolkit.Client.ViewModel.Editor
{
    /// <summary>
    /// The full-screen editor (<see cref="View.Editor.EditorView"/>): the menu bar's commands and what enables them,
    /// and each window's own model.
    /// </summary>
    public sealed partial class EditorViewModel : ObservableObject
    {
        public EditorViewModel(EditorWindows windows, EditorCommands commands)
        {
            Tools = windows.Tools;
            ToolSettings = windows.ToolSettings;
            SelectionOptions = windows.SelectionOptions;
            PlacementOptions = windows.PlacementOptions;
            Clipboard = windows.Clipboard;
            ContextGrid = windows.ContextGrid;
            Fill = windows.Fill;
            Environment = windows.Environment;
            Operation = windows.Operation;
            Footer = windows.Footer;
            Failure = windows.Failure;
            CloseCommand = new DelegateCommand(_ => commands.Close());
            UndoCommand = new DelegateCommand(_ => commands.Undo());
            RedoCommand = new DelegateCommand(_ => commands.Redo());
            CutCommand = new DelegateCommand(_ => commands.Cut());
            CopyCommand = new DelegateCommand(_ => commands.Copy());
            PasteCommand = new DelegateCommand(_ => commands.Paste());
            DuplicateCommand = new DelegateCommand(_ => commands.Duplicate());
            ClearSelectionCommand = new DelegateCommand(_ => commands.ClearSelection());
            SymmetryCommand = new DelegateCommand(_ => commands.ToggleSymmetry());
            KeybindsCommand = new DelegateCommand(_ => commands.Keybinds());
            OperationCommand = new DelegateCommand(name =>
            {
                EditorOperation operation;
                if (Enum.TryParse(name as string, out operation))
                    commands.Operate(operation);
            });
            ResetLayoutCommand = new DelegateCommand(_ => commands.ResetLayout());
            ForwardCanOpen(Tools, nameof(CanOpenTools));
            ForwardCanOpen(ToolSettings, nameof(CanOpenToolSettings));
            ForwardCanOpen(SelectionOptions, nameof(CanOpenSelectionOptions));
            ForwardCanOpen(PlacementOptions, nameof(CanOpenPlacementOptions));
            ForwardCanOpen(Clipboard, nameof(CanOpenClipboard));
            ForwardCanOpen(ContextGrid, nameof(CanOpenContextGrid));
            ForwardCanOpen(Fill, nameof(CanOpenFill));
            ForwardCanOpen(Environment, nameof(CanOpenEnvironment));
            ForwardCanOpen(Operation, nameof(CanOpenOperation));
        }

        public ToolsViewModel Tools { get; }
        public ToolSettingsViewModel ToolSettings { get; }
        public SelectionOptionsViewModel SelectionOptions { get; }
        public PlacementOptionsViewModel PlacementOptions { get; }
        public ClipboardViewModel Clipboard { get; }
        public ContextGridViewModel ContextGrid { get; }
        public FillViewModel Fill { get; }
        public EnvironmentViewModel Environment { get; }
        public OperationViewModel Operation { get; }
        public FooterViewModel Footer { get; }
        public FailureToastViewModel Failure { get; }

        /// <summary>The windows' dock layout, which the view's dock shows.</summary>
        public DockFactory Dock { get; set; }

        public ICommand CloseCommand { get; }
        public ICommand UndoCommand { get; }
        public ICommand RedoCommand { get; }
        public ICommand CutCommand { get; }
        public ICommand CopyCommand { get; }
        public ICommand PasteCommand { get; }
        public ICommand DuplicateCommand { get; }
        public ICommand ClearSelectionCommand { get; }
        public ICommand SymmetryCommand { get; }
        public ICommand KeybindsCommand { get; }
        public ICommand ResetLayoutCommand { get; }

        /// <summary>Its parameter is an <see cref="EditorOperation"/>'s name.</summary>
        public ICommand OperationCommand { get; }

        // The Window menu's entries, one per window: Acrux bindings take one-segment paths only, so the windows'
        // own CanOpen and OpenCommand are given again here.
        public bool CanOpenTools => Tools.CanOpen;
        public ICommand OpenToolsCommand => Tools.OpenCommand;
        public bool CanOpenToolSettings => ToolSettings.CanOpen;
        public ICommand OpenToolSettingsCommand => ToolSettings.OpenCommand;
        public bool CanOpenSelectionOptions => SelectionOptions.CanOpen;
        public ICommand OpenSelectionOptionsCommand => SelectionOptions.OpenCommand;
        public bool CanOpenPlacementOptions => PlacementOptions.CanOpen;
        public ICommand OpenPlacementOptionsCommand => PlacementOptions.OpenCommand;
        public bool CanOpenClipboard => Clipboard.CanOpen;
        public ICommand OpenClipboardCommand => Clipboard.OpenCommand;
        public bool CanOpenContextGrid => ContextGrid.CanOpen;
        public ICommand OpenContextGridCommand => ContextGrid.OpenCommand;
        public bool CanOpenFill => Fill.CanOpen;
        public ICommand OpenFillCommand => Fill.OpenCommand;
        public bool CanOpenEnvironment => Environment.CanOpen;
        public ICommand OpenEnvironmentCommand => Environment.OpenCommand;
        public bool CanOpenOperation => Operation.CanOpen;
        public ICommand OpenOperationCommand => Operation.OpenCommand;

        void ForwardCanOpen(EditorWindowViewModel window, string propertyName)
        {
            window.PropertyChanged += (_, changed) =>
            {
                if (changed == nameof(EditorWindowViewModel.CanOpen))
                    RaisePropertyChanged<bool>(propertyName);
            };
        }

        [PreviewWith(true)] [ObservableProperty]
        bool _canUndo;

        [PreviewWith(false)] [ObservableProperty]
        bool _canRedo;

        /// <summary>
        /// Cut, Copy and Duplicate have a confirmed selection to take, and no placement is under way.
        /// </summary>
        [PreviewWith(true)] [ObservableProperty]
        bool _canCopy;

        [PreviewWith(true)] [ObservableProperty]
        bool _canOperate;

        /// <summary>The clipboard holds blocks of the grid's size, and no placement is under way.</summary>
        [PreviewWith(false)] [ObservableProperty]
        bool _canPaste;

        [PreviewWith(true)] [ObservableProperty]
        bool _hasSelection;
    }

    /// <summary>The editor's windows' models, for <see cref="EditorViewModel"/> to hold.</summary>
    public sealed class EditorWindows
    {
        public ToolsViewModel Tools;
        public ToolSettingsViewModel ToolSettings;
        public SelectionOptionsViewModel SelectionOptions;
        public PlacementOptionsViewModel PlacementOptions;
        public ClipboardViewModel Clipboard;
        public ContextGridViewModel ContextGrid;
        public FillViewModel Fill;
        public EnvironmentViewModel Environment;
        public OperationViewModel Operation;
        public FooterViewModel Footer;
        public FailureToastViewModel Failure;
    }

    /// <summary>What the menu bar's commands do, given by the screen that hosts the view.</summary>
    public sealed class EditorCommands
    {
        public Action Close = () => { };
        public Action Undo = () => { };
        public Action Redo = () => { };
        public Action Cut = () => { };
        public Action Copy = () => { };
        public Action Paste = () => { };
        public Action Duplicate = () => { };
        public Action ClearSelection = () => { };
        public Action ToggleSymmetry = () => { };
        public Action Keybinds = () => { };
        public Action ResetLayout = () => { };
        public Action<EditorOperation> Operate = _ => { };
    }
}
