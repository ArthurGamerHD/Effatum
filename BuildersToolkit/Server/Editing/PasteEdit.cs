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
    /// or are left out (Keep Existing, Allow Partial), or are replaced. Copied air clears the blocks it lands on,
    /// whatever Keep Existing says, as the placement tools' Copy Empty.
    /// </summary>
    public static class PasteEdit
    {
        const string LABEL = "Paste";
        const string CUT_LABEL = "Cut";

        static readonly Dictionary<ulong, ClipboardContent> Clipboards = new Dictionary<ulong, ClipboardContent>();

        // The editor's Duplicate goes through a paste too, but leaves the player's clipboard as it was.
        static readonly Dictionary<ulong, ClipboardContent> Duplicates = new Dictionary<ulong, ClipboardContent>();

        public static bool TryGet(ulong player, bool duplicate, out ClipboardContent content)
        {
            return (duplicate ? Duplicates : Clipboards).TryGetValue(player, out content);
        }

        public static void Forget(ulong player)
        {
            Clipboards.Remove(player);
            Duplicates.Remove(player);
        }

        public static void Clear()
        {
            Clipboards.Clear();
            Duplicates.Clear();
        }

        public static IEnumerable<JobStep> Copy(JobContext context, ulong player, IMyCubeGrid grid,
            IList<BoundingBoxI> selection, bool copyEmpty, bool cut, bool toDuplicate,
            bool useSymmetry)
        {
            var taken = new List<IMySlimBlock>();
            ClipboardContent content = ClipboardContent.Capture(grid, selection, copyEmpty, taken);
            int count = content.Blocks.Count;
            if (count == 0 && !copyEmpty)
            {
                context.Outcome = JobOutcome.Failed("Nothing to copy: no block lies entirely inside the selection");
                yield break;
            }
            if (count > EditLimits.MAX_BLOCKS)
            {
                context.Outcome = JobOutcome.Failed("The selection holds " + count + " blocks: at most " +
                                                    EditLimits.MAX_BLOCKS + " can be copied");
                yield break;
            }

            if (cut && useSymmetry)
                AddMirrored(grid, selection, taken);
            if (cut && count > 0 && taken.Count >= PlacementEdit.CountBlocks(grid))
            {
                context.Outcome = JobOutcome.Failed("Cannot cut every block of a grid");
                yield break;
            }

            yield return JobStep.Next;
            (toDuplicate ? Duplicates : Clipboards)[player] = content;
            if (cut && count > 0)
            {
                // Exactly the cut blocks' cells: undo puts back these blocks and nothing else.
                UndoHistory history = context.History;
                var regions = new BoundingBoxI[taken.Count];
                for (int i = 0; i < taken.Count; i++)
                    regions[i] = new BoundingBoxI(taken[i].Min, taken[i].Max);
                foreach (var step in history.Snapshot(grid, CUT_LABEL, regions))
                    yield return step;
                yield return JobStep.InBackground(history.OffloadOld);
                for (int i = 0; i < taken.Count; i += PlacementEdit.REMOVE_BATCH)
                {
                    PlacementEdit.Remove(grid, taken, i, PlacementEdit.REMOVE_BATCH);
                    yield return JobStep.Next;
                }
            }
            context.Outcome = JobOutcome.Done((cut ? "Cut " : toDuplicate ? "Duplicated " : "Copied ") + count +
                                              (count == 1 ? " block" : " blocks") +
                                              (copyEmpty ? " and the empty space" : ""));
        }

        static void AddMirrored(IMyCubeGrid grid, IList<BoundingBoxI> selection, List<IMySlimBlock> taken)
        {
            var mirrors = new List<CellTransform>();
            GridSymmetry.GetMirrors(grid, true, mirrors);
            var known = new HashSet<IMySlimBlock>(taken);
            var mirrored = new List<IMySlimBlock>();
            foreach (CellTransform mirror in mirrors)
            {
                var regions = new List<BoundingBoxI>(selection.Count);
                foreach (BoundingBoxI region in selection)
                    regions.Add(mirror.Transform(region.Min, region.Max));
                mirrored.Clear();
                ClipboardContent.Capture(grid, regions, false, mirrored);
                foreach (IMySlimBlock block in mirrored)
                    if (known.Add(block))
                        taken.Add(block);
            }
        }

        static bool Claim(HashSet<Vector3I> claimed, BoundingBoxI cells)
        {
            for (int x = cells.Min.X; x <= cells.Max.X; x++)
            for (int y = cells.Min.Y; y <= cells.Max.Y; y++)
            for (int z = cells.Min.Z; z <= cells.Max.Z; z++)
                if (claimed.Contains(new Vector3I(x, y, z)))
                    return false;
            for (int x = cells.Min.X; x <= cells.Max.X; x++)
            for (int y = cells.Min.Y; y <= cells.Max.Y; y++)
            for (int z = cells.Min.Z; z <= cells.Max.Z; z++)
                claimed.Add(new Vector3I(x, y, z));
            return true;
        }

        public static IEnumerable<JobStep> Paste(JobContext context, IMyCubeGrid grid, ClipboardContent content,
            CellTransform placement, bool keepExisting, bool allowPartial, bool useSymmetry)
        {
            UndoHistory history = context.History;
            var mirrors = new List<CellTransform>();
            GridSymmetry.GetMirrors(grid, useSymmetry, mirrors);
            var placements = new List<CellTransform> { placement };
            foreach (CellTransform mirror in mirrors)
                placements.Add(placement.Then(mirror));
            long most = (long)content.Blocks.Count * placements.Count;
            if (most > EditLimits.MAX_BLOCKS)
            {
                context.Outcome = JobOutcome.Failed("The paste has " + most + " blocks with its mirrors, more than " +
                                                    EditLimits.MAX_BLOCKS + " at once");
                yield break;
            }

            // The mirrors copy the blocks as pasted, turned or flipped, as the client's preview shows them.
            var pasted = new List<SourceBlock>(content.Blocks.Count);
            MirroredText text = null;
            yield return JobStep.InBackground(() =>
            {
                foreach (var block in content.Blocks)
                    pasted.Add(SourceBlock.From(BlockTransform.Apply(block, placement, true)));
                if (mirrors.Count > 0)
                    text = MirroredText.Of(pasted);
            });

            var accepted = new List<KeyValuePair<SourceBlock, CellTransform?>>();
            var overridden = new HashSet<IMySlimBlock>();
            var obstacles = new HashSet<IMySlimBlock>();
            var claimed = new HashSet<Vector3I>(Vector3I.Comparer);
            int skipped = 0;
            for (int i = 0; i <= mirrors.Count; i++)
            {
                CellTransform? mirror = i > 0 ? mirrors[i - 1] : (CellTransform?)null;
                var texts = new Dictionary<List<Vector3I>, bool>();
                foreach (var block in pasted)
                {
                    BoundingBoxI cells = mirror.HasValue
                        ? text.Place(mirror.Value, block.Min, block.Max)
                        : new BoundingBoxI(block.Min, block.Max);
                    // Where the paste crosses a plane its own block stands, not the mirrored one. A text goes
                    // whole or not at all: parts of two would read as neither.
                    if (mirrors.Count > 0)
                    {
                        List<Vector3I> own = mirror.HasValue ? text.TextAt(block.Min) : null;
                        bool fits = true;
                        if (own != null && !texts.TryGetValue(own, out fits))
                        {
                            fits = true;
                            foreach (Vector3I cell in own)
                                fits &= !claimed.Contains(text.Place(mirror.Value, cell, cell).Min);
                            texts[own] = fits;
                        }
                        if (!fits || !Claim(claimed, cells))
                            continue;
                    }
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
                    accepted.Add(new KeyValuePair<SourceBlock, CellTransform?>(block, mirror));
                }
            }

            foreach (CellTransform copy in placements)
                content.GetClearedByAir(grid, copy, overridden);
            if (accepted.Count == 0 && overridden.Count == 0)
            {
                context.Outcome = JobOutcome.Failed(content.Blocks.Count == 0
                    ? "Nothing to paste: the copied space is empty here already"
                    : "The destination is blocked");
                yield break;
            }
            if (overridden.Count >= PlacementEdit.CountBlocks(grid))
            {
                context.Outcome = JobOutcome.Failed("Cannot replace every block of a grid");
                yield break;
            }

            var sourceBuilders = new List<MyObjectBuilder_CubeBlock>(accepted.Count);
            foreach (var block in accepted)
                sourceBuilders.Add(block.Key.Builder);
            int shapes = JobLimits.EstimateShapes(grid);
            string tooBig;
            if (!JobLimits.FitsGrid(shapes, shapes - JobLimits.EstimateShapes(overridden) +
                                            JobLimits.EstimateShapes(sourceBuilders), out tooBig))
            {
                context.Outcome = JobOutcome.Failed(tooBig);
                yield break;
            }

            yield return JobStep.Next;
            var builders = new List<MyObjectBuilder_CubeBlock>(accepted.Count);
            var groups = new List<string[]>(accepted.Count);
            yield return JobStep.InBackground(() =>
            {
                foreach (var block in accepted)
                {
                    builders.Add(block.Value.HasValue
                        ? BlockTransform.Apply(block.Key, block.Value.Value, true, text)
                        : block.Key.Builder);
                    groups.Add(null);
                }
            });

            var support = new SupportCheck();
            foreach (var step in support.Run(context, grid, builders, overridden))
                yield return step;
            if (support.Stops)
                yield break;
            support.LeaveOut(grid, builders, groups, overridden);

            BoundingBoxI destination = placement.Transform(content.Box.Min, content.Box.Max);
            foreach (var step in history.Snapshot(grid, LABEL, GridSymmetry.Regions(destination, mirrors)))
                yield return step;
            yield return JobStep.InBackground(history.OffloadOld);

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
                context.Step(removeSteps + GridMerge.Step(next), steps);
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
