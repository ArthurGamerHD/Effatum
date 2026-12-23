using Acrux.Controls;

namespace BuildersToolkit.Client.View.Editor.Fill
{
    public sealed partial class FillView : UserControl
    {
        public FillView()
        {
            InitializeComponent();
        }

        /// <summary>A drop-down is open: its list may reach past the window.</summary>
        internal bool IsDropDownOpen => BlockBox.IsDropDownOpen || SkinBox.IsDropDownOpen;
    }
}
