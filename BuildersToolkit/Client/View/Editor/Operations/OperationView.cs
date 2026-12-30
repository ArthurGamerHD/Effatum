using Acrux.Controls;
using BuildersToolkit.Client.View.Editor.ToolSettings;

namespace BuildersToolkit.Client.View.Editor.Operations
{
    public sealed partial class OperationView : UserControl
    {
        public OperationView()
        {
            InitializeComponent();
        }

        // An open drop-down's list may reach past the window.
        internal bool IsDropDownOpen => ToolSettingsView.HasOpenDropDown(RowHost);
    }
}
