using System;
using System.Collections.Generic;
using Acrux.Core.Input;
using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel.Editor.ToolSettings
{
    /// <summary>
    /// Box Select's section of the tool settings window (<see cref="View.Editor.ToolSettings.BoxInputSettingsView"/>):
    /// Axiom's Box Select section, the box being made as numbers, and Shrink.
    /// </summary>
    public sealed partial class BoxInputSettingsViewModel : ObservableObject
    {
        public BoxInputSettingsViewModel(Action shrink)
        {
            ShrinkCommand = new DelegateCommand(_ => shrink());
        }

        public ICommand ShrinkCommand { get; }

        /// <summary>How the two rows of numbers give the box, as Axiom's Input.</summary>
        [PreviewWith("Position & Size")]
        public IReadOnlyList<string> BoxInputs { get; } = new[] { "Position & Size", "Start & End" };

        [PreviewWith(0)] [ObservableProperty]
        int _boxInputIndex;

        [PreviewWith("Position")] [ObservableProperty]
        string _firstLabel;

        [PreviewWith("Size")] [ObservableProperty]
        string _secondLabel;

        // The box's two rows, X Y Z each: its lowest cell and size, or its two ends.
        [PreviewWith(-3.0)] [ObservableProperty]
        double _first0;

        [PreviewWith(1.0)] [ObservableProperty]
        double _first1;

        [PreviewWith(4.0)] [ObservableProperty]
        double _first2;

        [PreviewWith(12.0)] [ObservableProperty]
        double _second0;

        [PreviewWith(3.0)] [ObservableProperty]
        double _second1;

        [PreviewWith(8.0)] [ObservableProperty]
        double _second2;

        /// <summary>A box is being made: the numbers and Shrink work on it.</summary>
        [PreviewWith(true)] [ObservableProperty]
        bool _hasBox;
    }
}
