using Acrux.Controls;

namespace BuildersToolkit.Client.View.Editor.Environment
{
    public sealed partial class EnvironmentView : UserControl
    {
        public EnvironmentView()
        {
            InitializeComponent();
            
            PatternBox.SelectionChanged += OnPatternBoxOnSelectionChanged;
        }

        private void OnPatternBoxOnSelectionChanged(object s, SelectionChangedEventArgs e)
        {
            PatternColor.IsVisible = PatternBox.SelectedIndex > 0;
        }

        public override void Dispose()
        {
            PatternBox.SelectionChanged -= OnPatternBoxOnSelectionChanged;
            base.Dispose();
        }

        /// <summary>A drop-down is open: its list may reach past the window.</summary>
        internal bool IsDropDownOpen => WeatherBox.IsDropDownOpen || PatternBox.IsDropDownOpen || AxisBox.IsDropDownOpen;
    }
}
