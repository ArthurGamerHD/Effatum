using System;
using System.Collections.Generic;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Server.Jobs;
using Sandbox.Definitions;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;

namespace BuildersToolkit.Server.Editing
{
    /// <summary>
    /// The editor's operations that add, change or remove a selection's blocks (<see cref="RegionBuild"/>) on the
    /// server: it reads what the grid holds, works the cells out on a worker thread and edits like the other tools.
    /// </summary>
    public sealed class RegionBuildEdit
    {
        const string TOO_LARGE_GRID = "The grid is too large for this operation";

        public IMyCubeGrid Grid;
        public List<BoundingBoxI> Regions;
        public RegionBuild Operation;
        public FillMode FillMode;
        public bool KeepExisting;
        public int Width;
        public bool ArmorOnly;
        public bool ToHeavy;
        public bool UseSymmetry;

        /// <summary>The block to build; null for the operations that use none.</summary>
        public MyCubeBlockDefinition Block;

        public MyCubeBlockDefinition From;
        public Vector3 Color;
        public MyStringHash Skin;
        public long Identity;

        /// <summary>The definitions the player may build.</summary>
        public Func<MyCubeBlockDefinition, bool> Usable;

        readonly List<CellTransform> _mirrors = new List<CellTransform>();
        List<BoundingBoxI> _all;
        CellMask _mask;

        public IEnumerable<JobStep> Run(JobContext context)
        {
            GridSymmetry.GetMirrors(Grid, UseSymmetry, _mirrors);
            if (!RegionBlocks.FitsMirrored(Regions, _mirrors))
            {
                context.Outcome = JobOutcome.Failed("The selection is too large with its mirrors");
                yield break;
            }
            yield return JobStep.InBackground(() =>
            {
                _all = RegionCells.Union(Regions, _mirrors);
                _mask = new CellMask(_all);
            });
            IEnumerable<JobStep> steps;
            switch (Operation)
            {
                case RegionBuild.Fill:
                    steps = Fill(context);
                    break;
                case RegionBuild.FillNearest:
                    steps = FillNearest(context);
                    break;
                case RegionBuild.Replace:
                    steps = Replace(context);
                    break;
                case RegionBuild.ConvertArmor:
                    steps = ConvertArmor(context);
                    break;
                case RegionBuild.Hollow:
                    steps = Hollow(context);
                    break;
                case RegionBuild.FillGaps:
                    steps = FillGaps(context);
                    break;
                default:
                    steps = FillUnreachable(context);
                    break;
            }
            foreach (var step in steps)
                yield return step;
        }

        // A mirror's Top is the Bottom when the mirror turns up over, so the cells are mirrored, not found again.
        IEnumerable<JobStep> Fill(JobContext context)
        {
            List<Vector3I> cells = null;
            yield return JobStep.InBackground(() =>
            {
                cells = RegionCells.Fill(Regions, FillMode);
                if (_mirrors.Count == 0 || cells.Count > EditLimits.MAX_BLOCKS)
                    return;
                int count = cells.Count;
                var known = new HashSet<Vector3I>(cells, Vector3I.Comparer);
                foreach (CellTransform mirror in _mirrors)
                    for (int i = 0; i < count; i++)
                    {
                        Vector3I image = mirror.Transform(cells[i]);
                        if (known.Add(image))
                            cells.Add(image);
                    }
            });
            foreach (var step in Build(context, "Fill", cells, "Every cell is taken: turn off Keep Existing to replace " +
                                                              "the blocks"))
                yield return step;
        }

        IEnumerable<JobStep> FillGaps(JobContext context)
        {
            BoundingBoxI box = Grown(CellBoxes.Bounds(_all), Width + 1);
            if (CellBoxes.Volume(box) > GridCells.MAX_CELLS)
            {
                context.Outcome = JobOutcome.Failed("The selection is too large for this operation");
                yield break;
            }
            GridCells grid = GridCellsReader.Read(Grid, box);
            yield return JobStep.Next;
            List<Vector3I> cells = null;
            yield return JobStep.InBackground(() => cells = RegionCells.Gaps(grid, _all, Width));
            foreach (var step in Build(context, "Fill gaps", cells, "No gaps that narrow in the selection"))
                yield return step;
        }

