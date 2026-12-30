using Acrux.Controls;
using Acrux.Core;

namespace BuildersToolkit.Client.View.Editor.ToolSettings
{
    public sealed partial class ToolSettingsView : UserControl
    {
        public ToolSettingsView()
        {
            InitializeComponent();
        }

        /// <summary>A drop-down is open: its list may reach past the window.</summary>
        internal bool IsDropDownOpen => HasOpenDropDown(RowHost);

        internal static bool HasOpenDropDown(VisualElement element)
        {
            var box = element as ComboBox;
            if (box != null)
                return box.IsDropDownOpen;
            var block = element as BlockRowView;
            if (block != null)
                return block.IsDropDownOpen;
            foreach (VisualElement child in element.VisualChildren)
                if (HasOpenDropDown(child))
                    return true;
            return false;
        }
    }
}
