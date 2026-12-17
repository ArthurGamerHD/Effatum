using Adk.Mvvm;
using VRageMath;

namespace BuildersToolkit.Client.ViewModel
{
    /// <summary>
    /// The toolkit's whole HUD (<see cref="View.HudView"/>): the view models of its parts and where each sits on the
    /// screen. <see cref="Hud.HudOverlay"/> sets the places every frame from the vanilla toolbar's layout.
    /// </summary>
    // Design only: the preview shows the tool picker open, listing four tools, and four hints under the crosshair
    // (the rows' values are the items' own).
    [PreviewWith("Slot.IsPickerOpen", true)]
    [PreviewWith("Slot.Tools", 4)]
    [PreviewWith("Hints.HasSimple", true)]
    [PreviewWith("Hints.Simple", 4)]
    public sealed partial class HudViewModel : ObservableObject
    {
        public HudViewModel(ToolbarSlotViewModel slot, ToolHintsViewModel hints)
        {
            Slot = slot;
            Hints = hints;
        }

        public ToolbarSlotViewModel Slot { get; }
        public ToolHintsViewModel Hints { get; }
        public ToolOptionsViewModel Options { get; } = new ToolOptionsViewModel();
        public BuildModesViewModel Modes { get; } = new BuildModesViewModel();
        public CopyToastViewModel Toast { get; } = new CopyToastViewModel();

        [PreviewWith("0 12 19 0")] [ObservableProperty]
        Vector4 _toastMargin;

        [PreviewWith("420 1012 0 0")] [ObservableProperty]
        Vector4 _slotMargin;

        [PreviewWith("0 0 1446 76")] [ObservableProperty]
        Vector4 _pickerMargin;

        [PreviewWith("0 610 0 0")] [ObservableProperty]
        Vector4 _simpleHintsMargin;

        [PreviewWith("0 302 19 0")] [ObservableProperty]
        Vector4 _panelMargin;

        [PreviewWith("0 1012 1508 0")] [ObservableProperty]
        Vector4 _pickedNameMargin;

        [PreviewWith("630 0 0 90")] [ObservableProperty]
        Vector4 _toolbarRowsMargin;

        [PreviewWith(660f)] [ObservableProperty]
        float _toolbarRowsWidth = 660f;

        [PreviewWith(4f)] [ObservableProperty]
        float _toolbarRowsSpacing = 4f;
    }
}
