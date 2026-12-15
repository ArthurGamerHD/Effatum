using VRage.Game.ModAPI;
using VRage.Game.ModAPI.Interfaces;
using VRage.ModAPI;
using VRageMath;

namespace BuildersToolkit.Client.Building
{
    /// <summary>
    /// The block a ray hit. A door's leaf or a turret's barrel is a subpart, an entity of its own hanging from its
    /// block (or from another subpart): the block it hangs from counts as hit.
    /// </summary>
    public static class AimHit
    {
        /// <returns>The block hit, or null; <paramref name="cell"/> is the block's cell the hit lies in.</returns>
        public static IMySlimBlock GetBlock(IHitInfo hit, out Vector3I cell)
        {
            cell = Vector3I.Zero;
            if (hit == null)
                return null;
            var grid = hit.HitEntity as IMyCubeGrid;
            if (grid != null)
            {
                // Step a little into the surface that was hit, so the point lies in the block's cell, not its
                // neighbour's.
                Vector3D inside = hit.Position - (Vector3D)hit.Normal * (grid.GridSize * 0.1);
                cell = grid.WorldToGridInteger(inside);
                return grid.GetCubeBlock(cell);
            }

            for (IMyEntity entity = hit.HitEntity; entity != null; entity = entity.Parent)
            {
                var host = entity as IMyCubeBlock;
                if (host == null)
                    continue;
                // A subpart may reach outside its block's cells (an open door's leaf, a turret's barrel).
                cell = Vector3I.Clamp(host.CubeGrid.WorldToGridInteger(hit.Position), host.Min, host.Max);
                return host.SlimBlock;
            }
            return null;
        }
    }
}
