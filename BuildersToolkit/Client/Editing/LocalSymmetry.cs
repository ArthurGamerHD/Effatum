using System.Collections.Generic;
using BuildersToolkit.Common.Grids;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;

namespace BuildersToolkit.Client.Editing
{
    public static class LocalSymmetry
    {
        /// <summary>The vanilla symmetry mode of this player's cube builder: sent with each job.</summary>
        public static bool IsOn => MyAPIGateway.CubeBuilder != null && MyAPIGateway.CubeBuilder.UseSymmetry;

        public static void GetMirrors(IMyCubeGrid grid, List<CellTransform> mirrors)
        {
            GridSymmetry.GetMirrors(grid, IsOn, mirrors);
        }
    }
}
