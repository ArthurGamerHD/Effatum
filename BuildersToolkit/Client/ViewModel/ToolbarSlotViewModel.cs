using System.Collections.Generic;
using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel
{
    /// <summary>
    /// The view model of <see cref="View.ToolbarSlotView"/> (the toolkit's slot beside the vanilla toolbar) and of
    /// <see cref="View.ToolPickerView"/> (the tool list held open with Alt). Art, fonts and text scales follow the HUD
    /// definition, so both match the vanilla slots next to them.
    /// </summary>
    public sealed partial class ToolbarSlotViewModel : ObservableObject
    {
        public ToolbarSlotViewModel(IReadOnlyList<ToolPickerItemViewModel> tools)
        {
            Tools = tools;
        }

        public IReadOnlyList<ToolPickerItemViewModel> Tools { get; }

        [ObservableProperty]
        string _slotTexture = "ToolbarItem_normal";

        [PreviewWith("BuildersToolkit_Move")] [ObservableProperty]
        string _toolIcon;

        [ObservableProperty]
        string _keyLabel = "'";

        [ObservableProperty]
        string _keyFont = "Blue";

        [ObservableProperty]
        float _keyTextScale = 0.46f;

        [ObservableProperty]
        float _slotOpacity = 1f;

        [ObservableProperty]
        float _slotWidth = 54f;

        [ObservableProperty]
        float _slotHeight = 54f;

        [PreviewWith(true)] [ObservableProperty]
        bool _isPickerOpen;

        [PreviewWith("Move")] [ObservableProperty]
        string _pickedName;

        [ObservableProperty]
        string _pickedFont = "White";

        [ObservableProperty]
        float _pickedTextScale = 0.7f;

        [ObservableProperty]
        float _pickedRowHeight = 54f;

        [ObservableProperty]
        float _pickerSpacing = 2f;
    }
}
