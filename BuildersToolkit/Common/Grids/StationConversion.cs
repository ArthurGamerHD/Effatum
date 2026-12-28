using Sandbox.Game.Entities;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Common.Grids
{
    /// <summary>
    /// Turns ships into stations and back. Run on the server and on every client: MyCubeGrid.ConvertToStatic and
    /// OnConvertToDynamic are broadcast events mods cannot raise, and the ModAPI's IsStatic setter goes through a
    /// request the server refuses itself on a dedicated server (HasConversionRights).
    /// </summary>
    public static class StationConversion
    {
        /// <summary>
        /// Stops the grid, as ConvertToStatic refuses a moving grid, and makes it static. The grid becomes an
        /// unsupported station (IsUnsupportedStation): later splits leave it static.
        /// </summary>
        public static void MakeStatic(IMyCubeGrid grid)
        {
            if (grid.Closed || grid.IsStatic)
                return;
            if (grid.Physics != null)
            {
                grid.Physics.LinearVelocity = Vector3.Zero;
                grid.Physics.AngularVelocity = Vector3.Zero;
            }
            ((MyCubeGrid)grid).ConvertToStatic();
        }

        public static void MakeShip(IMyCubeGrid grid)
        {
            // OnConvertToDynamic uses the rigid body unchecked.
            if (grid.Closed || !grid.IsStatic || grid.Physics == null || !grid.Physics.HasRigidBody)
                return;
            ((MyCubeGrid)grid).OnConvertToDynamic();
        }
    }
}
