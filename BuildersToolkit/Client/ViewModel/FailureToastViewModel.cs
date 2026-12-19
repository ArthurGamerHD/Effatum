using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel
{
    /// <summary>
    /// The red toast a failed action shows (<see cref="View.FailureToastView"/>), on the HUD and in the editor alike:
    /// <see cref="Hud.FailureToast"/> shows and times it.
    /// </summary>
    public sealed partial class FailureToastViewModel : ObservableObject
    {
        [PreviewWith(true)] [ObservableProperty]
        bool _isShown;

        [PreviewWith("Action failed")] [ObservableProperty]
        string _title;

        [PreviewWith("Not moved: it would hit Large Grid 4521")] [ObservableProperty]
        string _reason;
    }
}