        IEnumerable<JobStep> FillUnreachable(JobContext context)
        {
            BoundingBoxI box = Grown(new BoundingBoxI(Grid.Min, Grid.Max), 1);
            if (CellBoxes.Volume(box) > GridCells.MAX_CELLS)
            {
                context.Outcome = JobOutcome.Failed(TOO_LARGE_GRID);
                yield break;
            }
            GridCells grid = GridCellsReader.Read(Grid, box);
            yield return JobStep.Next;
            List<Vector3I> cells = null;
            yield return JobStep.InBackground(() => cells = RegionCells.Unreachable(grid, _all));
            foreach (var step in Build(context, "Fill unreachable", cells,
                         "Every empty cell of the selection can be reached from outside"))
                yield return step;
        }

        IEnumerable<JobStep> Build(JobContext context, string label, List<Vector3I> cells, string nothing)
        {
            if (IsTooMany(context, cells.Count))
                yield break;
            var builders = new List<MyObjectBuilder_CubeBlock>(cells.Count);
            var built = new List<Vector3I>(cells.Count);
            var overridden = new HashSet<IMySlimBlock>();
            foreach (Vector3I cell in cells)
            {
                IMySlimBlock existing = Grid.GetCubeBlock(cell);
                if (existing != null && (KeepExisting || Operation != RegionBuild.Fill))
                    continue;
                MyObjectBuilder_CubeBlock builder = CellBuild.Builder(Block, cell,
                    new MyBlockOrientation(Base6Directions.Direction.Forward, Base6Directions.Direction.Up), Color, Skin,
                    Identity);
                if (builder == null)
                {
                    context.Outcome = JobOutcome.Failed("The block could not be placed");
                    yield break;
                }
                if (existing != null)
                    overridden.Add(existing);
                builders.Add(builder);
                built.Add(cell);
                yield return JobStep.Next;
            }
            foreach (var step in Finish(context, label, builders, built, overridden, nothing))
                yield return step;
        }

        IEnumerable<JobStep> FillNearest(JobContext context)
        {
            BoundingBoxI box = CellBoxes.Bounds(_all);
            if (CellBoxes.Volume(box) > GridCells.MAX_CELLS)
            {
                context.Outcome = JobOutcome.Failed("The selection is too large for this operation");
                yield break;
            }
            var usable = new Dictionary<MyDefinitionId, bool>(MyDefinitionId.Comparer);
            var sources = new List<Vector3I>();
            foreach (IMySlimBlock block in RegionBlocks.In(Grid, _mask))
            {
                var definition = (MyCubeBlockDefinition)block.BlockDefinition;
                if (definition.Size != Vector3I.One || !GridCellsReader.IsArmor(block))
                    continue;
                bool use;
                if (!usable.TryGetValue(definition.Id, out use))
                    usable[definition.Id] = use = Usable(definition);
                if (use)
                    sources.Add(block.Min);
            }
            if (sources.Count == 0)
            {
                context.Outcome = JobOutcome.Failed("The selection has no armor blocks to copy");
                yield break;
            }
            GridCells grid = GridCellsReader.Read(Grid, box);
            yield return JobStep.Next;
            List<KeyValuePair<Vector3I, Vector3I>> nearest = null;
            yield return JobStep.InBackground(() => nearest = RegionCells.Nearest(grid, _all, sources));
            if (IsTooMany(context, nearest.Count))
                yield break;
            var builders = new List<MyObjectBuilder_CubeBlock>(nearest.Count);
            var built = new List<Vector3I>(nearest.Count);
            foreach (KeyValuePair<Vector3I, Vector3I> pair in nearest)
            {
                IMySlimBlock source = Grid.GetCubeBlock(pair.Value);
                if (source == null || Grid.GetCubeBlock(pair.Key) != null)
                    continue;
                MyObjectBuilder_CubeBlock builder = CellBuild.Builder((MyCubeBlockDefinition)source.BlockDefinition,
                    pair.Key, source.Orientation, source.ColorMaskHSV, source.SkinSubtypeId, Identity);
                if (builder == null)
                    continue;
                builders.Add(builder);
                built.Add(pair.Key);
                yield return JobStep.Next;
            }
            foreach (var step in Finish(context, "Fill nearest", builders, built, new HashSet<IMySlimBlock>(),
                         "The selection has no empty cells"))
                yield return step;
        }

        IEnumerable<JobStep> Finish(JobContext context, string label, List<MyObjectBuilder_CubeBlock> builders,
            List<Vector3I> cells, HashSet<IMySlimBlock> overridden, string nothing)
        {
            if (builders.Count == 0)
            {
                context.Outcome = JobOutcome.Nothing(nothing);
                yield break;
            }
            List<BoundingBoxI> regions = null;
            yield return JobStep.InBackground(() => regions = CellBoxes.Merge(cells));
            foreach (var step in CellBuild.Run(context, Grid, label, regions.ToArray(), builders, overridden, 0))
                yield return step;
            if (context.Outcome.Success && !context.Outcome.IsError)
                context.Outcome = JobOutcome.Done("Placed " + RegionBlocks.Count(builders.Count));
        }

