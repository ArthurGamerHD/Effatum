using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel.Editor.Footer
{
    /// <summary>One keybind tip in the editor's footer: the chord and what it does.</summary>
    public sealed partial class HintViewModel : ObservableObject
    {
        [PreviewWith("Left Click", "Ctrl+Left Click", "Ctrl+Right Click", "WASD", "Alt+Scroll", "Right Shift")]
        [ObservableProperty]
        string _key;

        [PreviewWith("Turn", "Orbit", "Pan", "Fly", "Speed", "Close")] [ObservableProperty]
        string _text;

        /// <summary>Some tips show only while they apply, as the gizmo's modifiers while it has the mouse.</summary>
        [PreviewWith(true)] [ObservableProperty]
        bool _isShown = true;
    }
}
