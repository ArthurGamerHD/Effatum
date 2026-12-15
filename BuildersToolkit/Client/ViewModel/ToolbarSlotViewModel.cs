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

        [PreviewWith("ToolbarItem_normal")] [ObservableProperty]
        string _slotTexture = "ToolbarItem_normal";

        [PreviewWith("BuildersToolkit_Move")] [ObservableProperty]
        string _toolIcon;

        [PreviewWith("'")] [ObservableProperty]
        string _keyLabel = "'";

        [PreviewWith("Blue")] [ObservableProperty]
        string _keyFont = "Blue";

        [PreviewWith(0.46f)] [ObservableProperty]
        float _keyTextScale = 0.46f;

        [PreviewWith(1f)] [ObservableProperty]
        float _slotOpacity = 1f;

        [PreviewWith(54f)] [ObservableProperty]
        float _slotWidth = 54f;

        [PreviewWith(54f)] [ObservableProperty]
        float _slotHeight = 54f;

        [PreviewWith(true)] [ObservableProperty]
        bool _isPickerOpen;

        [PreviewWith("Move")] [ObservableProperty]
        string _pickedName;

        [PreviewWith("White")] [ObservableProperty]
        string _pickedFont = "White";

        [PreviewWith(0.7f)] [ObservableProperty]
        float _pickedTextScale = 0.7f;

        [PreviewWith(54f)] [ObservableProperty]
        float _pickedRowHeight = 54f;

        [PreviewWith(2f)] [ObservableProperty]
        float _pickerSpacing = 2f;
    }
}
