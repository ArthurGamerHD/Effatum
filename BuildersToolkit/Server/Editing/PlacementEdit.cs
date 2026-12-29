using System.Collections.Generic;
using System.Linq;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Server.Jobs;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.Game.ObjectBuilders.Definitions.SessionComponents;
using VRageMath;

namespace BuildersToolkit.Server.Editing
{
    /// <summary>
    /// Runs a placement (Move, Clone, Stack, Smear) on the server: works out the plan again from the job's coordinates
    /// on the server's grid, then removes and adds the blocks, taking the entities along (Copy Entities), with one
    /// undo snapshot in the player's history. The copies' builders are made on a worker thread; the grid changes
    /// spread over ticks.
    /// </summary>
    public static class PlacementEdit
    {
        public static IEnumerable<JobStep> Run(JobContext context, IMyCubeGrid grid, BoundingBoxI source,
            GridRotation rotation, List<Vector3I> offsets, bool useSymmetry, PlacementSettings settings,
            bool copyEntities)
        {
            UndoHistory history = context.History;
            string label = settings.Label;
            var mirrors = new List<CellTransform>();
            GridSymmetry.GetMirrors(grid, useSymmetry, mirrors);
            var plan = new PlacementPlan();
            plan.Build(grid, source, mirrors);
            plan.Place(rotation, offsets);
            List<PlacementAction> actions = plan.Actions;

            // The blocks lying entirely inside the selection are placed; blocks crossing its edge are left out.
            int total = plan.PlacementCount;
            if (total == 0)
            {
                context.Outcome = JobOutcome.Failed("Nothing to " + label.ToLowerInvariant() +
                                                    ": no block lies entirely inside the selection");
                yield break;
            }
            if (total > EditLimits.MAX_BLOCKS)
            {
                context.Outcome = JobOutcome.Failed(label + " would place " + total + " blocks: at most " +
                                                    EditLimits.MAX_BLOCKS + " at once");
                yield break;
            }

            int gridBlocks = CountBlocks(grid);
            if (!settings.KeepsOriginals && plan.BlockCount >= gridBlocks)
            {
                if (actions.Count != 1 || actions[0].Placements.Count != 1 ||
                    actions[0].Placements[0].Rotation.Determinant != 1)
                {
                    context.Outcome = JobOutcome.Failed("Cannot mirror every block of a grid");
                    yield break;
                }
                MoveWholeGrid(context, grid, actions[0].Placements[0], label);
                yield break;
            }

            yield return JobStep.Next;
            var overridden = new HashSet<IMySlimBlock>();
            var accepted = new List<PlacementJob>();
            int jobs, skipped;
            bool stopped = plan.Simulate(grid, settings, accepted, overridden, out jobs, out skipped);
            HashSet<IMySlimBlock> taken = plan.Taken;
            if (stopped || accepted.Count == 0)
            {
                context.Outcome = JobOutcome.Failed(jobs > 1
                    ? "The destination is blocked, or copies overlap"
                    : "The destination is blocked");
                yield break;
            }

            if (taken.Count + overridden.Count >= gridBlocks)
            {
                context.Outcome = JobOutcome.Failed("Cannot remove every block of a grid");
                yield break;
            }

            var removed = new HashSet<IMySlimBlock>(overridden);
            removed.UnionWith(taken);
            var placedBlocks = new List<IMySlimBlock>();
            foreach (var job in accepted)
                placedBlocks.AddRange(job.Blocks);
            int shapes = JobLimits.EstimateShapes(grid);
            string tooBig;
            if (!JobLimits.FitsGrid(shapes, shapes - JobLimits.EstimateShapes(removed) +
                                            JobLimits.EstimateShapes(placedBlocks), out tooBig))
            {
                context.Outcome = JobOutcome.Failed(tooBig);
                yield break;
            }

            yield return JobStep.Next;

            // The sources a move empties and the destinations of the copies placed; a clone leaves its sources as they
            // are. Overridden blocks lie in those destinations, so the snapshot keeps them.
            var regions = new List<BoundingBoxI>();
            if (!settings.KeepsOriginals)
                foreach (var action in actions)
                    regions.Add(action.Source);
            foreach (var job in accepted)
                regions.Add(job.Action.Destination(job.Copy));

            // Copy Entities: what lies inside each run's source, found before any block changes.
            var entities = new Dictionary<PlacementAction, SelectionEntities>();
            if (copyEntities)
                foreach (var action in actions)
                {
                    var found = SelectionEntities.Find(grid, action.Source);
                    if (!found.IsEmpty)
                        entities[action] = found;
                }

            // Every source block is read once; its copies are made from that on the worker thread.
            var sources = new Dictionary<IMySlimBlock, SourceBlock>();
            Dictionary<IMySlimBlock, string[]> sourceGroups = GridMerge.FindGroups(grid);
            var linkIds = new Dictionary<IMySlimBlock, long>();
            foreach (var job in accepted)
            {
                SelectionEntities found;
                entities.TryGetValue(job.Action, out found);
                foreach (var block in job.Blocks)
                {
                    if (!sources.ContainsKey(block))
                    {
                        sources[block] = SourceBlock.Capture(block);
                        yield return JobStep.Next;
                    }
                    if (found != null && found.IsLink(block) && block.FatBlock != null)
                        linkIds[block] = block.FatBlock.EntityId;
                }
            }

            // Each copy's builders of the blocks joining taken grids keep their entity id, for the entities to remap.
            var builders = new List<MyObjectBuilder_CubeBlock>(total);
            var builderGroups = new List<string[]>(total);
            var linkBuilders = new List<MyObjectBuilder_CubeBlock>();
            var jobLinks = new Dictionary<PlacementJob, Dictionary<IMySlimBlock, MyObjectBuilder_CubeBlock>>();
            yield return JobStep.InBackground(() =>
            {
                foreach (var job in accepted)
                {
                    var links = new Dictionary<IMySlimBlock, MyObjectBuilder_CubeBlock>();
                    foreach (var block in job.Blocks)
                    {
                        var builder = BlockTransform.Apply(sources[block], job.Placement, true);
                        long linkId;
                        if (job.Placement.Rotation.Determinant > 0 && linkIds.TryGetValue(block, out linkId))
                        {
                            builder.EntityId = linkId;
                            links[block] = builder;
                            linkBuilders.Add(builder);
                            continue;
                        }
                        string[] names;
                        sourceGroups.TryGetValue(block, out names);
                        builders.Add(builder);
                        builderGroups.Add(names);
                    }
                    jobLinks[job] = links;
                }
            });

            var placed = new List<MyObjectBuilder_CubeBlock>(builders);
            placed.AddRange(linkBuilders);
            var support = new SupportCheck();
            foreach (var step in support.Run(context, grid, placed, settings.KeepsOriginals ? overridden : removed))
                yield return step;
            if (support.Stops)
                yield break;
            support.LeaveOut(grid, builders, builderGroups, overridden);

            foreach (var step in history.Snapshot(grid, label, regions.ToArray()))
                yield return step;
            yield return JobStep.InBackground(history.OffloadOld);

            var removing = new List<IMySlimBlock>();
            foreach (var block in overridden)
                if (!taken.Contains(block))
                    removing.Add(block);
            if (!settings.KeepsOriginals)
                removing.AddRange(taken);
            int removeSteps = (removing.Count + REMOVE_BATCH - 1) / REMOVE_BATCH;
            int steps = removeSteps + GridMerge.Steps(builders.Count);
            for (int i = 0; i < removing.Count; i += REMOVE_BATCH)
            {
                context.Step(i / REMOVE_BATCH + 1, steps);
                Remove(grid, removing, i, REMOVE_BATCH);
                yield return JobStep.Next;
            }

            // The entities go before the blocks are added: copies of joined grids are made first, then the joining
            // blocks, which find their copied tops by the remapped ids.
            foreach (var job in accepted)
            {
                SelectionEntities found;
                if (!entities.TryGetValue(job.Action, out found))
                    continue;
                if (settings.KeepsOriginals)
                    found.Copy(job.Placement, jobLinks[job], history);
                else
                    found.MoveAll(job.Placement, jobLinks[job], history);
                yield return JobStep.Next;
            }
            // A joining block whose grids were not copied (left out) must not keep its original's id.
            foreach (var links in jobLinks.Values)
                foreach (var builder in links.Values)
                    if (builder.EntityId != 0 && MyAPIGateway.Entities.EntityExists(builder.EntityId))
                        builder.EntityId = 0;

            // A joining block's copy is added on its own: a mechanical joint made in the temporary grid of a merge
            // would have to survive the block moving to another grid.
            int failed = 0;
            bool groupsLost = false;
            foreach (var builder in linkBuilders)
            {
                if (grid.Closed)
                    break;
                if (GridSync.AddBlock(grid, builder) == null)
                    failed++;
                yield return JobStep.Next;
            }
            for (int next = 0; next < builders.Count;)
            {
                if (grid.Closed)
                {
                    context.Outcome = JobOutcome.DoneWithError("The grid was removed during the " +
                                                               label.ToLowerInvariant());
                    yield break;
                }
                int chunkFailed;
                bool chunkGroupsLost;
                context.Step(removeSteps + GridMerge.Step(next), steps);
                next += GridMerge.Add(grid, builders, builderGroups, next, out chunkFailed, out chunkGroupsLost);
                failed += chunkFailed;
                groupsLost |= chunkGroupsLost;
                yield return JobStep.Next;
            }

            if (groupsLost)
                context.Outcome = JobOutcome.DoneWithError(GridMerge.GROUPS_LOST + (failed > 0
                    ? " " + failed + " blocks could not be placed: Ctrl+Z to undo"
                    : ""));
            else if (failed > 0)
                context.Outcome = JobOutcome.DoneWithError(failed + " blocks could not be placed: Ctrl+Z to undo");
            else if (skipped > 0)
                context.Outcome = JobOutcome.Done(skipped + " blocks were blocked and left out");
            else if (accepted.Count < jobs)
                context.Outcome = JobOutcome.Done("Placed " + accepted.Count + " of " + jobs +
                                                  " copies: the others were blocked");
            else
                context.Outcome = JobOutcome.Done();
        }

