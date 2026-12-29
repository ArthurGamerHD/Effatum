using System;
using Acrux.Core.Input;
using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel.Editor.Tools
{
    /// <summary>
    /// One cell of the Tools window's grid: a tool's icon, lit while it is the current tool; a click picks it. Its
    /// tooltip names the tool and says how it works.
    /// </summary>
    public sealed partial class ToolItemViewModel : ObservableObject
    {
        public ToolItemViewModel(Action select)
        {
            SelectCommand = new DelegateCommand(_ => select());
        }

        public ICommand SelectCommand { get; }

        [PreviewWith("Box Select\nSelects the box between two blocks.")] [ObservableProperty]
        string _toolTip;

        [PreviewWith("BuildersToolkit_BoxSelection")] [ObservableProperty]
        string _icon;

        /// <summary>A character shown in place of the icon, for a tool without one.</summary>
        [ObservableProperty]
        string _glyph;

        [PreviewWith(true)] [ObservableProperty]
        bool _isSelected;
    }
}
