using System.Collections.Generic;
using Adk.Utils;
using Sandbox.Game.Entities;
using VRage;
using VRage.Utils;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ObjectBuilders;
using VRageMath;
using IMyBlockGroup = Sandbox.ModAPI.IMyBlockGroup;
using IMyTerminalBlock = Sandbox.ModAPI.IMyTerminalBlock;

namespace BuildersToolkit.Server.Editing
{
    /// <summary>
    /// Adds blocks with their terminal groups, which a mod cannot create: the blocks are built in a temporary grid
    /// carrying the groups, merged into the target (MyCubeGrid.MoveBlocksAndClose hands the groups over, joining
    /// groups of the same name). The merge moves the blocks themselves, so they keep the entity ids the clients get,
    /// and the game sends it as a blocking event: a client receives the temporary grid before the merge even though
    /// the server closes it at once. The target only survives a merge with fewer blocks than it has
    /// (MyCubeGrid.ShouldBeMergedToThis, which a mod cannot skip), so the blocks go in chunks of the target's count
    /// less one; what cannot be merged is added through <see cref="GridSync"/>, without its groups.
    /// </summary>
    public static class GridMerge
    {
        /// <summary>Shown when blocks were added without their terminal groups; the reason is in the game log.</summary>
        public const string GROUPS_LOST =
            "[ERROR: Fail to migrate terminal groups | Send SpaceEngineers.Log to mod author]";

        const int MAX_CHUNK = 512;

        static readonly List<IMyBlockGroup> Groups = new List<IMyBlockGroup>();
        static readonly List<IMyTerminalBlock> GroupBlocks = new List<IMyTerminalBlock>();
        static readonly Dictionary<string, MyObjectBuilder_BlockGroup> ChunkGroups =
            new Dictionary<string, MyObjectBuilder_BlockGroup>();
        static readonly List<IMySlimBlock> TempBlocks = new List<IMySlimBlock>();
        static readonly HashSet<Vector3I> Blocked = new HashSet<Vector3I>();

        /// <summary>The names of the terminal groups each block of <paramref name="grid"/> is in.</summary>
        public static Dictionary<IMySlimBlock, string[]> FindGroups(IMyCubeGrid grid)
        {
            var found = new Dictionary<IMySlimBlock, List<string>>();
            var terminal = MyAPIGateway.TerminalActionsHelper.GetTerminalSystemForGrid(grid);
            if (terminal != null)
            {
                Groups.Clear();
                terminal.GetBlockGroups(Groups);
                foreach (var group in Groups)
                {
                    GroupBlocks.Clear();
                    group.GetBlocks(GroupBlocks);
                    // A terminal system spans grids joined by connectors: the other grids' blocks are not copied.
                    foreach (var block in GroupBlocks)
                    {
                        if (block.CubeGrid != grid)
                            continue;
                        List<string> names;
                        if (!found.TryGetValue(block.SlimBlock, out names))
                            found[block.SlimBlock] = names = new List<string>();
                        names.Add(group.Name);
                    }
                }
                Groups.Clear();
                GroupBlocks.Clear();
            }

            var result = new Dictionary<IMySlimBlock, string[]>(found.Count);
            foreach (var pair in found)
                result[pair.Key] = pair.Value.ToArray();
            return result;
        }

        /// <summary>
        /// Adds a chunk of <paramref name="builders"/> from <paramref name="start"/> to <paramref name="grid"/>, each
        /// into the groups named at the same index of <paramref name="groups"/> (null for none).
        /// </summary>
        /// <returns>
        /// How many builders were used; <paramref name="failed"/> is how many of them were not placed, and
        /// <paramref name="groupsLost"/> whether any was placed without its groups (logged with the reason).
        /// </returns>
        /// <summary>The chunks <see cref="Add"/> takes for <paramref name="count"/> blocks, at most.</summary>
        public static int Steps(int count)
        {
            return (count + MAX_CHUNK - 1) / MAX_CHUNK;
        }

        /// <summary>Which of the <see cref="Steps"/>, from 1, the chunk starting at <paramref name="next"/> is.</summary>
        public static int Step(int next)
        {
            return next / MAX_CHUNK + 1;
        }