        static bool IsTooMany(JobContext context, int count)
        {
            if (count <= EditLimits.MAX_BLOCKS)
                return false;
            context.Outcome = JobOutcome.Failed("That is " + count + " blocks, more than " + EditLimits.MAX_BLOCKS +
                                                " at once");
            return true;
        }

        IEnumerable<JobStep> Replace(JobContext context)
        {
            var changes = new List<ReplaceEdit.Change>();
            foreach (IMySlimBlock block in RegionBlocks.In(Grid, _mask))
                if (block.BlockDefinition.Id == From.Id && From.Id != Block.Id)
                    changes.Add(new ReplaceEdit.Change { Block = block, Definition = Block });
            if (changes.Count == 0)
            {
                context.Outcome = JobOutcome.Nothing("Nothing to replace in the selection");
                yield break;
            }
            foreach (var step in ReplaceEdit.Run(context, Grid, "Replace", "Replaced ", changes, Identity))
                yield return step;
        }

        IEnumerable<JobStep> ConvertArmor(JobContext context)
        {
            var changes = new List<ReplaceEdit.Change>();
            var others = new Dictionary<MyDefinitionId, MyCubeBlockDefinition>(MyDefinitionId.Comparer);
            foreach (IMySlimBlock block in RegionBlocks.In(Grid, _mask))
            {
                var definition = (MyCubeBlockDefinition)block.BlockDefinition;
                MyCubeBlockDefinition other;
                if (!others.TryGetValue(definition.Id, out other))
                    others[definition.Id] = other = ArmorWeights.Other(definition, ToHeavy, Usable);
                if (other != null)
                    changes.Add(new ReplaceEdit.Change { Block = block, Definition = other });
            }
            if (changes.Count == 0)
            {
                context.Outcome = JobOutcome.Nothing("No " + (ToHeavy ? "light" : "heavy") + " armor in the selection");
                yield break;
            }
            foreach (var step in ReplaceEdit.Run(context, Grid, "Convert armor", "Converted ", changes, Identity))
                yield return step;
        }

        IEnumerable<JobStep> Hollow(JobContext context)
        {
            BoundingBoxI box = Grown(new BoundingBoxI(Grid.Min, Grid.Max), 1);
            if (CellBoxes.Volume(box) > GridCells.MAX_CELLS)
            {
                context.Outcome = JobOutcome.Failed(TOO_LARGE_GRID);
                yield break;
            }
            GridCells grid = GridCellsReader.Read(Grid, box);
            yield return JobStep.Next;
            byte[] depths = null;
            yield return JobStep.InBackground(() => depths = RegionCells.Depths(grid, Width, ArmorOnly));

            var removing = new HashSet<IMySlimBlock>();
            var removed = new bool[grid.Count];
            foreach (IMySlimBlock block in RegionBlocks.In(Grid, _mask))
                if ((!ArmorOnly || GridCellsReader.IsArmor(block)) && IsInside(grid, depths, block) &&
                    removing.Add(block))
                    foreach (Vector3I cell in RegionBlocks.Cells(block))
                        removed[grid.Index(cell)] = true;
            yield return JobStep.Next;

            HashSet<Vector3I> struts = null;
            yield return JobStep.InBackground(() => struts = RegionCells.Struts(grid, removed));
            int kept = 0;
            foreach (Vector3I cell in struts)
                if (removing.Remove(Grid.GetCubeBlock(cell)))
                    kept++;
            int count = removing.Count;
            if (count == 0)
            {
                context.Outcome = JobOutcome.Nothing("Nothing inside the walls to remove");
                yield break;
            }
            foreach (var step in EraseExtrudeEdits.Remove(context, Grid, "Hollow", removing))
                yield return step;
            if (context.Outcome.Success)
                context.Outcome = JobOutcome.Done("Removed " + RegionBlocks.Count(count) +
                                                  (kept > 0 ? "; left " + kept + " to hold parts together" : ""));
        }

        bool IsInside(GridCells grid, byte[] depths, IMySlimBlock block)
        {
            foreach (Vector3I cell in RegionBlocks.Cells(block))
                if (!_mask.Contains(cell) || !grid.Contains(cell) || depths[grid.Index(cell)] != 0)
                    return false;
            return true;
        }

        static BoundingBoxI Grown(BoundingBoxI box, int by)
        {
            return new BoundingBoxI(box.Min - new Vector3I(by), box.Max + new Vector3I(by));
        }
    }
}
