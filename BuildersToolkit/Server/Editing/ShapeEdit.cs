using System.Collections.Generic;
using BuildersToolkit.Common.Editing;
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
    /// The editor's shape placement on the server: each of the shape's cells gets one block, smoothed edges an armor
    /// piece of the block's family turned to fit. Cells already taken are left as they are (Keep Existing), or their
    /// blocks are replaced, as a paste does.
    /// </summary>
    public static class ShapeEdit
    {
        const string LABEL = "Shape";

        public static IEnumerable<JobStep> Run(JobContext context, IMyCubeGrid grid, ShapeSpec spec,
            MyCubeBlockDefinition definition, Dictionary<MyCubeTopology, MyCubeBlockDefinition> family,
            MyCubeBlockDefinition column, Vector3 colorMaskHsv, MyStringHash skin, long identity, bool keepExisting)
        {
            var blocks = new List<ShapeBlock>();
            List<ArmorPiece> pieces = ArmorShapes.Pieces(family.Keys);
            ShapeExtras extras = ArmorFamily.Extras(family);
            if (column == null)
                extras &= ~ShapeExtras.Columns;
            yield return JobStep.InBackground(() => ShapeCells.GetBlocks(spec, pieces, blocks, null, null, extras));
            var targets = new List<ShapeBlock>(blocks.Count);
            var overridden = new HashSet<IMySlimBlock>();
            foreach (ShapeBlock block in blocks)
            {
                IMySlimBlock existing = grid.GetCubeBlock(block.Cell);
                if (existing == null)
                    targets.Add(block);
                else if (!keepExisting)
                {
                    overridden.Add(existing);
                    targets.Add(block);
                }
            }
            int skipped = blocks.Count - targets.Count;
            if (targets.Count == 0)
            {
                context.Outcome = JobOutcome.Nothing("Nothing to build: the shape's space is taken");
                yield break;
            }
            if (targets.Count > EditLimits.MAX_BLOCKS)
            {
                context.Outcome = JobOutcome.Failed("The shape has " + targets.Count + " blocks, more than " +
                                                    EditLimits.MAX_BLOCKS + " at once");
                yield break;
            }
            if (overridden.Count >= PlacementEdit.CountBlocks(grid))
            {
                context.Outcome = JobOutcome.Failed("Cannot replace every block of a grid");
                yield break;
            }

            var builders = new List<MyObjectBuilder_CubeBlock>(targets.Count);
            var groups = new List<string[]>(targets.Count);
            foreach (ShapeBlock block in targets)
            {
                MyCubeBlockDefinition piece;
                if (block.Column)
                    piece = column;
                else if (!family.TryGetValue(block.Topology, out piece))
                    piece = definition;
                var builder = MyObjectBuilderSerializer.CreateNewObject(piece.Id) as MyObjectBuilder_CubeBlock;
                if (builder == null)
                {
                    context.Outcome = JobOutcome.Failed("The block could not be placed");
                    yield break;
                }

                builder.Min = block.Cell;
                builder.BlockOrientation = block.Orientation;
                builder.ColorMaskHSV = colorMaskHsv;
                builder.SkinSubtypeId = skin.String;
                builder.Owner = identity;
                builder.BuiltBy = identity;
                builder.ShareMode = MyOwnershipShareModeEnum.Faction;
                builder.IntegrityPercent = 1f;
                builder.BuildPercent = 1f;
                builders.Add(builder);
                groups.Add(null);
            }

            int shapes = JobLimits.EstimateShapes(grid);
            string tooBig;
            if (!JobLimits.FitsGrid(shapes, shapes - JobLimits.EstimateShapes(overridden) +
                                            JobLimits.EstimateShapes(builders), out tooBig))
            {
                context.Outcome = JobOutcome.Failed(tooBig);
                yield break;
            }

            foreach (var step in context.History.Snapshot(grid, LABEL, new[] { ShapeCells.Bounds(spec) }))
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

            int failed = 0;
            for (int next = 0; next < builders.Count;)
            {
                if (grid.Closed)
                {
                    context.Outcome = JobOutcome.DoneWithError("The grid was removed while the shape was built");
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
