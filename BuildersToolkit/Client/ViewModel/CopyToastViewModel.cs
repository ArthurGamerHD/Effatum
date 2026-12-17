using Adk.Mvvm;
using VRageMath;

namespace BuildersToolkit.Client.ViewModel
{
    /// <summary>
    /// The toast a copy shows (<see cref="View.CopyToastView"/>): a frame around the copied blocks' model and a caption
    /// under it. <see cref="Hud.CopyToast"/> sizes it from 1080p and slides it in and out.
    /// </summary>
    public sealed partial class CopyToastViewModel : ObservableObject
    {
        [PreviewWith(true)] [ObservableProperty]
        bool _isShown;

        [PreviewWith("Copied 42 blocks")] [ObservableProperty]
        string _caption;

        [ObservableProperty]
        string _font = "Blue";

        [ObservableProperty]
        float _textScale = 0.68f;

        [ObservableProperty]
        float _backgroundOpacity = 0.9f;

        [ObservableProperty]
        float _toastWidth = 324f;

        [ObservableProperty]
        float _toastHeight = 108f;

        [ObservableProperty]
        float _captionHeight = 28f;

        [ObservableProperty]
        Vector4 _borderThickness = new Vector4(2f);

        [ObservableProperty]
        Vector4 _captionMargin = new Vector4(10f, 0f, 10f, 0f);
    }
}
