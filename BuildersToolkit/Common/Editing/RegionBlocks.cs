using System.Collections.Generic;
using BuildersToolkit.Common.Grids;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Common.Editing
{
    /// <summary>The blocks of a selection: the client counts and lists those the server edits.</summary>
    public static class RegionBlocks
    {
        /// <summary>The blocks with a cell in the selection.</summary>
        public static List<IMySlimBlock> In(IMyCubeGrid grid, CellMask mask)
        {
            var blocks = new List<IMySlimBlock>();
            grid.GetBlocks(blocks, block => mask.Intersects(block.Min, block.Max));
            return blocks;
        }

        public static IEnumerable<Vector3I> Cells(IMySlimBlock block)
        {
            for (int x = block.Min.X; x <= block.Max.X; x++)
            for (int y = block.Min.Y; y <= block.Max.Y; y++)
            for (int z = block.Min.Z; z <= block.Max.Z; z++)
                yield return new Vector3I(x, y, z);
        }

        /// <summary>Whether the selection and its mirrors are few enough cells to go through.</summary>
        public static bool FitsMirrored(IList<BoundingBoxI> regions, IList<CellTransform> mirrors)
        {
            if (CellBoxes.Volume(regions) > RegionLimits.MAX_CELLS)
                return false;
            BoundingBoxI bounds = CellBoxes.Bounds(regions);
            var all = new List<BoundingBoxI> { bounds };
            foreach (CellTransform mirror in mirrors)
                all.Add(mirror.Transform(bounds.Min, bounds.Max));
            return CellBoxes.Volume(CellBoxes.Bounds(all)) <= RegionLimits.MAX_BOUNDS;
        }

        public static string Count(int blocks)
        {
            return blocks + (blocks == 1 ? " block" : " blocks");
        }
    }
}
