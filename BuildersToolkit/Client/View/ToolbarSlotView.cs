using Acrux.Controls;

namespace BuildersToolkit.Client.View
{
    public sealed partial class ToolbarSlotView : UserControl
    {
        public ToolbarSlotView()
        {
            InitializeComponent();
        }

        // Vanilla's blink (MyGuiGridItem.blinkingTransparency) is a curve over real time that style animations, stepped
        // by frames, cannot match: HudView sets it every frame.
        internal float BlinkOpacity
        {
            set { SlotBackground.Opacity = value; }
        }
    }
}
