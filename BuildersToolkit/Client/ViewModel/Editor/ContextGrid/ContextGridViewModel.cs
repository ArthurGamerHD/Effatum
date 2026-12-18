using System;
using Acrux.Core.Input;
using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel.Editor.ContextGrid
{
    /// <summary>
    /// The editor's context grid window (<see cref="View.Editor.ContextGrid.ContextGridView"/>), titled by the grid's
    /// name: what the grid is, and symmetry.
    /// </summary>
    public sealed partial class ContextGridViewModel : EditorWindowViewModel
    {
        public ContextGridViewModel(Action toggleSymmetry)
        {
            SymmetryCommand = new DelegateCommand(_ => toggleSymmetry());
        }

        public ICommand SymmetryCommand { get; }

        [PreviewWith("Static Grid 7727")] [ObservableProperty]
        string _gridName;

        [PreviewWith("Large grid, station")] [ObservableProperty]
        string _gridInfo;

        [PreviewWith("Symmetry: Off")] [ObservableProperty]
        string _symmetryText;
    }
}
