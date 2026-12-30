using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel.Editor.ToolSettings
{
    /// <summary>
    /// A row of the tool settings window, built by the code generator from a tool's settings data context
    /// (Editor.ToolSettings.ToolSettingsAttribute); its view comes from <see cref="View.Editor.ToolSettings.SettingRowLocator"/>.
    /// </summary>
    public abstract partial class SettingRowViewModel : ObservableObject
    {
        [PreviewWith("Label")] [ObservableProperty]
        string _label;

        [ObservableProperty]
        string _tooltip;

        [PreviewWith(true)] [ObservableProperty]
        bool _isVisible = true;

        [PreviewWith(true)] [ObservableProperty]
        bool _isEnabled = true;
    }

    /// <summary>A section title.</summary>
    public sealed partial class SectionRowViewModel : SettingRowViewModel
    {
    }

    /// <summary>A switch.</summary>
    public sealed partial class ToggleRowViewModel : SettingRowViewModel
    {
        [PreviewWith(true)] [ObservableProperty]
        bool _isChecked;

        /// <summary>On, and risky to leave on.</summary>
        [PreviewWith(false)] [ObservableProperty]
        bool _isDanger;
    }

    /// <summary>A drop-down.</summary>
    public sealed partial class ChoiceRowViewModel : SettingRowViewModel
    {
        [PreviewWith("Option")] [ObservableProperty]
        System.Collections.Generic.IReadOnlyList<string> _items;

        [PreviewWith(0)] [ObservableProperty]
        int _selectedIndex;
    }

    /// <summary>A number box.</summary>
    public sealed partial class NumberRowViewModel : SettingRowViewModel
    {
        [PreviewWith(9.0)] [ObservableProperty]
        double _value;

        [ObservableProperty]
        double _minimum = double.MinValue;

        [ObservableProperty]
        double _maximum = double.MaxValue;

        [PreviewWith(1.0)] [ObservableProperty]
        double _increment = 1;

        /// <summary>Its numbers can have many digits.</summary>
        [PreviewWith(false)] [ObservableProperty]
        bool _isLong;
    }

    /// <summary>Three number boxes: a cell, or a size.</summary>
    public sealed partial class CellsRowViewModel : SettingRowViewModel
    {
        [PreviewWith(2.0)] [ObservableProperty]
        double _x;

        [PreviewWith(0.0)] [ObservableProperty]
        double _y;

        [PreviewWith(-1.0)] [ObservableProperty]
        double _z;

        [PreviewWith(true)] [ObservableProperty]
        bool _isYEnabled = true;
    }

    /// <summary>A button.</summary>
    public sealed partial class ButtonRowViewModel : SettingRowViewModel
    {
        public Acrux.Core.Input.ICommand Command { get; set; }
    }

    /// <summary>A box to type a text of several lines in.</summary>
    public sealed partial class TextBoxRowViewModel : SettingRowViewModel
    {
        [PreviewWith("EFFATUM")] [ObservableProperty]
        string _text;

        [PreviewWith(128)] [ObservableProperty]
        int _maxLength = 128;

        [PreviewWith(true)] [ObservableProperty]
        bool _acceptsReturn = true;
    }

    /// <summary>A colour, picked in a folded picker.</summary>
    public sealed partial class ColorRowViewModel : SettingRowViewModel
    {
        [ObservableProperty]
        VRageMath.Color _color = VRageMath.Color.White;
    }

    /// <summary>A direction on a sphere, in degrees (<see cref="Common.Editing.SphereAngles"/>).</summary>
    public sealed partial class DirectionRowViewModel : SettingRowViewModel
    {
        [PreviewWith(40.0)] [ObservableProperty]
        double _azimuth;

        [PreviewWith(30.0)] [ObservableProperty]
        double _elevation;
    }

    /// <summary>A picture of what the settings make.</summary>
    public sealed partial class PatternRowViewModel : SettingRowViewModel
    {
        [ObservableProperty]
        Common.Editing.PatternImage _image;
    }

    /// <summary>A name and what it amounts to: a line of a report, not a setting.</summary>
    public sealed partial class InfoRowViewModel : SettingRowViewModel
    {
        [PreviewWith("128 (12.5%)")] [ObservableProperty]
        string _value;
    }
}
