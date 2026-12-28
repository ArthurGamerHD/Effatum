using System.Collections.Generic;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace BuildersToolkit.Common.Grids
{
    /// <summary>Whether a grid's blocks are in the terrain, as the game's convert-to-ship test looks at them.</summary>
    public static class GridTerrain
    {
        static readonly List<IMySlimBlock> Blocks = new List<IMySlimBlock>();

        public static bool IsInside(IMyCubeGrid grid)
        {
            BoundingBoxD box = grid.WorldAABB;
            foreach (IMyEntity entity in MyAPIGateway.Entities.GetTopMostEntitiesInBox(ref box))
            {
                var voxel = entity as MyVoxelBase;
                if (voxel != null && IsInside(grid, MatrixD.Identity, voxel))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Any corner of a block's cell box, put through the world <paramref name="transform"/>, inside the voxel's solid.
        /// </summary>
        public static bool IsInside(IMyCubeGrid grid, MatrixD transform, MyVoxelBase voxel)
        {
            MatrixD matrix = grid.WorldMatrix * transform;
            double half = grid.GridSize * 0.5;
            Blocks.Clear();
            grid.GetBlocks(Blocks);
            try
            {
                foreach (IMySlimBlock block in Blocks)
                {
                    var box = new BoundingBoxD((Vector3D)block.Min * grid.GridSize - half,
                        (Vector3D)block.Max * grid.GridSize + half);
                    if (voxel.IsAnyAabbCornerInside(ref matrix, box))
                        return true;
                }
                return false;
            }
            finally
            {
                Blocks.Clear();
            }
        }
    }
}
