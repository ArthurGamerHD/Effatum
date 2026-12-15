using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel
{
    /// <summary>
    /// One hint row, from a fixed pool (hidden rows are unused). A simple row is "[icon] - text" at the centre of the
    /// screen, its icon the mouse with the used part highlighted (<see cref="Controls.MouseIcon"/>) or a key cap; a
    /// complex row in the tool panel is "[chord] text", or a status line with no key.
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

        // The mouse parts lit for this row: a button, the wheel pressed, or the wheel turned (with arrows).
        [PreviewWith(true, false, false, false)] [ObservableProperty]
        bool _isLeft;

        [PreviewWith(false, true, false, false)] [ObservableProperty]
        bool _isRight;

        [PreviewWith(false, false, true, false)] [ObservableProperty]
        bool _isMiddle;

        [PreviewWith(false)] [ObservableProperty]
        bool _isScroll;

        [PreviewWith("White")] [ObservableProperty]
        string _font = "White";

        [PreviewWith(0.7f)] [ObservableProperty]
        float _textScale = 0.7f;

        [PreviewWith(27f)] [ObservableProperty]
        float _iconSize = 27f;
    }
}