        // A move of every block moves the grid itself, with the grids joined to it by rotors, pistons and hinges, so
        // their blocks keep their ids and nothing is rebuilt. The move is the cells' transform taken into world
        // space: a grid's block at local p goes where the move puts p, so the new world matrix is M * W, with M the
        // transform in the grid's metres; a joined grid takes the same world change, W^-1 * M * W.
        static void MoveWholeGrid(JobContext context, IMyCubeGrid grid, CellTransform move, string label)
        {
            GridRotation rotation = move.Rotation;
            var local = MatrixD.Identity;
            local.Right = (Vector3D)(Vector3)rotation.X;
            local.Up = (Vector3D)(Vector3)rotation.Y;
            local.Backward = (Vector3D)(Vector3)rotation.Z;
            local.Translation = (Vector3D)(Vector3)move.Translation * grid.GridSize;
            MatrixD world = grid.WorldMatrix;
            MatrixD change = MatrixD.Invert(world) * local * world;

            var group = new List<IMyCubeGrid>();
            MyAPIGateway.GridGroups.GetGroup(grid, GridLinkTypeEnum.Mechanical, group);
            context.History.SnapshotEntities(grid, label);
            foreach (var member in group)
            {
                if (member.MarkedForClose)
                    continue;
                MatrixD previous = member.WorldMatrix;
                context.History.RecordMoved(member, previous);
                member.WorldMatrix = previous * change;
                if (member.Physics != null)
                {
                    member.Physics.LinearVelocity = Vector3.Zero;
                    member.Physics.AngularVelocity = Vector3.Zero;
                }
            }
            context.Outcome = JobOutcome.Done();
        }

