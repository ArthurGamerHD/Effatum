using BuildersToolkit.Client.Keybinding;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Client.Editing;
using System;
using System.Collections.Generic;
using VRageMath;

namespace BuildersToolkit.Client.Tools
{
    /// <summary>
    /// Repeats the selection's blocks along the grid axes: each wheel notch toward the camera direction adds a layer
    /// of copies right past the last one (the selection's size along that axis), a notch back removes one. Each axis
    /// keeps its own count, so stacking along two or three axes fills a rectangle or a box of copies. A Clone that
    /// places many copies at once, with the same symmetry mirroring and undo; it keeps the selection after confirming,
    /// with the stack emptied, to stack again.
    /// </summary>
    public sealed class StackTool : PlacementToolBase
    {
        // The copies along each axis, signed: negative counts go the other way.
        Vector3I _steps;

        protected override PlacementKind Kind => PlacementKind.Stack;


        protected override bool SelectionFollows => false;

        protected override bool CanTurnAndAim => false;

        protected override bool HasEdit => _steps != Vector3I.Zero;

        protected override void ResetPlacing()
        {
            _steps = Vector3I.Zero;
        }

        protected override void OnConfirmed()
        {
            _steps = Vector3I.Zero;
        }

        protected override void Scroll(Vector3I axis, int notches)
        {
            _steps += axis * notches;
        }

        protected override void GetOffsets(List<Vector3I> offsets)
        {
            if (_steps == Vector3I.Zero)
                return;
            BoundingBoxI source = PlacedBox(Vector3I.Zero);
            Vector3I size = source.Max - source.Min + Vector3I.One;

            for (int x = 0; x <= Math.Abs(_steps.X); x++)
            for (int y = 0; y <= Math.Abs(_steps.Y); y++)
            for (int z = 0; z <= Math.Abs(_steps.Z); z++)
            {
                if (x == 0 && y == 0 && z == 0)
                    continue;
                offsets.Add(new Vector3I(x * Math.Sign(_steps.X) * size.X, y * Math.Sign(_steps.Y) * size.Y,
                    z * Math.Sign(_steps.Z) * size.Z));
            }
        }

        protected override void AddPlacingHints(List<ToolHint> hints)
        {
            Keybinds.Placement.Nudge.AddHint(hints, "Stack");
            if (_steps == Vector3I.Zero)
                return;
            int x = Math.Abs(_steps.X) + 1, y = Math.Abs(_steps.Y) + 1, z = Math.Abs(_steps.Z) + 1;
            hints.Add(ToolHint.Status("Copies: " + (x * y * z - 1) + " (" + x + " x " + y + " x " + z + ")"));
        }
    }
}
