using System;
using Acrux.Core.Input;
using Adk.Mvvm;
using BuildersToolkit.Common.Editing;
using VRageMath;

namespace BuildersToolkit.Client.ViewModel.Editor.ToolSettings
{
    /// <summary>
    /// The colours of a gradient, one of them selected to be edited: <see cref="SelectedColor"/> and
    /// <see cref="SelectedPosition"/> follow it, and edit it when set.
    /// </summary>
    public sealed partial class GradientRowViewModel : SettingRowViewModel
    {
        public GradientRowViewModel()
        {
            AddCommand = new DelegateCommand(_ => Add());
            RemoveCommand = new DelegateCommand(_ => Remove());
            ReverseCommand = new DelegateCommand(_ => Reverse());
            PropertyChanged += (_, property) => OnChanged(property);
        }

        [ObservableProperty]
        ColorRamp _ramp;

        [ObservableProperty]
        int _selectedIndex;

        [ObservableProperty]
        Color _selectedColor = Color.White;

        /// <summary>In percent.</summary>
        [PreviewWith(50.0)] [ObservableProperty]
        double _selectedPosition;

        [ObservableProperty]
        GradientMethod _method;

        [ObservableProperty]
        int _steps;

        [PreviewWith(true)] [ObservableProperty]
        bool _canAdd;

        [PreviewWith(true)] [ObservableProperty]
        bool _canRemove;

        public ICommand AddCommand { get; }
        public ICommand RemoveCommand { get; }
        public ICommand ReverseCommand { get; }

        bool _showing;

        bool HasSelection => Ramp != null && SelectedIndex >= 0 && SelectedIndex < Ramp.Count;

        void OnChanged(string property)
        {
            if (_showing)
                return;
            switch (property)
            {
                case nameof(Ramp):
                case nameof(SelectedIndex):
                    Show();
                    break;
                case nameof(SelectedColor):
                    if (HasSelection && Ramp[SelectedIndex].Color != SelectedColor)
                        Ramp = Ramp.Paint(SelectedIndex, SelectedColor);
                    break;
                case nameof(SelectedPosition):
                    if (HasSelection && !double.IsNaN(SelectedPosition) &&
                        SelectedPosition != Percent(Ramp[SelectedIndex].Position))
                    {
                        int moved;
                        Select(Ramp.Move(SelectedIndex, (float)(SelectedPosition / 100), out moved), moved);
                    }
                    break;
            }
        }

        void Show()
        {
            _showing = true;
            CanAdd = Ramp != null && Ramp.Count < ColorRamp.MAX_STOPS;
            CanRemove = Ramp != null && Ramp.Count > ColorRamp.MIN_STOPS;
            if (HasSelection)
            {
                SelectedColor = Ramp[SelectedIndex].Color;
                SelectedPosition = Percent(Ramp[SelectedIndex].Position);
            }
            _showing = false;
        }

        // Both at once: the index of one ramp is not that of the other.
        void Select(ColorRamp ramp, int index)
        {
            _showing = true;
            Ramp = ramp;
            SelectedIndex = index;
            Show();
        }

        void Add()
        {
            if (!CanAdd)
                return;
            int index;
            ColorRamp ramp = Ramp.Add(Ramp.WidestGap(), Method, out index);
            Select(ramp, index);
        }

        void Remove()
        {
            if (CanRemove && HasSelection)
                Select(Ramp.Remove(SelectedIndex), Math.Max(0, SelectedIndex - 1));
        }

        void Reverse()
        {
            if (HasSelection)
                Select(Ramp.Reverse(), Ramp.Count - 1 - SelectedIndex);
        }

        static double Percent(float position)
        {
            return Math.Round(position * 100);
        }
    }
}
