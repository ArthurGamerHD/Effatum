using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel
{
    /// <summary>The toolkit's whole HUD (<see cref="View.HudView"/>): the view models of its parts.</summary>
    // Design only: the preview shows the tool picker open, listing four tools, and four hints under the crosshair
    // (the rows' values are the items' own).
    [PreviewWith("Slot.IsPickerOpen", true)]
    [PreviewWith("Slot.Tools", 4)]
    [PreviewWith("Hints.HasSimple", true)]
    [PreviewWith("Hints.Simple", 4)]
    public sealed partial class HudViewModel : ObservableObject
    {
        public HudViewModel(ToolbarSlotViewModel slot, ToolHintsViewModel hints, FailureToastViewModel failure)
        {
            Slot = slot;
            Hints = hints;
            Failure = failure;
        }

        public ToolbarSlotViewModel Slot { get; }
        public ToolHintsViewModel Hints { get; }
        public ToolOptionsViewModel Options { get; } = new ToolOptionsViewModel();
        public BuildModesViewModel Modes { get; } = new BuildModesViewModel();
        public CopyToastViewModel Toast { get; } = new CopyToastViewModel();
        public FailureToastViewModel Failure { get; }
    }
}
