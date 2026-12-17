using Acrux.Controls;
using VRageMath;

namespace BuildersToolkit.Client.View
{
    public sealed partial class CopyToastView : UserControl
    {
        public CopyToastView()
        {
            InitializeComponent();
        }

        // Where CopyToast draws the model, in the tree's units as last arranged: the frame, and its part above the
        // caption band.
        internal RectangleF FrameBounds => Frame.Bounds;

        internal RectangleF ModelBounds
        {
            get
            {
                RectangleF frame = Frame.Bounds;
                return new RectangleF(frame.X, frame.Y, frame.Width, CaptionBand.Bounds.Y - frame.Y);
            }
        }

        internal float FrameHeight => Frame.Height ?? 0f;
    }
}
