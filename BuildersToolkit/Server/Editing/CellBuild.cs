using System.Collections.Generic;
using BuildersToolkit.Server.Jobs;
using Sandbox.Definitions;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ObjectBuilders;
using VRage.Utils;
using VRageMath;

namespace BuildersToolkit.Server.Editing
{
    /// <summary>
    /// Builds new one-cell blocks into a grid with one undo snapshot, removing the blocks they replace first: the end
    /// of the shape and text placements.
    /// </summary>
    public static class CellBuild
    {
        /// <summary>A whole block of the player's; null when the game cannot make one of the definition.</summary>
        public static MyObjectBuilder_CubeBlock Builder(MyCubeBlockDefinition definition, Vector3I cell,
            MyBlockOrientation orientation, Vector3 colorMaskHsv, MyStringHash skin, long identity)
        {
            var builder = MyObjectBuilderSerializer.CreateNewObject(definition.Id) as MyObjectBuilder_CubeBlock;
            if (builder == null)
                return null;
            builder.Min = cell;
            builder.BlockOrientation = orientation;
            builder.ColorMaskHSV = colorMaskHsv;
            builder.SkinSubtypeId = skin.String;
            builder.Owner = identity;
            builder.BuiltBy = identity;
            builder.ShareMode = MyOwnershipShareModeEnum.Faction;
            builder.IntegrityPercent = 1f;
            builder.BuildPercent = 1f;
            return builder;
        }

        /// <param name="regions">The cells the undo snapshot covers.</param>
        /// <param name="overridden">The blocks in the way, which are removed.</param>
        /// <param name="skipped">Cells left out as taken, for the answer.</param>
        public static IEnumerable<JobStep> Run(JobContext context, IMyCubeGrid grid, string label, BoundingBoxI[] regions,
            List<MyObjectBuilder_CubeBlock> builders, HashSet<IMySlimBlock> overridden, int skipped)
        {
            if (overridden.Count >= PlacementEdit.CountBlocks(grid))
            {
                context.Outcome = JobOutcome.Failed("Cannot replace every block of a grid");
                yield break;
            }

            int shapes = JobLimits.EstimateShapes(grid);
            string tooBig;
            if (!JobLimits.FitsGrid(shapes, shapes - JobLimits.EstimateShapes(overridden) +
                                            JobLimits.EstimateShapes(builders), out tooBig))
            {
                context.Outcome = JobOutcome.Failed(tooBig);
                yield break;
            }

            var support = new SupportCheck();
            foreach (var step in support.Run(context, grid, builders, overridden))
                yield return step;
            if (support.Stops)
                yield break;
            support.LeaveOut(grid, builders, null, overridden);

            foreach (var step in context.History.Snapshot(grid, label, regions))
                yield return step;
            yield return JobStep.InBackground(context.History.OffloadOld);

            var removing = new List<IMySlimBlock>(overridden);
            int removeSteps = (removing.Count + PlacementEdit.REMOVE_BATCH - 1) / PlacementEdit.REMOVE_BATCH;
            int steps = removeSteps + GridMerge.Steps(builders.Count);
            for (int i = 0; i < removing.Count; i += PlacementEdit.REMOVE_BATCH)
            {
                context.Step(i / PlacementEdit.REMOVE_BATCH + 1, steps);
                PlacementEdit.Remove(grid, removing, i, PlacementEdit.REMOVE_BATCH);
                yield return JobStep.Next;
            }

            var groups = new List<string[]>(builders.Count);
            foreach (var builder in builders)
                groups.Add(null);
            int failed = 0;
            for (int next = 0; next < builders.Count;)
            {
                if (grid.Closed)
                {
                    context.Outcome = JobOutcome.DoneWithError("The grid was removed during the edit");
                    yield break;
                }
                int chunkFailed;
                bool groupsLost;
                context.Step(removeSteps + GridMerge.Step(next), steps);
                next += GridMerge.Add(grid, builders, groups, next, out chunkFailed, out groupsLost);
                failed += chunkFailed;
                yield return JobStep.Next;
            }

            if (failed > 0)
                context.Outcome = JobOutcome.DoneWithError(failed + " blocks could not be placed: Ctrl+Z to undo");
            else if (skipped > 0)
                context.Outcome = JobOutcome.Done(skipped + " cells were taken and left as they were");
            else
                context.Outcome = JobOutcome.Done();
        }
    }
}
