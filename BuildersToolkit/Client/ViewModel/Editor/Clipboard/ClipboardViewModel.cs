using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel.Editor.Clipboard
{
    /// <summary>
    /// The editor's Clipboard window (<see cref="View.Editor.Clipboard.ClipboardView"/>): always shown, with a turning
    /// model of the copied blocks (<see cref="Client.Editor.EditorClipboard"/> draws it) or a warning while nothing is
    /// copied.
    /// </summary>
    public sealed partial class ClipboardViewModel : EditorWindowViewModel
    {
        public ClipboardViewModel() : base("CLIPBOARD")
        {
        }

        public override bool HasClearBackground => true;

        [PreviewWith(true)] [ObservableProperty]
        bool _hasContent;

        [PreviewWith(false)] [ObservableProperty]
        bool _isEmpty = true;

        [PreviewWith("42 large blocks")] [ObservableProperty]
        string _caption;
    }
}
