using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel
{
    /// <summary>One keybind tip in the editor's footer: the chord and what it does.</summary>
    public sealed partial class EditorHintViewModel : ObservableObject
    {
        [PreviewWith("Left Click", "Ctrl+Left Click", "Ctrl+Right Click", "WASD", "Alt+Scroll", "Right Shift")]
        [ObservableProperty]
        string _key;

        [PreviewWith("Turn", "Orbit", "Pan", "Fly", "Speed", "Close")] [ObservableProperty]
        string _text;
    }
}
