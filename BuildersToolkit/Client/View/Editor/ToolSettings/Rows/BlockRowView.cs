using Acrux.Controls;
using Acrux.Interactivity;
using BuildersToolkit.Client.ViewModel.Editor.ToolSettings;

namespace BuildersToolkit.Client.View.Editor.ToolSettings
{
    public sealed partial class BlockRowView : UserControl
    {
        BlockRowViewModel _model;

        public BlockRowView()
        {
            InitializeComponent();
            // A flyout has its data context only while open, so its IsOpen cannot be bound.
            Picker.Flyout.Opened = () => SetOpen(true);
            Picker.Flyout.Closed = () => SetOpen(false);
        }

        /// <summary>The menu is open: it reaches past the window.</summary>
        internal bool IsDropDownOpen => Picker.Flyout.IsOpen;

        protected override void OnLoaded(RoutedEventArgs e)
        {
            base.OnLoaded(e);
            Follow(DataContext as BlockRowViewModel);
        }

        protected override void OnUnloaded(RoutedEventArgs e)
        {
            Follow(null);
            base.OnUnloaded(e);
        }

        void Follow(BlockRowViewModel model)
        {
            if (ReferenceEquals(model, _model))
                return;
            if (_model != null)
                _model.PropertyChanged -= OnModelChanged;
            _model = model;
            if (_model != null)
                _model.PropertyChanged += OnModelChanged;
        }

        void SetOpen(bool open)
        {
            Follow(DataContext as BlockRowViewModel);
            if (_model != null)
                _model.IsOpen = open;
        }

        void OnModelChanged(object sender, string property)
        {
            if (property == nameof(BlockRowViewModel.IsOpen) && !_model.IsOpen)
                Picker.Flyout.Close();
        }
    }
}
