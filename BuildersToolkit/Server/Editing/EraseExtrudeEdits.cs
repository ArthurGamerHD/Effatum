using System.Collections.Generic;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Server.Jobs;
using VRage.Game;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Server.Editing
{
    /// <summary>Erase and Extrude on the server: the blocks are found again from the job's coordinates.</summary>
    public static class EraseExtrudeEdits
    {
        const string ERASE_LABEL = "Erase";
        const string EXTRUDE_LABEL = "Extrude";
        const string INTRUDE_LABEL = "Intrude";

        public static IEnumerable<JobStep> Erase(JobContext context, IMyCubeGrid grid, bool connected,
            BoundingBoxI box, bool useSymmetry, bool splitCheck = false)
        {
            var mirrors = new List<CellTransform>();
            GridSymmetry.GetMirrors(grid, useSymmetry, mirrors);
            HashSet<IMySlimBlock> blocks = connected
                ? EraseSets.Connected(grid, box.Min, mirrors)
                : EraseSets.Region(grid, box, mirrors);
            if (blocks.Count == 0)
            {
                context.Outcome = JobOutcome.Nothing("Nothing to erase");
                yield break;
            }
            foreach (var step in Remove(context, grid, ERASE_LABEL, blocks, splitCheck))
                yield return step;
        }

        /// <summary>Removes the blocks with one undo snapshot; the grid too when they are all it has.</summary>
        public static IEnumerable<JobStep> Remove(JobContext context, IMyCubeGrid grid, string label,
            HashSet<IMySlimBlock> blocks, bool splitCheck = false)
        {
            UndoHistory history = context.History;
            if (blocks.Count >= PlacementEdit.CountBlocks(grid))
            {
                // The grid itself goes, saved whole where it was: undo makes it again, with its own ids.
                var whole = grid.GetObjectBuilder(true) as MyObjectBuilder_CubeGrid;
                if (whole == null)
                {
                    context.Outcome = JobOutcome.Failed("The grid could not be saved for undo");
                    yield break;
                }
                history.SnapshotEntities(grid, label);
                history.RecordRemoved(whole);
                grid.Close();
                yield return JobStep.InBackground(history.OffloadOld);
                context.Outcome = JobOutcome.Done();
                yield break;
            }

            // Exactly the erased blocks' cells: undo puts back these blocks and nothing else.
            var regions = new List<BoundingBoxI>(blocks.Count);
            foreach (var block in blocks)
                regions.Add(new BoundingBoxI(block.Min, block.Max));
            foreach (var step in history.Snapshot(grid, label, regions.ToArray()))
                yield return step;
            yield return JobStep.InBackground(history.OffloadOld);

            var removing = new List<IMySlimBlock>(blocks);
            for (int i = 0; i < removing.Count; i += PlacementEdit.REMOVE_BATCH)
            {
                if (splitCheck)
                    RemoveWithSplitCheck(grid, removing, i, PlacementEdit.REMOVE_BATCH);
                else
                    PlacementEdit.Remove(grid, removing, i, PlacementEdit.REMOVE_BATCH);
                yield return JobStep.Next;
            }
            context.Outcome = JobOutcome.Done();
        }

        // The game's removal: after the frame it tests the grid and splits off the parts left disconnected.
        static void RemoveWithSplitCheck(IMyCubeGrid grid, List<IMySlimBlock> blocks, int start, int count)
        {
            int end = System.Math.Min(blocks.Count, start + count);
            for (int i = start; i < end && !grid.Closed; i++)
                if (grid.GetCubeBlock(blocks[i].Position) == blocks[i])
                    grid.RemoveBlock(blocks[i], true);
        }

        public static IEnumerable<JobStep> Extrude(JobContext context, IMyCubeGrid grid, Vector3I cell,
            Vector3I face, bool intrude, bool useSymmetry, int maxBlocks = ExtrudeFace.MAX_BLOCKS_DEFAULT)
        {
            var mirrors = new List<CellTransform>();
            GridSymmetry.GetMirrors(grid, useSymmetry, mirrors);
            var found = new ExtrudeFace();
            found.Find(grid, cell, face, mirrors, maxBlocks);
            if (found.Targets.Count == 0)
            {
                context.Outcome = JobOutcome.Nothing("Nothing to " + (intrude ? "intrude" : "extrude") + " here");
                return new JobStep[0];
            }
            return intrude ? Intrude(context, grid, found) : Extrude(context, grid, found);
        }

        static IEnumerable<JobStep> Extrude(JobContext context, IMyCubeGrid grid, ExtrudeFace found)
        {
            UndoHistory history = context.History;
            // Copies go where nothing is, nor another copy; the others are skipped.
            var claimed = new HashSet<Vector3I>();
            var builders = new List<MyObjectBuilder_CubeBlock>(found.Targets.Count);
            int skipped = 0;
            foreach (var target in found.Targets)
            {
                Vector3I offset = ExtrudeFace.Offset(target);
                Vector3I min = target.Block.Min + offset, max = target.Block.Max + offset;
                if (!GridBlocks.IsFree(grid, min, max, null) || !Claim(claimed, min, max))
                {
                    skipped++;
                    continue;
                }

                builders.Add(ExtrudeFace.Extruded(target));
            }

            if (builders.Count == 0)
            {
                context.Outcome = JobOutcome.Failed("Nothing to extrude: the space in front of the face is taken");
                yield break;
            }
            int shapes = JobLimits.EstimateShapes(grid);
            string tooBig;
            if (!JobLimits.FitsGrid(shapes, shapes + JobLimits.EstimateShapes(builders), out tooBig))
            {
                context.Outcome = JobOutcome.Failed(tooBig);
                yield break;
            }

            var support = new SupportCheck();
            foreach (var step in support.Run(context, grid, builders, null))
                yield return step;
            if (support.Stops)
                yield break;
            support.LeaveOut(grid, builders, null, null);

            foreach (var step in history.Snapshot(grid, EXTRUDE_LABEL, found.Groups.ToArray()))
                yield return step;
            yield return JobStep.InBackground(history.OffloadOld);
            int failed = 0;
            foreach (var builder in builders)
            {
                if (grid.Closed)
                    break;
                if (GridSync.AddBlock(grid, builder) == null)
                    failed++;
                yield return JobStep.Next;
            }

            if (failed > 0)
                context.Outcome = JobOutcome.DoneWithError(failed + " blocks could not be placed: Ctrl+Z to undo");
            else if (skipped > 0)
                context.Outcome = JobOutcome.Done(skipped + " blocks were blocked and left out");
            else
                context.Outcome = JobOutcome.Done();
        }

        static IEnumerable<JobStep> Intrude(JobContext context, IMyCubeGrid grid, ExtrudeFace found)
        {
            if (found.Targets.Count >= PlacementEdit.CountBlocks(grid))
            {
                context.Outcome = JobOutcome.Failed("Cannot remove every block of a grid");
                yield break;
            }

            foreach (var step in context.History.Snapshot(grid, INTRUDE_LABEL, found.Groups.ToArray()))
                yield return step;
            yield return JobStep.InBackground(context.History.OffloadOld);
            var removing = new List<IMySlimBlock>(found.Targets.Count);
            foreach (var target in found.Targets)
                removing.Add(target.Block);
            for (int i = 0; i < removing.Count; i += PlacementEdit.REMOVE_BATCH)
            {
                PlacementEdit.Remove(grid, removing, i, PlacementEdit.REMOVE_BATCH);
                yield return JobStep.Next;
            }
            context.Outcome = JobOutcome.Done();
        }

        static bool Claim(HashSet<Vector3I> claimed, Vector3I min, Vector3I max)
        {
            for (int x = min.X; x <= max.X; x++)
            for (int y = min.Y; y <= max.Y; y++)
            for (int z = min.Z; z <= max.Z; z++)
                if (claimed.Contains(new Vector3I(x, y, z)))
                    return false;
            for (int x = min.X; x <= max.X; x++)
            for (int y = min.Y; y <= max.Y; y++)
            for (int z = min.Z; z <= max.Z; z++)
                claimed.Add(new Vector3I(x, y, z));
            return true;
        }
    }
}
