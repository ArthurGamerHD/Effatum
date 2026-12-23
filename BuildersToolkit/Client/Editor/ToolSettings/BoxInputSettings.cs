using System;
using BuildersToolkit.Client.Editing;
using VRageMath;

namespace BuildersToolkit.Client.Editor.ToolSettings
{
    /// <summary>
    /// Box Select's numbers, which set the box: Position & Size gives the lowest cell and the size, Start & End the
    /// box's two ends (Axiom's Input).
    /// </summary>
    [ToolSettings]
    sealed partial class BoxInputSettings
    {
        readonly EditorSelection _selection;
        readonly Action _shrink;

        public BoxInputSettings(EditorSelection selection, Action shrink)
        {
            _selection = selection;
            _shrink = shrink;
        }

        [Section("Box Select")]
        [Choice("Input", Items = new[] { "Position & Size", "Start & End" })]
        public int Input { get; set; }

        bool StartEnd => Input == 1;

        bool HasBox => _selection.HasBox;

        string FirstLabel => StartEnd ? "Start" : "Position";

        string SecondLabel => StartEnd ? "End" : "Size";

        [Cells("Position", LabelFrom = nameof(FirstLabel), EnabledWhen = nameof(HasBox))]
        public Vector3I First
        {
            get
            {
                if (!_selection.HasBox)
                    return Vector3I.Zero;
                return StartEnd ? _selection.First : _selection.Min;
            }
            set
            {
                if (!_selection.HasBox)
                    return;
                if (StartEnd)
                    _selection.SetCorners(value, _selection.Second);
                else
                    _selection.SetBounds(value, value + _selection.Size - Vector3I.One);
            }
        }

        [Cells("Size", LabelFrom = nameof(SecondLabel), EnabledWhen = nameof(HasBox))]
        public Vector3I Second
        {
            get
            {
                if (!_selection.HasBox)
                    return Vector3I.Zero;
                return StartEnd ? _selection.Second : _selection.Size;
            }
            set
            {
                if (!_selection.HasBox)
                    return;
                if (StartEnd)
                    _selection.SetCorners(_selection.First, value);
                else
                    _selection.SetBounds(_selection.Min, _selection.Min + Vector3I.Max(value, Vector3I.One) - Vector3I.One);
            }
        }

        [Button("Shrink", EnabledWhen = nameof(HasBox), Tooltip = "Removes the box's outer layers that hold no blocks")]
        void Shrink()
        {
            _shrink();
        }
    }
}
