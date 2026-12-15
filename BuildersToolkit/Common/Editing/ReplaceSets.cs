using System.Collections.Generic;
using BuildersToolkit.Common.Grids;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Common.Editing
{
    public enum ReplaceMode
    {
        /// <summary>The aimed block (and its mirrors).</summary>
        Single,
        /// <summary>The aimed block and the blocks of its type connected to it (Ctrl).</summary>
        Connected,
        /// <summary>Every block of the aimed block's type on its grid (Ctrl+Shift).</summary>
        Grid
    }

    /// <summary>
    /// The blocks a Replace takes, from coordinates alone: the client highlights them, the server replaces what it
    /// finds itself for the same coordinates.
    /// </summary>
    public static class ReplaceSets
    {
        /// <summary>The most blocks one replace takes.</summary>
        public const int MAX_BLOCKS = 8096;

        public static HashSet<IMySlimBlock> Find(IMyCubeGrid grid, Vector3I cell, ReplaceMode mode,
            List<CellTransform> mirrors)
        {
            switch (mode)
            {
                case ReplaceMode.Connected:
                    return EraseSets.Connected(grid, cell, mirrors, MAX_BLOCKS);
                case ReplaceMode.Grid:
                    return SameType(grid, cell);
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
                if (mirrored != null && mirrored.BlockDefinition.Id == start.BlockDefinition.Id)
                    blocks.Add(mirrored);
            }

            return blocks;
        }

        static HashSet<IMySlimBlock> SameType(IMyCubeGrid grid, Vector3I cell)
        {
            var blocks = new HashSet<IMySlimBlock>();
            IMySlimBlock start = grid.GetCubeBlock(cell);
            if (start == null)
                return blocks;
            var type = start.BlockDefinition.Id;
            var all = new List<IMySlimBlock>();
            grid.GetBlocks(all, block => block.BlockDefinition.Id == type);
            foreach (var block in all)
            {
                if (blocks.Count >= MAX_BLOCKS)
                    break;
                blocks.Add(block);
            }

            return blocks;
        }
    }
}
