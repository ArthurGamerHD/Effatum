using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel
{
    /// <summary>
    /// The toast a copy shows (<see cref="View.CopyToastView"/>): a frame around the copied blocks' model and a caption
    /// under it. <see cref="Hud.CopyToast"/> times it and draws the model.
    /// </summary>
    public sealed partial class CopyToastViewModel : ObservableObject
    {
        [PreviewWith(true)] [ObservableProperty]
        bool _isShown;

        [PreviewWith("Copied 42 blocks")] [ObservableProperty]
        string _caption;
    }
}
