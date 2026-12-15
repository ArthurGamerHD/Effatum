using Sandbox.Game.Entities;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Common.Grids
{
    /// <summary>
    /// Turns back into a station a grid the game made a ship after an edit split blocks off it. Run on the server and
    /// on every client: MyCubeGrid.ConvertToStatic is a broadcast event mods cannot raise, and the ModAPI's
    /// IsStatic setter goes through a request the server refuses itself on a dedicated server (HasConversionRights).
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
    }
}
