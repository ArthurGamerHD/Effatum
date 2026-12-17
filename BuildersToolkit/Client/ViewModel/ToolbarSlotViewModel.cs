using System.Collections.Generic;
using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel
{
    /// <summary>
    /// The view model of <see cref="View.ToolbarSlotView"/> (the toolkit's slot beside the vanilla toolbar), of
    /// <see cref="View.ToolPickerView"/> (the tool list held open with Alt) and of
    /// <see cref="View.PickedToolNameView"/> (the slot's tool's name while the list is open).
    /// </summary>
    public sealed partial class ToolbarSlotViewModel : ObservableObject
    {
        public ToolbarSlotViewModel(IReadOnlyList<ToolPickerItemViewModel> tools)
        {
            Tools = tools;
        }

        /// <summary>Every tool but the slot's own, in order.</summary>
        public IReadOnlyList<ToolPickerItemViewModel> Tools { get; }

        [PreviewWith("BuildersToolkit_Move")] [ObservableProperty]
        string _toolIcon;

        /// <summary>The key that selects the slot.</summary>
        [ObservableProperty]
        string _keyLabel = "'";

        /// <summary>The slot is selected or blinking, or the open picker's highlight is on it.</summary>
        [PreviewWith(false)] [ObservableProperty]
        bool _isHighlighted;

        [PreviewWith(true)] [ObservableProperty]
        bool _isPickerOpen;

        [PreviewWith("Move")] [ObservableProperty]
        string _pickedName;
    }
}
