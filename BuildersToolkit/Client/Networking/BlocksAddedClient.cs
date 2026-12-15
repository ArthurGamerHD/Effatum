using System.Collections.Generic;
using Adk.Utils;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Common.Networking;
using Generated;
using Sandbox.Definitions;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;

namespace BuildersToolkit.Client.Networking
{
    /// <summary>
    /// The client's half of the server's GridSync: builds the blocks the server's jobs added. The game's removal
    /// events travel separately, so a block whose cells are still taken waits for them to clear.
    /// </summary>
    internal static class BlocksAddedClient
    {
        const int WAIT_TICKS = 600;

        sealed class Waiting
        {
            public long GridId;
            public MyObjectBuilder_CubeBlock Builder;
            public int Ticks;
        }

        static readonly List<Waiting> Pending = new List<Waiting>();
        static readonly Dictionary<long, int> SplitsToClose = new Dictionary<long, int>();
        static readonly List<long> SplitIds = new List<long>();

        // The game's split event and this packet travel separately: a split not made yet is waited for.
        [NetworkCallback(typeof(SplitsClosedPacket), NetworkCallbackFilter.FromServer | NetworkCallbackFilter.IsClient)]
        internal static void OnSplitsClosed(ReceivedPacketEventArgs args)
        {
            if (MyAPIGateway.Session.IsServer)
                return;
            var packet = args.UnWrap<SplitsClosedPacket>();
            if (packet == null || packet.GridIds == null)
                return;
            foreach (long id in packet.GridIds)
                if (!CloseSplit(id))
                    SplitsToClose[id] = WAIT_TICKS;
        }

        static bool CloseSplit(long id)
        {
            var grid = MyAPIGateway.Entities.GetEntityById(id) as IMyCubeGrid;
            if (grid == null)
                return false;
            if (!grid.MarkedForClose)
                grid.Close();
            return true;
        }

        [NetworkCallback(typeof(BlocksAddedPacket), NetworkCallbackFilter.FromServer | NetworkCallbackFilter.IsClient)]
        internal static void OnBlocksAdded(ReceivedPacketEventArgs args)
        {
            // An offline game or listen host is the server, which built them itself.
            if (MyAPIGateway.Session.IsServer)
                return;
            var packet = args.UnWrap<BlocksAddedPacket>();
            if (packet == null || packet.Blocks == null)
                return;
            foreach (var builder in packet.Blocks)
            {
                if (builder == null)
                    continue;
                var waiting = new Waiting { GridId = packet.GridId, Builder = builder, Ticks = WAIT_TICKS };
                if (!TryBuild(waiting))
                    Pending.Add(waiting);
            }
        }

        internal static void Update()
        {
            if (SplitsToClose.Count > 0)
            {
                SplitIds.Clear();
                SplitIds.AddRange(SplitsToClose.Keys);
                foreach (long id in SplitIds)
                {
                    int ticks = SplitsToClose[id] - 1;
                    if (CloseSplit(id) || ticks <= 0)
                        SplitsToClose.Remove(id);
                    else
                        SplitsToClose[id] = ticks;
                }
                SplitIds.Clear();
            }

            for (int i = Pending.Count - 1; i >= 0; i--)
            {
                var waiting = Pending[i];
                if (TryBuild(waiting))
                {
                    Pending.RemoveAt(i);
                }
                else if (--waiting.Ticks <= 0)
                {
                    // Usually already there: the grid reached this client whole, after the block was added.
                    LogHelper.Log(MyLogSeverity.Warning,"BuildersToolkit: the server's " + waiting.Builder.SubtypeName +
                                                         " at " + (Vector3I)waiting.Builder.Min + " did not fit");
                    Pending.RemoveAt(i);
                }
            }
        }

        internal static void Unload()
        {
            Pending.Clear();
            SplitsToClose.Clear();
            SplitIds.Clear();
        }

        // True when done with: built, or its grid gone. A block rebuilt with its old entity id (Tinker's door) waits
        // for the old one to be removed and its id released at the end of that frame.
        static bool TryBuild(Waiting waiting)
        {
            var grid = MyAPIGateway.Entities.GetEntityById(waiting.GridId) as IMyCubeGrid;
            if (grid == null || grid.Closed)
                return true;
            MyObjectBuilder_CubeBlock builder = waiting.Builder;
            MyCubeBlockDefinition definition;
            if (!MyDefinitionManager.Static.TryGetCubeBlockDefinition(builder.GetId(), out definition))
                return true;
            Vector3I min = builder.Min;
            var orientation = new MyBlockOrientation(builder.BlockOrientation.Forward, builder.BlockOrientation.Up);
            if (!GridBlocks.IsFree(grid, min, BlockFootprint.Max(min, orientation, definition), null))
                return false;
            if (builder.EntityId != 0 && MyAPIGateway.Entities.EntityExists(builder.EntityId))
                return false;
            grid.AddBlock(builder, false);
            return true;
        }
    }
}
