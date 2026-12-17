using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel
{
    /// <summary>
    /// One simple hint row under the crosshair, from a fixed pool (hidden rows are unused): "[icon] - text", its icon
    /// the mouse with the used part lit (<see cref="Controls.MouseIcon"/>) or a key cap.
    /// </summary>
    public sealed partial class HintItemViewModel : ObservableObject
    {
        [PreviewWith(true)] [ObservableProperty]
        bool _isShown;

        [PreviewWith("First Corner", "Second Corner", "Move", "Delete")] [ObservableProperty]
        string _text;

        [PreviewWith("Delete")] [ObservableProperty]
        string _keyText;

        [PreviewWith(false, false, false, true)] [ObservableProperty]
        bool _isKey;

        [PreviewWith(true, true, true, false)] [ObservableProperty]
        bool _isMouse;

        // The mouse parts used by this row: a button, the wheel pressed, or the wheel turned.
        [PreviewWith(true, false, false, false)] [ObservableProperty]
        bool _isLeft;

        [PreviewWith(false, true, false, false)] [ObservableProperty]
        bool _isRight;

        [PreviewWith(false, false, true, false)] [ObservableProperty]
        bool _isMiddle;

        [PreviewWith(false)] [ObservableProperty]
        bool _isScroll;
    }
}
