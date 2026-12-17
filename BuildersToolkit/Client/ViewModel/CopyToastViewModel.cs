using Adk.Mvvm;
using VRageMath;

namespace BuildersToolkit.Client.ViewModel
{
    /// <summary>
    /// The toast a copy shows (<see cref="View.CopyToastView"/>): a frame around the copied blocks' model and a caption
    /// under it. <see cref="Hud.CopyToast"/> sizes it from 1080p and slides it in and out.
    /// </summary>
    // TODO: Fix generator to not need duplicated value/preview value
    public sealed partial class CopyToastViewModel : ObservableObject
    {
        [PreviewWith(true)] [ObservableProperty]
        bool _isShown;

        [PreviewWith("Copied 42 blocks")] [ObservableProperty]
        string _caption;

        [PreviewWith("Blue")] [ObservableProperty]
        string _font = "Blue";

        [PreviewWith(0.68f)] [ObservableProperty]
        float _textScale = 0.68f;

        [PreviewWith(0.9f)] [ObservableProperty]
        float _backgroundOpacity = 0.9f;

        [PreviewWith(324f)] [ObservableProperty]
        float _toastWidth = 324f;

        [PreviewWith(108f)] [ObservableProperty]
        float _toastHeight = 108f;

        [PreviewWith(28f)] [ObservableProperty]
        float _captionHeight = 28f;

        [PreviewWith("2 2 2 2")] [ObservableProperty]
        Vector4 _borderThickness = new Vector4(2f);

        [PreviewWith("10 0 10 0")] [ObservableProperty]
        Vector4 _captionMargin = new Vector4(10f, 0f, 10f, 0f);
    }
}