        public static int Add(IMyCubeGrid grid, List<MyObjectBuilder_CubeBlock> builders, List<string[]> groups,
            int start, out int failed, out bool groupsLost)
        {
            failed = 0;
            groupsLost = false;
            Blocked.Clear();
            int targetBlocks = ((MyCubeGrid)grid).BlocksCount;
            int count = System.Math.Min(builders.Count - start, System.Math.Min(MAX_CHUNK, targetBlocks - 1));
            if (count < 1)
                return AddDirect(grid, builders, groups, start, 1,
                    "the grid has " + targetBlocks + " block(s), too few to survive a merge", out failed,
                    out groupsLost);

            IMyCubeGrid temp = CreateTemp(grid, builders, groups, start, count);
            string reason = temp == null ? "the temporary grid could not be created" : null;
            if (temp != null && !CanMerge(grid, temp))
            {
                // The grid may have changed in the ticks since the plan was made, and MergeGridInternal would put two
                // blocks in one cell: the blocks whose cells are taken are left out, the others merged without them.
                FindBlocked(grid, temp);
                Discard(temp, builders, start, count);
                temp = null;
                if (Blocked.Count == count)
                {
                    failed = count;
                    return count;
                }
                if (Blocked.Count > 0)
                {
                    temp = CreateTemp(grid, builders, groups, start, count);
                    if (temp == null)
                        reason = "the temporary grid could not be created without the " + Blocked.Count +
                                 " blocked block(s)";
                    else if (!CanMerge(grid, temp))
                    {
                        reason = "the cells were still refused (CanMergeCubes) without the " + Blocked.Count +
                                 " blocked block(s)";
                        Discard(temp, builders, start, count);
                        temp = null;
                    }
                }
                else
                    reason = "the cells were refused (CanMergeCubes) but no cell is taken";
            }
            if (temp == null)
                return AddDirect(grid, builders, groups, start, count, reason, out failed, out groupsLost);

            int built = ((MyCubeGrid)temp).BlocksCount;
            // A client must have this frame's removals before the merge fills their cells.
            ((MyCubeGrid)grid).SendRemovedBlocks();
            IMyCubeGrid merged = grid.MergeGrid_MergeBlock(temp, Vector3I.Zero);
            // MergeGridInternal returns the target without merging when the temporary grid has no render component.
            if (merged == null || !temp.MarkedForClose)
            {
                reason = merged == null
                    ? "the merge was refused (target " + ((MyCubeGrid)grid).BlocksCount + " blocks, static " +
                      grid.IsStatic + "; temporary " + built + " blocks, static " + temp.IsStatic + ")"
                    : "the merge did nothing (the temporary grid has no render component)";
                Discard(temp, builders, start, count);
                return AddDirect(grid, builders, groups, start, count, reason, out failed, out groupsLost);
            }
            failed = count - built;
            Blocked.Clear();
            return count;
        }

        static IMyCubeGrid CreateTemp(IMyCubeGrid grid, List<MyObjectBuilder_CubeBlock> builders,
            List<string[]> groups, int start, int count)
        {
            var tempBuilder = new MyObjectBuilder_CubeGrid
            {
                GridSizeEnum = grid.GridSizeEnum,
                IsStatic = false,
                PersistentFlags = MyPersistentEntityFlags2.Enabled | MyPersistentEntityFlags2.InScene,
                PositionAndOrientation = new MyPositionAndOrientation(grid.WorldMatrix)
            };
            ChunkGroups.Clear();
            for (int i = start; i < start + count; i++)
            {
                MyObjectBuilder_CubeBlock builder = builders[i];
                if (Blocked.Contains(builder.Min))
                    continue;
                tempBuilder.CubeBlocks.Add(builder);
                string[] names = groups[i];
                if (names == null)
                    continue;
                foreach (var name in names)
                {
                    MyObjectBuilder_BlockGroup group;
                    if (!ChunkGroups.TryGetValue(name, out group))
                    {
                        ChunkGroups[name] = group = new MyObjectBuilder_BlockGroup { Name = name };
                        tempBuilder.BlockGroups.Add(group);
                    }
                    // MyBlockGroup.Init finds the block by any of its cells.
                    group.Blocks.Add(builder.Min);
                }
            }
            ChunkGroups.Clear();
            return MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(tempBuilder) as IMyCubeGrid;
        }

        static bool CanMerge(IMyCubeGrid grid, IMyCubeGrid temp)
        {
            return ((MyCubeGrid)temp).BlocksCount > 0 &&
                   ((MyCubeGrid)grid).CanMergeCubes((MyCubeGrid)temp, Vector3I.Zero);
        }

        static void FindBlocked(IMyCubeGrid grid, IMyCubeGrid temp)
        {
            TempBlocks.Clear();
            temp.GetBlocks(TempBlocks);
            foreach (var block in TempBlocks)
            {
                Vector3I min = block.Min, max = block.Max;
                bool taken = false;
                for (int x = min.X; x <= max.X && !taken; x++)
                for (int y = min.Y; y <= max.Y && !taken; y++)
                for (int z = min.Z; z <= max.Z && !taken; z++)
                    taken = grid.GetCubeBlock(new Vector3I(x, y, z)) != null;
                if (taken)
                    Blocked.Add(min);
            }
            TempBlocks.Clear();
        }

        // The closed grid's blocks hold their ids until the end of the frame: the builders must not name them.
        static void Discard(IMyCubeGrid temp, List<MyObjectBuilder_CubeBlock> builders, int start, int count)
        {
            temp.Close();
            for (int i = start; i < start + count; i++)
                builders[i].EntityId = 0;
        }

        static int AddDirect(IMyCubeGrid grid, List<MyObjectBuilder_CubeBlock> builders, List<string[]> groups,
            int start, int count, string reason, out int failed, out bool groupsLost)
        {
            failed = 0;
            int grouped = 0;
            for (int i = start; i < start + count; i++)
            {
                if (Blocked.Contains(builders[i].Min) || grid.Closed || GridSync.AddBlock(grid, builders[i]) == null)
                    failed++;
                else if (groups[i] != null)
                    grouped++;
            }
            Blocked.Clear();
            groupsLost = grouped > 0;
            if (groupsLost)
                LogHelper.Log(MyLogSeverity.Warning,"BuildersToolkit: " + grouped + " block(s) added to grid " +
                                                    grid.EntityId + " ('" + grid.DisplayName +
                                                    "') without their terminal groups: " + reason);
            return count;
        }
    }
}
