using System.Collections.Generic;
using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel
{
    /// <summary>
    /// The active tool's hints, split in two: <see cref="View.SimpleHintsView"/> (mouse and single keys, under the
    /// crosshair) and <see cref="View.ToolPanelView"/> (the tool's icon and name, then its description and
    /// "[chord] action" lines, in the block info's place on the right).
    /// </summary>
    public sealed partial class ToolHintsViewModel : ObservableObject
    {
        public ToolHintsViewModel(IReadOnlyList<HintItemViewModel> simple)
        {
            Simple = simple;
        }

        public IReadOnlyList<HintItemViewModel> Simple { get; }

        [PreviewWith(true)] [ObservableProperty]
        bool _hasSimple;

        [PreviewWith(true)] [ObservableProperty]
        bool _isPanelShown;

        [PreviewWith("MOVE")] [ObservableProperty]
        string _title;

        [PreviewWith("BuildersToolkit_Move")] [ObservableProperty]
        string _icon;

        [PreviewWith("Moves the selected blocks to a new place.\n\n[Ctrl+R] Rotate\n[Ctrl+F] Flip")]
        [ObservableProperty]
        string _helpText;
    }
}
