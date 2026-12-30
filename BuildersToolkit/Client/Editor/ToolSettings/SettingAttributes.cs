using System;

namespace BuildersToolkit.Client.Editor.ToolSettings
{
    /// <summary>
    /// A tool's settings data context: a partial class whose members marked with a <see cref="SettingAttribute"/> become
    /// rows of the tool settings window, in declaration order. The Effatum code generator implements
    /// <see cref="IToolSettings"/> for it: <see cref="IToolSettings.Refresh"/> writes what was edited in a row to its
    /// member, calls the class's optional <c>partial void OnRefresh()</c>, then shows the members' current values.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    sealed class ToolSettingsAttribute : Attribute
    {
    }

    /// <summary>What every row can take besides its value, by member name (each read every refresh).</summary>
    abstract class SettingAttribute : Attribute
    {
        protected SettingAttribute(string label)
        {
            Label = label;
        }

        public string Label { get; private set; }

        public string Tooltip { get; set; }

        /// <summary>A bool member: the row is shown only while it is true.</summary>
        public string VisibleWhen { get; set; }

        /// <summary>A bool member: the row can be used only while it is true.</summary>
        public string EnabledWhen { get; set; }

        /// <summary>A string member that gives the label in place of <see cref="Label"/>.</summary>
        public string LabelFrom { get; set; }
    }

    /// <summary>A section title, shown above the member's row.</summary>
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Method, Inherited = false)]
    sealed class SectionAttribute : Attribute
    {
        public SectionAttribute(string title)
        {
        }

        /// <summary>A bool member: the title is shown only while it is true.</summary>
        public string VisibleWhen { get; set; }
    }

    /// <summary>A switch, on a bool property.</summary>
    [AttributeUsage(AttributeTargets.Property, Inherited = false)]
    sealed class ToggleAttribute : SettingAttribute
    {
        public ToggleAttribute(string label) : base(label)
        {
        }

        /// <summary>Turning it on is risky: its label is red while it is.</summary>
        public bool IsDanger { get; set; }
    }

    /// <summary>
    /// A drop-down, on an int property (the index) or an enum property (its members in order, named from their
    /// identifiers with spaces between words, unless <see cref="Items"/> names them).
    /// </summary>
    [AttributeUsage(AttributeTargets.Property, Inherited = false)]
    sealed class ChoiceAttribute : SettingAttribute
    {
        public ChoiceAttribute(string label) : base(label)
        {
        }

        /// <summary>The names shown, in order.</summary>
        public string[] Items { get; set; }

        /// <summary>A member giving the names shown, an IReadOnlyList of string, for lists that change.</summary>
        public string ItemsFrom { get; set; }
    }

    /// <summary>A number box, on an int, float or double property.</summary>
    [AttributeUsage(AttributeTargets.Property, Inherited = false)]
    sealed class NumberAttribute : SettingAttribute
    {
        public NumberAttribute(string label) : base(label)
        {
            Minimum = double.MinValue;
            Maximum = double.MaxValue;
            Increment = 1;
        }

        public double Minimum { get; set; }

        public double Maximum { get; set; }

        public double Increment { get; set; }

        /// <summary>Its numbers can have many digits: the box is wider.</summary>
        public bool IsLong { get; set; }
    }

    /// <summary>Three number boxes, X Y Z, on a Vector3I property.</summary>
    [AttributeUsage(AttributeTargets.Property, Inherited = false)]
    sealed class CellsAttribute : SettingAttribute
    {
        public CellsAttribute(string label) : base(label)
        {
        }

        /// <summary>A bool member: the Y box can be used only while it is true.</summary>
        public string YEnabledWhen { get; set; }
    }

    /// <summary>A button, on a method without parameters.</summary>
    [AttributeUsage(AttributeTargets.Method, Inherited = false)]
    sealed class ButtonAttribute : SettingAttribute
    {
        public ButtonAttribute(string label) : base(label)
        {
        }
    }

    // A block picked by its icon, on a MyCubeBlockDefinition property (null: none).
    [AttributeUsage(AttributeTargets.Property, Inherited = false)]
    sealed class BlockAttribute : SettingAttribute
    {
        public BlockAttribute(string label) : base(label)
        {
        }

        // A member giving the blocks offered, an IReadOnlyList of them; a new list when they change.
        public string BlocksFrom { get; set; }
    }

    [AttributeUsage(AttributeTargets.Property, Inherited = false)]
    sealed class ColorAttribute : SettingAttribute
    {
        public ColorAttribute(string label) : base(label)
        {
        }
    }

    [AttributeUsage(AttributeTargets.Property, Inherited = false)]
    sealed class GradientAttribute : SettingAttribute
    {
        public GradientAttribute(string label) : base(label)
        {
        }

        // The members that say how the bar shows the colours blending.
        public string MethodFrom { get; set; }

        public string StepsFrom { get; set; }
    }

    [AttributeUsage(AttributeTargets.Property, Inherited = false)]
    sealed class DirectionAttribute : SettingAttribute
    {
        public DirectionAttribute(string label) : base(label)
        {
        }
    }

    [AttributeUsage(AttributeTargets.Property, Inherited = false)]
    sealed class PatternAttribute : SettingAttribute
    {
        public PatternAttribute() : base(null)
        {
        }
    }

    [AttributeUsage(AttributeTargets.Property, Inherited = false)]
    sealed class TextBoxAttribute : SettingAttribute
    {
        public TextBoxAttribute(string label) : base(label)
        {
            MaxLength = 128;
        }

        public int MaxLength { get; set; }

        public bool SingleLine { get; set; }
    }
}
