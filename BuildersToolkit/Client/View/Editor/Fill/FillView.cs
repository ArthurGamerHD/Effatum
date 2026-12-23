using System.Collections.Generic;
using Acrux.Controls;
using Acrux.Core;
using Acrux.Core.Input;
using Acrux.Interactivity;
using Adk.Mvvm;
using BuildersToolkit.Client.View.Converters;
using BuildersToolkit.Client.ViewModel.Editor.Fill;
using VRageMath;

namespace BuildersToolkit.Client.View.Editor.Fill
{
    public sealed partial class FillView : UserControl
    {
        // The picker's samples: Buttons of this class in its palette panel, in PaletteColors order.
        const string SWATCH = "color-swatch";
        const string SELECTED = "selected";

        FillViewModel _model;

        public FillView()
        {
            Resources.Add(LocKeyConverter.KEY, new LocKeyConverter());
            InitializeComponent();
            Picker.PointerPressed += OnPickerPressed;
        }

        /// <summary>A drop-down is open: its list may reach past the window.</summary>
        internal bool IsDropDownOpen => BlockBox.IsDropDownOpen || SkinBox.IsDropDownOpen;

        // DataContext changes raise no OnPropertyChanged; the dock sets it before the view is added.
        protected override void OnLoaded(RoutedEventArgs e)
        {
            base.OnLoaded(e);
            Follow(DataContext as FillViewModel);
        }

        protected override void OnUnloaded(RoutedEventArgs e)
        {
            Follow(null);
            base.OnUnloaded(e);
        }

        void Follow(FillViewModel model)
        {
            if (ReferenceEquals(model, _model))
                return;
            if (_model != null)
                _model.PropertyChanged -= OnModelChanged;
            _model = model;
            if (_model != null)
                _model.PropertyChanged += OnModelChanged;
            ShowSelected();
        }

        // A sample pressed selects its slot (the sample's own click still sets the colour); right-pressed, it is reset to
        // its default. By its place among the samples, so slots of one colour stay apart.
        void OnPickerPressed(object sender, PointerPressedEventArgs e)
        {
            Follow(DataContext as FillViewModel);
            bool reset = e.Properties.PointerUpdateKind == PointerUpdateKind.RightButtonPressed;
            if (_model == null || (!reset && !e.Properties.IsLeftButtonPressed))
                return;
            for (var element = e.Source as VisualElement; element != null && !ReferenceEquals(element, Picker);
                 element = element.Parent)
            {
                var swatch = element as Button;
                if (swatch == null || !swatch.Classes.Contains(SWATCH))
                    continue;
                int index = IndexOf(swatch.Parent.VisualChildren, swatch);
                if (index < 0)
                    return;
                if (reset)
                    _model.ResetSlot?.Invoke(index);
                else
                    _model.SelectedSlot = index;
                return;
            }
        }

        void OnModelChanged(ObservableObject model, string property)
        {
            if (property == nameof(FillViewModel.SelectedSlot))
                ShowSelected();
        }

        // The picker builds its samples while laying out (again for each new PaletteColors), without the mark.
        protected override Vector2 ArrangeOverride(Vector2 finalSize)
        {
            Vector2 arranged = base.ArrangeOverride(finalSize);
            ShowSelected();
            return arranged;
        }

        void ShowSelected()
        {
            if (_model == null)
                return;
            int index = 0;
            foreach (VisualElement element in Swatches(Picker))
            {
                var swatch = (Button)element;
                swatch.Classes.Set(SELECTED, index == _model.SelectedSlot);
                index++;
            }
        }

        static IEnumerable<VisualElement> Swatches(VisualElement parent)
        {
            foreach (VisualElement child in parent.VisualChildren)
            {
                var button = child as Button;
                if (button != null && button.Classes.Contains(SWATCH))
                    yield return child;
                else
                    foreach (VisualElement swatch in Swatches(child))
                        yield return swatch;
            }
        }

        static int IndexOf(IReadOnlyList<VisualElement> elements, VisualElement element)
        {
            for (int i = 0; i < elements.Count; i++)
                if (ReferenceEquals(elements[i], element))
                    return i;
            return -1;
        }
    }
}
