using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel.Editor.Clipboard
{
    public sealed partial class ClipboardViewModel : EditorWindowViewModel
    {
        public ClipboardViewModel() : base("CLIPBOARD")
        {
        }

        [PreviewWith(true)] [ObservableProperty]
        bool _hasContent;

        [PreviewWith(false)] [ObservableProperty]
        bool _isEmpty = true;

        [PreviewWith("42 large blocks")] [ObservableProperty]
        string _caption;
    }
}
