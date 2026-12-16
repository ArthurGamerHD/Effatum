using System.Collections.Generic;
using BuildersToolkit.Common.Grids;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Common.Editing
{
    public enum PaintMode
    {
        /// <summary>The aimed block (and its mirrors).</summary>
        Single,
        /// <summary>The aimed block and the blocks of its colour connected to it (Ctrl).</summary>
        Connected,
        /// <summary>Every block of the aimed block's colour on its grid (Shift).</summary>
        SameColor,
        /// <summary>Every block of the grid (Ctrl+Shift).</summary>
        Grid
    }

    /// <summary>
    /// The blocks a Paint takes, from coordinates alone: the client highlights them, the server paints what it finds
    /// itself for the same coordinates.
    /// </summary>
    public static class PaintSets
    {
        /// <summary>The most blocks one connected or same-colour paint takes.</summary>
        public const int MAX_BLOCKS = 65536;

        // Colours are stored as floats; a small tolerance keeps blocks painted from the same slot equal after a
        // save and load.
        const float COLOR_TOLERANCE = 0.001f;

        public static PaintMode ModeFor(bool ctrl, bool shift)
        {
            if (ctrl && shift)
                return PaintMode.Grid;
            if (shift)
                return PaintMode.SameColor;
            return ctrl ? PaintMode.Connected : PaintMode.Single;
        }

        public static bool SameColor(Vector3 a, Vector3 b)
        {
            return Vector3.IsZero(a - b, COLOR_TOLERANCE);
        }

        public static HashSet<IMySlimBlock> Find(IMyCubeGrid grid, Vector3I cell, PaintMode mode,
            List<CellTransform> mirrors)
        {
            switch (mode)
            {
                case PaintMode.Connected:
                    return EraseSets.Connected(grid, cell, mirrors, MAX_BLOCKS,
                        (start, next) => SameColor(start.ColorMaskHSV, next.ColorMaskHSV));
                case PaintMode.SameColor:
                    return AllOfColor(grid, cell);
                case PaintMode.Grid:
                    return All(grid, cell);
                default:
                    return Single(grid, cell, mirrors);
            }
        }

        static HashSet<IMySlimBlock> Single(IMyCubeGrid grid, Vector3I cell, List<CellTransform> mirrors)
        {
            var blocks = new HashSet<IMySlimBlock>();
            IMySlimBlock start = grid.GetCubeBlock(cell);
            if (start == null)
                return blocks;
            blocks.Add(start);
            foreach (var mirror in mirrors)
            {
                IMySlimBlock mirrored = grid.GetCubeBlock(mirror.Transform(cell));
                if (mirrored != null)
                    blocks.Add(mirrored);
            }

            return blocks;
        }

        static HashSet<IMySlimBlock> AllOfColor(IMyCubeGrid grid, Vector3I cell)
        {
            var blocks = new HashSet<IMySlimBlock>();
            IMySlimBlock start = grid.GetCubeBlock(cell);
            if (start == null)
                return blocks;
            Vector3 color = start.ColorMaskHSV;
            var all = new List<IMySlimBlock>();
            grid.GetBlocks(all, block => SameColor(block.ColorMaskHSV, color));
            foreach (var block in all)
            {
                if (blocks.Count >= MAX_BLOCKS)
                    break;
                blocks.Add(block);
            }

            return blocks;
        }

        static HashSet<IMySlimBlock> All(IMyCubeGrid grid, Vector3I cell)
        {
            if (grid.GetCubeBlock(cell) == null)
                return new HashSet<IMySlimBlock>();
            var all = new List<IMySlimBlock>();
            grid.GetBlocks(all);
            return new HashSet<IMySlimBlock>(all);
        }
    }
}
