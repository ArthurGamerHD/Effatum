using Acrux.Controls;

namespace BuildersToolkit.Client.View.Editor.ToolSettings
{
    public sealed partial class SelectionSettingsView : UserControl, IDropDownView
    {
        public SelectionSettingsView()
        {
            InitializeComponent();
        }

        public bool IsDropDownOpen => SelectionModeBox.IsDropDownOpen;
    }
}
