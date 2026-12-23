using Acrux.Controls;

namespace BuildersToolkit.Client.View.Editor.ToolSettings
{
    public sealed partial class ShapeSettingsView : UserControl, IDropDownView
    {
        public ShapeSettingsView()
        {
            InitializeComponent();
        }

        public bool IsDropDownOpen => ShapeBox.IsDropDownOpen;
    }
}
