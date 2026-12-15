using System.Collections.Generic;
using VRage.Game;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Common.Grids
{
    /// <summary>Block queries on a grid's cells: the client's previews and the server's edits find blocks alike.</summary>
    public static class GridBlocks
    {
        public static void GetIntersecting(IMyCubeGrid grid, IList<BoundingBoxI> regions, List<IMySlimBlock> result)
        {
            result.Clear();
            // Small regions (e.g. one per erased block): look their cells up. Large ones: scan the grid's blocks.
            long cells = 0;
            foreach (var region in regions)
            {
                Vector3I size = region.Max - region.Min + Vector3I.One;
                cells += (long)size.X * size.Y * size.Z;
            }

            if (cells > CELL_LOOKUP_LIMIT)
            {
                grid.GetBlocks(result, block => Intersects(block, regions));
                return;
            }

            var found = new HashSet<IMySlimBlock>();
            foreach (var region in regions)
                GetObstacles(grid, region.Min, region.Max, null, found);
            result.AddRange(found);
        }

        const long CELL_LOOKUP_LIMIT = 65536;

        public static void GetContained(IMyCubeGrid grid, BoundingBoxI region, List<IMySlimBlock> result)
        {
            result.Clear();
            grid.GetBlocks(result, block => region.Contains(block.Min) == ContainmentType.Contains &&
                                            region.Contains(block.Max) == ContainmentType.Contains);
        }

        public static bool Intersects(IMySlimBlock block, IList<BoundingBoxI> regions)
        {
            var cells = new BoundingBoxI(block.Min, block.Max);
            foreach (var region in regions)
                if (region.Intersects(ref cells))
                    return true;
            return false;
        }

        /// <summary>A block's builder for re-adding it: a copy, without its entity id (the game assigns a new one).</summary>
        public static MyObjectBuilder_CubeBlock Capture(IMySlimBlock block)
        {
            var builder = block.GetObjectBuilder(true);
            builder.EntityId = 0;
            return builder;
        }

        public static bool GetObstacles(IMyCubeGrid grid, Vector3I min, Vector3I max, HashSet<IMySlimBlock> ignored,
            HashSet<IMySlimBlock> result)
        {
            bool any = false;
            for (int x = min.X; x <= max.X; x++)
            for (int y = min.Y; y <= max.Y; y++)
            for (int z = min.Z; z <= max.Z; z++)
            {
                var block = grid.GetCubeBlock(new Vector3I(x, y, z));
                if (block != null && (ignored == null || !ignored.Contains(block)))
                {
                    result.Add(block);
                    any = true;
                }
            }

            return any;
        }

        public static bool IsFree(IMyCubeGrid grid, Vector3I min, Vector3I max, HashSet<IMySlimBlock> ignored)
        {
            for (int x = min.X; x <= max.X; x++)
            for (int y = min.Y; y <= max.Y; y++)
            for (int z = min.Z; z <= max.Z; z++)
            {
                var block = grid.GetCubeBlock(new Vector3I(x, y, z));
                if (block != null && (ignored == null || !ignored.Contains(block)))
                    return false;
            }

            return true;
        }
    }
}
