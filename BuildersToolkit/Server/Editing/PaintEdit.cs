using System.Collections.Generic;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Server.Jobs;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Server.Editing
{
    /// <summary>
    /// Paint on the server: blocks take a colour, nothing else about them changing. Undo paints the old colours back.
    /// </summary>
    public static class PaintEdit
    {
        const string LABEL = "Paint";

        public static IEnumerable<JobStep> Run(JobContext context, IMyCubeGrid grid, Vector3I cell, PaintMode mode,
            Vector3 colorMaskHsv, bool useSymmetry)
        {
            var mirrors = new List<CellTransform>();
            GridSymmetry.GetMirrors(grid, useSymmetry, mirrors);
            var targets = new List<IMySlimBlock>(PaintSets.Find(grid, cell, mode, mirrors));
            int total = targets.Count;
            targets.RemoveAll(block => PaintSets.SameColor(block.ColorMaskHSV, colorMaskHsv));
            if (targets.Count == 0)
            {
                context.Outcome = JobOutcome.Nothing(total == 0 ? "Nothing to paint here" : "Already that colour");
                yield break;
            }

            context.History.SnapshotColors(grid, LABEL, targets);
            yield return JobStep.Next;

            // One request colours a whole box: the grid's at once when every block changes.
            if (mode == PaintMode.Grid && targets.Count == total)
                grid.ColorBlocks(grid.Min, grid.Max, colorMaskHsv);
            else
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    if (grid.Closed)
                        break;
                    grid.ColorBlocks(targets[i].Min, targets[i].Min, colorMaskHsv);
                    if (i % UndoHistory.PAINT_BATCH == UndoHistory.PAINT_BATCH - 1)
                        yield return JobStep.Next;
                }
            }

            context.Outcome = JobOutcome.Done("Painted " + targets.Count + (targets.Count == 1 ? " block" : " blocks"));
        }
    }
}
