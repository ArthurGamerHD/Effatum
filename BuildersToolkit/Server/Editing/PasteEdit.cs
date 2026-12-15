using System.Collections.Generic;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Server.Jobs;
using VRage.Game;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Server.Editing
{
    /// <summary>
    /// Ctrl+C and Ctrl+V on the server: each player's clipboard (the blocks of their last copy, read when they
    /// copied) and the paste of it into a grid of its size, with one undo snapshot. Blocks in the way stop the paste
    /// or are left out (Keep Existing, Allow Partial), or are replaced.
    /// </summary>
    public static class PasteEdit
    {
        const string LABEL = "Paste";

        static readonly Dictionary<ulong, ClipboardContent> Clipboards = new Dictionary<ulong, ClipboardContent>();

        public static bool TryGet(ulong player, out ClipboardContent content)
        {
            return Clipboards.TryGetValue(player, out content);
        }

        public static void Forget(ulong player)
        {
            Clipboards.Remove(player);
        }

        public static void Clear()
        {
            Clipboards.Clear();
        }

        public static IEnumerable<JobStep> Copy(JobContext context, ulong player, IMyCubeGrid grid,
            BoundingBoxI selection)
        {
            var blocks = new List<IMySlimBlock>();
            GridBlocks.GetContained(grid, selection, blocks);
            if (blocks.Count == 0)
            {
                context.Outcome = JobOutcome.Failed("Nothing to copy: no block lies entirely inside the selection");
                yield break;
            }
            if (blocks.Count > JobLimits.MAX_PLACED_BLOCKS)
            {
                context.Outcome = JobOutcome.Failed("The selection holds " + blocks.Count + " blocks: at most " +
                                                    JobLimits.MAX_PLACED_BLOCKS + " can be copied");
                yield break;
            }

            yield return JobStep.Next;
            Clipboards[player] = ClipboardContent.Capture(grid, selection);
            context.Outcome = JobOutcome.Done("Copied " + blocks.Count + (blocks.Count == 1 ? " block" : " blocks"));
        }

        public static IEnumerable<JobStep> Paste(JobContext context, IMyCubeGrid grid, ClipboardContent content,
            CellTransform placement, bool keepExisting, bool allowPartial)
        {
            UndoHistory history = context.History;
            var accepted = new List<SourceBlock>();
            var overridden = new HashSet<IMySlimBlock>();
            var obstacles = new HashSet<IMySlimBlock>();
            int skipped = 0;
            foreach (var block in content.Blocks)
            {
                BoundingBoxI cells = placement.Transform(block.Min, block.Max);
                obstacles.Clear();
                if (GridBlocks.GetObstacles(grid, cells.Min, cells.Max, null, obstacles))
                {
                    if (keepExisting)
                    {
                        if (!allowPartial)
                        {
                            context.Outcome = JobOutcome.Failed("The destination is blocked");
                            yield break;
                        }
                        skipped++;
                        continue;
                    }
                    overridden.UnionWith(obstacles);
                }
                accepted.Add(block);
            }

            if (accepted.Count == 0)
            {
                context.Outcome = JobOutcome.Failed("The destination is blocked");
                yield break;
            }
            if (overridden.Count >= PlacementEdit.CountBlocks(grid))
            {
                context.Outcome = JobOutcome.Failed("Cannot replace every block of a grid");
                yield break;
            }

            var sourceBuilders = new List<MyObjectBuilder_CubeBlock>(accepted.Count);
            foreach (var block in accepted)
                sourceBuilders.Add(block.Builder);
            int shapes = JobLimits.EstimateShapes(grid);
            string tooBig;
            if (!JobLimits.FitsGrid(shapes, shapes - JobLimits.EstimateShapes(overridden) +
                                            JobLimits.EstimateShapes(sourceBuilders), out tooBig))
            {
                context.Outcome = JobOutcome.Failed(tooBig);
                yield break;
            }

            yield return JobStep.Next;
            BoundingBoxI destination = placement.Transform(content.Box.Min, content.Box.Max);
            foreach (var step in history.Snapshot(grid, LABEL, new[] { destination }))
                yield return step;

            var builders = new List<MyObjectBuilder_CubeBlock>(accepted.Count);
            var groups = new List<string[]>(accepted.Count);
            yield return JobStep.InBackground(() =>
            {
                foreach (var block in accepted)
                {
                    builders.Add(BlockTransform.Apply(block, placement, true));
                    groups.Add(null);
                }

                history.OffloadOld();
            });

            var removing = new List<IMySlimBlock>(overridden);
            for (int i = 0; i < removing.Count; i += PlacementEdit.REMOVE_BATCH)
            {
                PlacementEdit.Remove(grid, removing, i, PlacementEdit.REMOVE_BATCH);
                yield return JobStep.Next;
            }

            int failed = 0;
            bool groupsLost = false;
            for (int next = 0; next < builders.Count;)
            {
                if (grid.Closed)
                {
                    context.Outcome = JobOutcome.DoneWithError("The grid was removed during the paste");
                    yield break;
                }
                int chunkFailed;
                bool chunkGroupsLost;
                next += GridMerge.Add(grid, builders, groups, next, out chunkFailed, out chunkGroupsLost);
                failed += chunkFailed;
                groupsLost |= chunkGroupsLost;
                yield return JobStep.Next;
            }

            if (failed > 0)
                context.Outcome = JobOutcome.DoneWithError(failed + " blocks could not be placed: Ctrl+Z to undo");
            else if (skipped > 0)
                context.Outcome = JobOutcome.Done(skipped + " blocks were blocked and left out");
            else
                context.Outcome = JobOutcome.Done();
        }
    }
}
