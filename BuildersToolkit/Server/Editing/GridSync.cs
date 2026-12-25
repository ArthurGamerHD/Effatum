using System.Collections.Generic;
using BuildersToolkit.Common.Networking;
using Generated;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;

namespace BuildersToolkit.Server.Editing
{
    /// <summary>
    /// Blocks the jobs add, sent on to the clients. A mod's IMyCubeGrid.AddBlock adds the block on the server only
    /// (MyCubeGrid.AddBlock raises no event), while removals reach the clients through the grid's own events: a client
    /// missing the added blocks falls out of step with the server, and crashes on the next split that names them
    /// (MyCubeGrid.CreateSplit). The game's networked builds cannot be used instead: BuildBlockRequestInternal demands
    /// mount-point contact (Angel, many replacements) and PasteBlocksToGrid gives every block a new entity id.
    /// </summary>
    public static class GridSync
    {
        const int BLOCKS_PER_PACKET = 64;

        static readonly Dictionary<IMyCubeGrid, List<MyObjectBuilder_CubeBlock>> Added =
            new Dictionary<IMyCubeGrid, List<MyObjectBuilder_CubeBlock>>();
        static readonly List<IMyPlayer> Players = new List<IMyPlayer>();
        static readonly List<long> ClosedSplits = new List<long>();

        /// <summary>A grid blocks were split off into, closed on the server before it was ever sent to a client.</summary>
        public static void SplitClosed(IMyCubeGrid split)
        {
            if (MyAPIGateway.Multiplayer.MultiplayerActive)
                ClosedSplits.Add(split.EntityId);
        }

        /// <summary>IMyCubeGrid.AddBlock, sent to the clients at the end of the frame.</summary>
        public static IMySlimBlock AddBlock(IMyCubeGrid grid, MyObjectBuilder_CubeBlock builder)
        {
            IMySlimBlock block = grid.AddBlock(builder, false);
            if (block == null || !MyAPIGateway.Multiplayer.MultiplayerActive)
                return block;
            List<MyObjectBuilder_CubeBlock> added;
            if (!Added.TryGetValue(grid, out added))
                Added[grid] = added = new List<MyObjectBuilder_CubeBlock>();
            // As built, with the entity id the server gave it: the clients' copy must have the same.
            added.Add(block.GetObjectBuilder());
            return block;
        }

        /// <summary>
        /// Blocks GridMerge merged into <paramref name="grid"/>, sent at once: later events of the grid may name them.
        /// </summary>
        /// <param name="blocks">The temporary grid they came in, as it was before the merge.</param>
        public static void SendMerged(IMyCubeGrid grid, MyObjectBuilder_CubeGrid blocks)
        {
            // This frame's removals leave first: the blocks may take their cells.
            ((MyCubeGrid)grid).SendRemovedBlocks();
            var packet = new BlocksMergedPacket { GridId = grid.EntityId, Blocks = blocks };
            ulong server = MyAPIGateway.Multiplayer.ServerId;
            Players.Clear();
            MyAPIGateway.Players.GetPlayers(Players);
            foreach (var player in Players)
                if (player.SteamUserId != server)
                    NetworkManager.Instance.TransmitToPlayer(packet, player.SteamUserId);
            Players.Clear();
        }

        /// <summary>Each frame, after the jobs.</summary>
        public static void Flush()
        {
            if (Added.Count == 0 && ClosedSplits.Count == 0)
                return;
            ulong server = MyAPIGateway.Multiplayer.ServerId;
            Players.Clear();
            MyAPIGateway.Players.GetPlayers(Players);
            if (ClosedSplits.Count > 0)
            {
                var closed = new SplitsClosedPacket();
                closed.GridIds.AddRange(ClosedSplits);
                foreach (var player in Players)
                    if (player.SteamUserId != server)
                        NetworkManager.Instance.TransmitToPlayer(closed, player.SteamUserId);
                ClosedSplits.Clear();
            }
            foreach (var pair in Added)
            {
                IMyCubeGrid grid = pair.Key;
                if (grid.Closed)
                    continue;
                // The frame's removals leave first (MyCubeGrid sends them after the simulation otherwise), so they
                // usually arrive before the blocks taking their cells; a client still waits for them if not.
                ((MyCubeGrid)grid).SendRemovedBlocks();
                List<MyObjectBuilder_CubeBlock> blocks = pair.Value;
                for (int start = 0; start < blocks.Count; start += BLOCKS_PER_PACKET)
                {
                    var packet = new BlocksAddedPacket { GridId = grid.EntityId };
                    int end = System.Math.Min(blocks.Count, start + BLOCKS_PER_PACKET);
                    for (int i = start; i < end; i++)
                        packet.Blocks.Add(blocks[i]);
                    foreach (var player in Players)
                        if (player.SteamUserId != server)
                            NetworkManager.Instance.TransmitToPlayer(packet, player.SteamUserId);
                }
            }
            Players.Clear();
            Added.Clear();
        }

        public static void Clear()
        {
            Added.Clear();
            ClosedSplits.Clear();
            Players.Clear();
        }
    }
}
