using Acrux.Controls;

namespace BuildersToolkit.Client.View.Editor.ToolSettings
{
    public sealed partial class BoxInputSettingsView : UserControl, IDropDownView
    {
        public BoxInputSettingsView()
        {
            InitializeComponent();
        }

        public bool IsDropDownOpen => BoxInputBox.IsDropDownOpen;
    }
}
