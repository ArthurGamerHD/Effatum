using System.Collections.Generic;
using Adk.Utils;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Common.Networking;
using Generated;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ObjectBuilders;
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

        sealed class WaitingMerge
        {
            public long GridId;
            public MyObjectBuilder_CubeGrid Blocks;
            public int Ticks;
        }

        static readonly List<Waiting> Pending = new List<Waiting>();
        static readonly List<WaitingMerge> PendingMerges = new List<WaitingMerge>();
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

        [NetworkCallback(typeof(BlocksMergedPacket), NetworkCallbackFilter.FromServer | NetworkCallbackFilter.IsClient)]
        internal static void OnBlocksMerged(ReceivedPacketEventArgs args)
        {
            if (MyAPIGateway.Session.IsServer)
                return;
            var packet = args.UnWrap<BlocksMergedPacket>();
            if (packet == null || packet.Blocks == null || packet.Blocks.CubeBlocks.Count == 0)
                return;
            var waiting = new WaitingMerge { GridId = packet.GridId, Blocks = packet.Blocks, Ticks = WAIT_TICKS };
            if (!TryMerge(waiting))
                PendingMerges.Add(waiting);
        }

        internal static void Update()
        {
            for (int i = PendingMerges.Count - 1; i >= 0; i--)
            {
                WaitingMerge waiting = PendingMerges[i];
                waiting.Ticks--;
                if (TryMerge(waiting))
                    PendingMerges.RemoveAt(i);
            }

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
            PendingMerges.Clear();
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
            if (!Fits(grid, builder, definition))
                return false;
            grid.AddBlock(builder, false);
            return true;
        }

        static bool Fits(IMyCubeGrid grid, MyObjectBuilder_CubeBlock builder, MyCubeBlockDefinition definition)
        {
            Vector3I min = builder.Min;
            var orientation = new MyBlockOrientation(builder.BlockOrientation.Forward, builder.BlockOrientation.Up);
            return GridBlocks.IsFree(grid, min, BlockFootprint.Max(min, orientation, definition), null) &&
                   (builder.EntityId == 0 || !MyAPIGateway.Entities.EntityExists(builder.EntityId));
        }

        // True when done with. The blocks go in together, once all of them fit; when the time is up, those that do.
        static bool TryMerge(WaitingMerge waiting)
        {
            bool last = waiting.Ticks <= 0;
            var grid = MyAPIGateway.Entities.GetEntityById(waiting.GridId) as IMyCubeGrid;
            // Out of this client's range, or still on its way here, perhaps as it was before the merge.
            if (grid == null || grid.MarkedForClose)
                return last;

            MyObjectBuilder_CubeGrid blocks = waiting.Blocks;
            var left = new HashSet<Vector3I>();
            foreach (var builder in blocks.CubeBlocks)
            {
                MyCubeBlockDefinition definition;
                if (MyDefinitionManager.Static.TryGetCubeBlockDefinition(builder.GetId(), out definition) &&
                    Fits(grid, builder, definition))
                    continue;
                if (!last)
                    return false;
                left.Add(builder.Min);
            }
            if (left.Count > 0)
            {
                // Usually already there: the grid reached this client whole, after the merge.
                LogHelper.Log(MyLogSeverity.Warning, "BuildersToolkit: " + left.Count + " of the server's " +
                                                     blocks.CubeBlocks.Count + " merged blocks did not fit");
                blocks.CubeBlocks.RemoveAll(builder => left.Contains(builder.Min));
                foreach (var group in blocks.BlockGroups)
                    group.Blocks.RemoveAll(left.Contains);
                if (blocks.CubeBlocks.Count == 0)
                    return true;
            }

            blocks.PersistentFlags = MyPersistentEntityFlags2.Enabled | MyPersistentEntityFlags2.InScene;
            blocks.PositionAndOrientation = new MyPositionAndOrientation(grid.WorldMatrix);
            var temp = MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(blocks) as MyCubeGrid;
            var target = (MyCubeGrid)grid;
            // Without a render component the game returns the target and merges nothing.
            bool merged = temp != null && temp.HasCubeGridRender && target.CanMergeCubes(temp, Vector3I.Zero) &&
                          target.MergeGrid_MergeBlock(temp, Vector3I.Zero, false) != null;
            // Only the server closes the emptied grid.
            if (temp != null && !temp.MarkedForClose)
                temp.Close();
            if (merged)
                return true;

            LogHelper.Log(MyLogSeverity.Warning, "BuildersToolkit: " + blocks.CubeBlocks.Count +
                                                 " blocks added without their terminal groups: the merge failed");
            foreach (var builder in blocks.CubeBlocks)
                Pending.Add(new Waiting { GridId = waiting.GridId, Builder = builder, Ticks = WAIT_TICKS });
            return true;
        }
    }
}
