using Acrux.Controls;

namespace BuildersToolkit.Client.View.Editor.Environment
{
    public sealed partial class EnvironmentView : UserControl
    {
        public EnvironmentView()
        {
            InitializeComponent();
        }

        /// <summary>The weather drop-down is open: its list may reach past the window.</summary>
        internal bool IsDropDownOpen => WeatherBox.IsDropDownOpen;
    }
}
