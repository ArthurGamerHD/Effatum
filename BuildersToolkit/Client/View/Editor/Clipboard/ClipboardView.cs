using Acrux.Controls;

namespace BuildersToolkit.Client.View.Editor.Clipboard
{
    public sealed partial class ClipboardView : UserControl
    {
        public ClipboardView()
        {
            InitializeComponent();
        }

        /// <summary>The model's frame is shown: the window is open.</summary>
        internal bool ShowsModel => Window.IsExpanded;

        /// <summary>Where the model goes, in the tree's units, as last arranged.</summary>
        internal VRageMath.RectangleF FrameBounds => Frame.Bounds;
    }
}
