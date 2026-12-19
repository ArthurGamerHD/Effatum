using System;
using Acrux.Core.Input;
using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel.Editor.ToolSettings
{
    /// <summary>
    /// Move Pivot's section of the tool settings window (<see cref="View.Editor.ToolSettings.PivotSettingsView"/>):
    /// the new pivot, as numbers, and its actions.
    /// </summary>
    public sealed partial class PivotSettingsViewModel : ObservableObject
    {
        public PivotSettingsViewModel(Action confirm, Action reset)
        {
            ConfirmCommand = new DelegateCommand(_ => confirm());
            ResetCommand = new DelegateCommand(_ => reset());
        }

        public ICommand ConfirmCommand { get; }
        public ICommand ResetCommand { get; }

        // The new pivot, X Y Z, in cells from the current one.
        [PreviewWith(2.0)] [ObservableProperty]
        double _pivot0;

        [PreviewWith(0.0)] [ObservableProperty]
        double _pivot1;

        [PreviewWith(-1.0)] [ObservableProperty]
        double _pivot2;

        /// <summary>A new pivot is picked, to be confirmed.</summary>
        [PreviewWith(true)] [ObservableProperty]
        bool _hasPendingPivot;
    }
}