        internal const int REMOVE_BATCH = 256;

        static readonly List<IMySlimBlock> RemoveLive = new List<IMySlimBlock>();

        // Every ModAPI removal (RemoveBlock, RazeBlock, RemoveDestroyedBlock) has the grid tested for disconnected
        // parts after the frame, which would split it in the middle of an edit. Split moves the blocks to a new grid
        // without that test (MyCubeGrid.MoveBlocks), and the new grid is closed: the edit decides the grid's shape,
        // as the Lucky Box mod does. The grid may have changed between ticks: a block already gone is skipped.
        internal static void Remove(IMyCubeGrid grid, IList<IMySlimBlock> blocks, int start, int count)
        {
            if (grid.Closed)
                return;
            RemoveLive.Clear();
            int end = System.Math.Min(blocks.Count, start + count);
            for (int i = start; i < end; i++)
                if (grid.GetCubeBlock(blocks[i].Position) == blocks[i])
                    RemoveLive.Add(blocks[i]);
            if (RemoveLive.Count == 0)
                return;

            if (!CanFormGrid(RemoveLive))
            {
                // Mods may not name the game's own block type, which the list must be of.
                var removing = new HashSet<IMySlimBlock>(RemoveLive);
                var typed = ((MyCubeGrid)grid).GetBlocks().Where(block => removing.Contains(block)).ToList();
                MyCubeGrid.RemoveSplit((MyCubeGrid)grid, typed, 0, typed.Count);
                RemoveLive.Clear();
                return;
            }

            IMyCubeGrid split = null;
            bool mayConvert;
            if (CanSplitOff(grid, RemoveLive, out mayConvert))
            {
                if (mayConvert)
                    StaticRestore.Watch(grid);
                split = grid.Split(RemoveLive, true);
            }
            if (split != null)
            {
                GridSync.SplitClosed(split);
                split.Close();
            }
            else
                foreach (var block in RemoveLive)
                    if (!grid.Closed && grid.GetCubeBlock(block.Position) == block)
                        grid.RemoveBlock(block, true);
            RemoveLive.Clear();
        }

