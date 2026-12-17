using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel
{
    /// <summary>
    /// One row of the tool picker: a tool's icon in a vanilla-styled slot and its name. The picker shows every tool
    /// but the slot's own, in order; the highlighted row draws like a selected vanilla slot.
    /// </summary>
    public sealed partial class ToolPickerItemViewModel : ObservableObject
    {
        [PreviewWith("Clone", "Stack", "Smear", "Extrude")] [ObservableProperty]
        string _name;

        [PreviewWith("BuildersToolkit_Clone", "BuildersToolkit_Stack", "BuildersToolkit_Smear", "BuildersToolkit_Extrude")]
        [ObservableProperty]
        string _icon;

        [PreviewWith(false, true, false, false)] [ObservableProperty]
        bool _isHighlighted;
    }
}
