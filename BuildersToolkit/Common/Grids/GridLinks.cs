using System.Collections.Generic;
using Sandbox.ModAPI;
using SpaceEngineers.Game.ModAPI;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using IMyShipConnector = Sandbox.ModAPI.IMyShipConnector;

namespace BuildersToolkit.Common.Grids
{
    /// <summary>
    /// The grids the editor's Move carries along with the one picked: by mechanical parts (rotors, hinges, pistons,
    /// suspensions), by connectors and by magnetic locks (landing gear, magnetic plates), each when asked. Clients see
    /// the same links, so the preview and the server agree.
    /// </summary>
    public static class GridLinks
    {
        static readonly List<IMyCubeGrid> Mechanical = new List<IMyCubeGrid>();
        static readonly List<IMySlimBlock> Blocks = new List<IMySlimBlock>();

        /// <summary>Puts <paramref name="grid"/> and the grids joined to it as asked into <paramref name="result"/>.</summary>
        public static void Collect(IMyCubeGrid grid, bool connected, bool magnetic, bool mechanical,
            List<IMyCubeGrid> result)
        {
            result.Clear();
            var seen = new HashSet<IMyCubeGrid>();
            var open = new Queue<IMyCubeGrid>();
            seen.Add(grid);
            open.Enqueue(grid);
            while (open.Count > 0)
            {
                IMyCubeGrid current = open.Dequeue();
                result.Add(current);
                if (mechanical)
                {
                    Mechanical.Clear();
                    MyAPIGateway.GridGroups.GetGroup(current, GridLinkTypeEnum.Mechanical, Mechanical);
                    foreach (IMyCubeGrid other in Mechanical)
                        if (seen.Add(other))
                            open.Enqueue(other);
                    Mechanical.Clear();
                }
                if (!connected && !magnetic)
                    continue;
                foreach (IMyCubeBlock block in FatBlocks(current))
                {
                    if (!(block is IMyShipConnector ? connected : magnetic))
                        continue;
                    IMyCubeGrid other = LockedTo(block) as IMyCubeGrid;
                    if (other != null && !other.MarkedForClose && seen.Add(other))
                        open.Enqueue(other);
                }
            }
        }

        /// <summary>What a connector or landing gear block holds on to: a grid, a voxel, or null.</summary>
        public static IMyEntity LockedTo(IMyCubeBlock block)
        {
            var connector = block as IMyShipConnector;
            if (connector != null)
                return connector.Status == Sandbox.ModAPI.Ingame.MyShipConnectorStatus.Connected &&
                       connector.OtherConnector != null
                    ? connector.OtherConnector.CubeGrid
                    : null;
            var gear = block as IMyLandingGear;
            if (gear == null || !gear.IsLocked)
                return null;
            IMyEntity attached = gear.GetAttachedEntity();
            return attached != null ? attached.GetTopMostParent() : null;
        }

        /// <summary>The grid's blocks that are entities (connectors, rotors, ...): armor is left out.</summary>
        public static List<IMyCubeBlock> FatBlocks(IMyCubeGrid grid)
        {
            Blocks.Clear();
            grid.GetBlocks(Blocks, b => b.FatBlock != null);
            var result = new List<IMyCubeBlock>(Blocks.Count);
            foreach (IMySlimBlock block in Blocks)
                result.Add(block.FatBlock);
            Blocks.Clear();
            return result;
        }
    }
}
