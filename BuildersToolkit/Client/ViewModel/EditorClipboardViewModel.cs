using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel
{
    /// <summary>
    /// The editor's clipboard panel: always shown, with a turning model of the copied blocks
    /// (<see cref="Editor.EditorClipboard"/> draws it) or a warning while nothing is copied.
    /// </summary>
    public sealed partial class EditorClipboardViewModel : ObservableObject
    {
        [PreviewWith(true)] [ObservableProperty]
        bool _hasContent;

        [PreviewWith(false)] [ObservableProperty]
        bool _isEmpty = true;

        [PreviewWith("42 large blocks")] [ObservableProperty]
        string _caption;
    }
}
