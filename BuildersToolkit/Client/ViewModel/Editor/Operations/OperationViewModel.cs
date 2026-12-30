using System;
using System.Collections.Generic;
using Acrux.Core.Input;
using Adk.Mvvm;
using BuildersToolkit.Client.ViewModel.Editor.ToolSettings;

namespace BuildersToolkit.Client.ViewModel.Editor.Operations
{
    /// <summary>The entries of the editor's Operations menu; their names are the menu items' command parameters.</summary>
    public enum EditorOperation
    {
        Fill,
        FillOutline,
        FillWalls,
        FillTop,
        FillBottom,
        FillNearest,
        Replace,
        ConvertArmor,
        Hollow,
        FillGaps,
        FillUnreachable,
        Paint,
        Gradient,
        Image,
        Noise,
        Autoshade,
        PaletteReplace,
        Analyze
    }

    /// <summary>
    /// The Operation window (<see cref="View.Editor.Operations.OperationView"/>): the options of the operation last
    /// picked in the Operations menu, titled by it, and the button that runs it on the selection.
    /// </summary>
    public sealed partial class OperationViewModel : EditorWindowViewModel
    {
        public OperationViewModel(Action apply) : base("OPERATION")
        {
            // Beside the Selection Options, which open with the selection it works on.
            OpenX = 650;
            OpenHeight = 420;
            ApplyCommand = new DelegateCommand(_ => apply());
            PropertyChanged += (_, property) =>
            {
                if (property == nameof(OperationName))
                    Title = OperationName ?? "";
            };
        }

        public ICommand ApplyCommand { get; }

        [PreviewWith("GRADIENT")] [ObservableProperty]
        string _operationName;

        [ObservableProperty]
        IReadOnlyList<SettingRowViewModel> _rows;

        [PreviewWith("Paint Gradient")] [ObservableProperty]
        string _applyText;

        [PreviewWith(true)] [ObservableProperty]
        bool _hasApply;
    }
}