        // A grid of only blocks that cannot stand alone (the letters) or have no physics (lights) gets no physics, and
        // MyCubeGrid.CreateSplit throws on it halfway, leaving the blocks behind in a grid of their own. RemoveSplit
        // removes such blocks as the game does the parts it will not make a grid of, also without the test for
        // disconnected parts, and tells the clients.
        static bool CanFormGrid(List<IMySlimBlock> blocks)
        {
            bool standsAlone = false, hasPhysics = false;
            foreach (var block in blocks)
            {
                var definition = (MyCubeBlockDefinition)block.BlockDefinition;
                standsAlone |= definition.IsStandAlone;
                hasPhysics |= definition.HasPhysics;
                if (standsAlone && hasPhysics)
                    return true;
            }
            return false;
        }

        // A split marks a static grid for the convert-to-ship test (MyCubeGrid.CreateSplit), which keeps it static
        // when it is an unsupported station, or when its bounds are in a voxel and it keeps over 1024 blocks
        // (MyCubeGrid.ShouldBeStatic, MyTestDynamicReason.GridSplit; the test runs after the split, on the blocks
        // that stay). The smaller case looks at each block in voxels (MyCubeGrid.IsInVoxels), which mods may not
        // call. Any other station may be converted, and StaticRestore converts it back.
        const int STATIC_SPLIT_BLOCKS = 1024;

        static readonly List<IMySlimBlock> SplitAll = new List<IMySlimBlock>();
        static readonly HashSet<IMySlimBlock> SplitRemoving = new HashSet<IMySlimBlock>();

        static bool CanSplitOff(IMyCubeGrid grid, List<IMySlimBlock> removing, out bool mayConvert)
        {
            mayConvert = false;
            if (grid.Physics == null)
                return false;
            SplitAll.Clear();
            grid.GetBlocks(SplitAll);
            int remaining = SplitAll.Count - removing.Count;
            if (remaining > 0 && grid.IsStatic && !((MyCubeGrid)grid).IsUnsupportedStation)
                mayConvert = remaining <= STATIC_SPLIT_BLOCKS || !StaysInVoxels(grid, removing);
            SplitAll.Clear();
            return remaining > 0;
        }

        static bool StaysInVoxels(IMyCubeGrid grid, List<IMySlimBlock> removing)
        {
            SplitRemoving.Clear();
            foreach (var block in removing)
                SplitRemoving.Add(block);
            var min = new Vector3I(int.MaxValue);
            var max = new Vector3I(int.MinValue);
            foreach (var block in SplitAll)
            {
                if (SplitRemoving.Contains(block))
                    continue;
                min = Vector3I.Min(min, block.Min);
                max = Vector3I.Max(max, block.Max);
            }
            SplitRemoving.Clear();

            // As MyCubeGrid.RecalcBounds.
            float half = grid.GridSize / 2;
            var bounds = new BoundingBoxD(min * grid.GridSize - half, max * grid.GridSize + half);
            var settings = new MyGridPlacementSettings
            {
                VoxelPlacement = new VoxelPlacementSettings { PlacementMode = VoxelPlacementMode.Volumetric }
            };
            return MyCubeGrid.IsAabbInsideVoxel(grid.WorldMatrix, bounds, settings);
        }

        internal static int CountBlocks(IMyCubeGrid grid)
        {
            var blocks = new List<IMySlimBlock>();
            grid.GetBlocks(blocks);
            return blocks.Count;
        }
    }
}
