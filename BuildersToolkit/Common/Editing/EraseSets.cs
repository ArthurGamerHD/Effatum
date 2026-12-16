using System;
using System.Collections.Generic;
using BuildersToolkit.Common.Grids;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Common.Editing
{
    /// <summary>
    /// The blocks an Erase takes, from coordinates alone: the client highlights them, the server erases what it finds
    /// itself for the same coordinates.
    /// </summary>
    public static class EraseSets
    {
        /// <summary>The most blocks one connected erase takes (per mirror), nearest the aimed block first.</summary>
        public const int MAX_CONNECTED = 64;

        static readonly Vector3I[] Directions =
        {
            Vector3I.UnitX, -Vector3I.UnitX, Vector3I.UnitY, -Vector3I.UnitY, Vector3I.UnitZ, -Vector3I.UnitZ
        };

        /// <summary>
        /// The block at <paramref name="cell"/> and the blocks of its type connected to it (side by side, through any
        /// chain), and the same in every mirror.
        /// </summary>
        public static HashSet<IMySlimBlock> Connected(IMyCubeGrid grid, Vector3I cell, List<CellTransform> mirrors,
            int limit = MAX_CONNECTED)
        {
            return Connected(grid, cell, mirrors, limit,
                (start, next) => next.BlockDefinition.Id == start.BlockDefinition.Id);
        }

        /// <summary>
        /// As <see cref="Connected(IMyCubeGrid, Vector3I, List{CellTransform}, int)"/>, with the blocks taken
        /// being those <paramref name="alike"/> accepts (given the block the flood started from, then the candidate).
        /// </summary>
        public static HashSet<IMySlimBlock> Connected(IMyCubeGrid grid, Vector3I cell, List<CellTransform> mirrors,
            int limit, Func<IMySlimBlock, IMySlimBlock, bool> alike)
        {
            var blocks = new HashSet<IMySlimBlock>();
            IMySlimBlock start = grid.GetCubeBlock(cell);
            if (start == null)
                return blocks;
            Flood(grid, start, blocks, limit, alike);
            foreach (var mirror in mirrors)
            {
                IMySlimBlock mirrored = grid.GetCubeBlock(mirror.Transform(cell));
                if (mirrored != null && !blocks.Contains(mirrored))
                    Flood(grid, mirrored, blocks, limit, alike);
            }

            return blocks;
        }

        public static HashSet<IMySlimBlock> Region(IMyCubeGrid grid, BoundingBoxI box, List<CellTransform> mirrors)
        {
            var regions = new List<BoundingBoxI> { box };
            foreach (var mirror in mirrors)
                regions.Add(mirror.Transform(box.Min, box.Max));

            var found = new List<IMySlimBlock>();
            GridBlocks.GetIntersecting(grid, regions, found);
            return new HashSet<IMySlimBlock>(found);
        }

        static void Flood(IMyCubeGrid grid, IMySlimBlock start, HashSet<IMySlimBlock> blocks, int limit,
            Func<IMySlimBlock, IMySlimBlock, bool> alike)
        {
            var queue = new Queue<IMySlimBlock>();
            queue.Enqueue(start);
            blocks.Add(start);
            int taken = 1;
            while (queue.Count > 0 && taken < limit)
            {
                IMySlimBlock block = queue.Dequeue();
                for (int x = block.Min.X; x <= block.Max.X; x++)
                for (int y = block.Min.Y; y <= block.Max.Y; y++)
                for (int z = block.Min.Z; z <= block.Max.Z; z++)
                {
                    foreach (var direction in Directions)
                    {
                        IMySlimBlock next = grid.GetCubeBlock(new Vector3I(x, y, z) + direction);
                        if (next == null || next == block || !alike(start, next) || !blocks.Add(next))
                            continue;
                        queue.Enqueue(next);
                        if (++taken >= limit)
                            return;
                    }
                }
            }
        }
    }
}
