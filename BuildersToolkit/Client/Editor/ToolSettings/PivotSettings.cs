using BuildersToolkit.Common.Grids;
using VRageMath;

namespace BuildersToolkit.Client.Editor.ToolSettings
{
    /// <summary>A direction of the context grid as it is now, in the game's terms (Forward is -Z).</summary>
    enum GridDirection
    {
        Forward,
        Backward,
        Left,
        Right,
        Up,
        Down
    }

    /// <summary>Move Pivot's new pivot: its cell, and which of the grid's current directions become its forward and up.</summary>
    [ToolSettings]
    sealed partial class PivotSettings
    {
        static readonly Vector3I[] Directions =
        {
            -Vector3I.UnitZ, Vector3I.UnitZ, -Vector3I.UnitX, Vector3I.UnitX, Vector3I.UnitY, -Vector3I.UnitY
        };

        readonly PivotTool _tool;

        public PivotSettings(PivotTool tool)
        {
            _tool = tool;
        }

        [Section("New Pivot")]
        [Cells("Cell", Tooltip = "The new pivot, in cells from the current one")]
        public Vector3I Cell
        {
            get { return _tool.Pending; }
            set { _tool.Pending = value; }
        }

        [Choice("Forward", Tooltip = "The grid's direction, as it is now, that becomes its forward")]
        public GridDirection Forward
        {
            get { return Of(-_tool.Rotation.Z); }
            set
            {
                Vector3I forward = Directions[(int)value];
                Vector3I up = _tool.Rotation.Y;
                if (GridRotation.Dot(forward, up) != 0)
                {
                    Vector3I oldForward = -_tool.Rotation.Z;
                    up = GridRotation.Dot(forward, oldForward) == 0 ? oldForward : Perpendicular(forward);
                }
                _tool.Rotation = PivotTool.FromForwardUp(forward, up);
            }
        }

        [Choice("Up", Tooltip = "The grid's direction, as it is now, that becomes its up")]
        public GridDirection Up
        {
            get { return Of(_tool.Rotation.Y); }
            set
            {
                Vector3I up = Directions[(int)value];
                Vector3I forward = -_tool.Rotation.Z;
                if (GridRotation.Dot(forward, up) != 0)
                {
                    Vector3I oldUp = _tool.Rotation.Y;
                    forward = GridRotation.Dot(up, oldUp) == 0 ? oldUp : Perpendicular(up);
                }
                _tool.Rotation = PivotTool.FromForwardUp(forward, up);
            }
        }

        bool HasPending => _tool.HasPending;

        [Section("Actions")]
        [Button("Confirm", EnabledWhen = nameof(HasPending))]
        void Confirm()
        {
            _tool.Confirm();
        }

        [Button("Reset", EnabledWhen = nameof(HasPending))]
        void Reset()
        {
            _tool.Cancel();
        }

        static GridDirection Of(Vector3I direction)
        {
            for (int i = 0; i < Directions.Length; i++)
                if (Directions[i] == direction)
                    return (GridDirection)i;
            return GridDirection.Forward;
        }

        static Vector3I Perpendicular(Vector3I direction)
        {
            return direction.Y == 0 ? Vector3I.UnitY : -Vector3I.UnitZ;
        }
    }
}
