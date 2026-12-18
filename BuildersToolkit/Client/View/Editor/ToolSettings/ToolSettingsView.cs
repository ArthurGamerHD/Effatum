using Acrux.Controls;

namespace BuildersToolkit.Client.View.Editor.ToolSettings
{
    public sealed partial class ToolSettingsView : UserControl
    {
        public ToolSettingsView()
        {
            InitializeComponent();
        }

        /// <summary>A drop-down is open: its list may reach past the window.</summary>
        internal bool IsDropDownOpen => BoxInputBox.IsDropDownOpen || SelectionModeBox.IsDropDownOpen;
    }
}
