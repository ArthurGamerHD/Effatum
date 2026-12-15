using System.Collections.Generic;
using Adk.Mvvm;
using VRageMath;

namespace BuildersToolkit.Client.ViewModel
{
    /// <summary>
    /// The active tool's hints, split in two: <see cref="View.SimpleHintsView"/> (mouse and single keys, under the
    /// crosshair) and <see cref="View.ToolPanelView"/> (vanilla's context help look: the tool's icon and name, then
    /// its description and "[chord] action" lines, in the block info's place on the right).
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

        [PreviewWith(2f)] [ObservableProperty]
        float _spacing = 2f;

        [PreviewWith(true)] [ObservableProperty]
        bool _isPanelShown;

        [PreviewWith("MOVE")] [ObservableProperty]
        string _title;

        [PreviewWith("BuildersToolkit_Move")] [ObservableProperty]
        string _icon;

        [PreviewWith("Moves the selected blocks to a new place.\n\n[Ctrl+R] Rotate\n[Ctrl+F] Flip")]
        [ObservableProperty]
        string _helpText;

        [PreviewWith("Blue")] [ObservableProperty]
        string _font = "Blue";

        [PreviewWith(0.81f)] [ObservableProperty]
        float _titleScale = 0.81f;

        [PreviewWith(0.68f)] [ObservableProperty]
        float _textScale = 0.68f;

        [PreviewWith(0.9f)] [ObservableProperty]
        float _backgroundOpacity = 0.9f;

        // Layout, in pixels scaled from 1080p (vanilla's normalized sizes: x * 1440, y * 1080).
        [PreviewWith(324f)] [ObservableProperty]
        float _panelWidth = 324f;

        [PreviewWith(346f)] [ObservableProperty]
        float _panelHeight = 346f;

        [PreviewWith(80f)] [ObservableProperty]
        float _headerHeight = 80f;

        [PreviewWith(71f)] [ObservableProperty]
        float _iconSize = 71f;

        [PreviewWith("7 5 0 0")] [ObservableProperty]
        Vector4 _iconMargin = new Vector4(7f, 5f, 0f, 0f);

        [PreviewWith(58f)] [ObservableProperty]
        float _titleBand = 58f;

        [PreviewWith("86 0 7 0")] [ObservableProperty]
        Vector4 _titleMargin = new Vector4(86f, 0f, 7f, 0f);

        [PreviewWith("14 91 14 0")] [ObservableProperty]
        Vector4 _textMargin = new Vector4(14f, 91f, 14f, 0f);
    }
}
