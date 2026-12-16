using BuildersToolkit.Client.Keybinding;
using BuildersToolkit.Common.Editing;
using System;
using System.Collections.Generic;
using VRageMath;

namespace BuildersToolkit.Client.Tools
{
    /// <summary>
    /// Drags copies of the selection's blocks along a path, like a brush: each wheel notch steps one cell along the
    /// axis nearest the camera direction and the matching fraction along the others, so the path follows the camera
    /// at any angle (diagonals included) and bends as the camera turns. Copies are rounded to cells, overlap and
    /// merge: a block lands only where no copy or original is yet. Scrolling back removes steps. A Stack with free
    /// direction and overlapping copies; it keeps the selection after confirming, with the path emptied.
    /// </summary>
    public sealed class SmearTool : PlacementToolBase
    {
        // The path's points, in cells from the originals, unrounded: one per step.
        readonly List<Vector3D> _path = new List<Vector3D>();

        protected override PlacementKind Kind => PlacementKind.Smear;


        protected override bool SelectionFollows => false;

        protected override bool CanTurnAndAim => false;


        protected override bool DrawsEveryCopy => false;

        protected override bool HasEdit => _path.Count > 0;

        protected override void ResetPlacing()
        {
            _path.Clear();
        }

        protected override void OnConfirmed()
        {
            _path.Clear();
        }

        protected override Vector3D ArrowDirection(Vector3I axis)
        {
            return CameraDirection();
        }

        protected override void Scroll(Vector3I axis, int notches)
        {
            if (notches < 0)
            {
                int remove = Math.Min(-notches, _path.Count);
                _path.RemoveRange(_path.Count - remove, remove);
                return;
            }

            // One cell along the dominant axis per step, the others in proportion: a line with no gaps.
            Vector3D direction = CameraDirection();
            Vector3D abs = Vector3D.Abs(direction);
            double dominant = Math.Max(abs.X, Math.Max(abs.Y, abs.Z));
            if (dominant <= 0)
                return;
            Vector3D step = direction / dominant;
            for (int i = 0; i < notches; i++)
                _path.Add((_path.Count > 0 ? _path[_path.Count - 1] : Vector3D.Zero) + step);
        }

        protected override void GetOffsets(List<Vector3I> offsets)
        {
            Vector3I last = Vector3I.Zero;
            foreach (var point in _path)
            {
                Vector3I offset = Vector3I.Round(point);
                if (offset == last)
                    continue;
                offsets.Add(offset);
                last = offset;
            }
        }

        protected override void AddPlacingHints(List<ToolHint> hints)
        {
            Keybinds.Placement.Nudge.AddHint(hints, "Smear");
            if (_path.Count > 0)
                hints.Add(ToolHint.Status("Steps: " + _path.Count));
        }
    }
}
