using System.Collections.Generic;
using BuildersToolkit.Common.Grids;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Common.Editing
{
    /// <summary>The placement tools, as a job names them: the server derives how each behaves from this alone.</summary>
    public enum PlacementKind
    {
        Move = 0,

        Clone = 1,

        /// <summary>Copies side by side; with Allow Partial, blocked blocks are left out instead of stopping it.</summary>
        Stack = 2,

        /// <summary>Overlapping copies along a path, each block its own job, merging into what is already there.</summary>
        Smear = 3
    }

    public struct PlacementSettings
    {
        public PlacementKind Kind;

        /// <summary>Keep Existing: Yes: blocks in the way block the copy. No (override): they are replaced.</summary>
        public bool KeepExisting;

        /// <summary>Allow Partial (Stack, Smear): a blocked block is left out instead of stopping the edit.</summary>
        public bool AllowPartial;

        /// <summary>Copy Empty: the selection's empty cells are copied too, clearing the blocks where they land.</summary>
        public bool CopyEmpty;

        public string Label => Kind.ToString();

        public bool KeepsOriginals => Kind != PlacementKind.Move;

        /// <summary>Copies may overlap each other and the originals, each block weighed on its own (Smear).</summary>
        public bool MergesCopies => Kind == PlacementKind.Smear;

        public bool AllowsPartial => Kind == PlacementKind.Stack && AllowPartial;

        public bool Overrides => !KeepExisting;
    }

    /// <summary>One run of a placement: blocks taken from a source box and where their cells go, one per copy.</summary>
    public sealed class PlacementAction
    {
        public BoundingBoxI Source;

        // Identity for the selection itself, else the symmetry mirror this run happens in.
        public CellTransform Mirror;
        public bool IsMirrored;

        public readonly List<CellTransform> Placements = new List<CellTransform>();
        public readonly List<IMySlimBlock> Blocks = new List<IMySlimBlock>();

        public BoundingBoxI Destination(int copy)
        {
            return Placements[copy].Transform(Source.Min, Source.Max);
        }
    }

    /// <summary>A copy of a run that will be placed: all its blocks, or (merging or partial copies) those that fit.</summary>
    public sealed class PlacementJob
    {
        public PlacementAction Action;
        public int Copy;
        public readonly List<IMySlimBlock> Blocks = new List<IMySlimBlock>();

        public CellTransform Placement => Action.Placements[Copy];
    }

    /// <summary>
    /// What a placement (Move, Clone, Stack, Smear) does to a grid, worked out from coordinates alone: the selection's
    /// box, the turn or flip, the copies' offsets and the symmetry mirrors. The client works it out for its preview,
    /// the server again, on its own grid, for the edit. Each run (the selection, then each mirror) takes the blocks
    /// lying entirely inside its source box that no earlier run took; mirrors that take no block are left out.
    /// </summary>
    public sealed class PlacementPlan
    {
        readonly List<PlacementAction> _actions = new List<PlacementAction>();
        readonly HashSet<IMySlimBlock> _taken = new HashSet<IMySlimBlock>();
        readonly HashSet<Vector3I> _claimedCells = new HashSet<Vector3I>();
        readonly List<IMySlimBlock> _found = new List<IMySlimBlock>();
        readonly List<IMySlimBlock> _gridBlocks = new List<IMySlimBlock>();

        public List<PlacementAction> Actions => _actions;

        /// <summary>After <see cref="Simulate"/>: the blocks a move removes (its sources' blocks); empty for copies.</summary>
        public HashSet<IMySlimBlock> Taken => _taken;

        public int BlockCount
        {
            get
            {
                int count = 0;
                foreach (var action in _actions)
                    count += action.Blocks.Count;
                return count;
            }
        }

        public int PlacementCount
        {
            get
            {
                int count = 0;
                foreach (var action in _actions)
                    count += action.Blocks.Count * action.Placements.Count;
                return count;
            }
        }

        public void Build(IMyCubeGrid grid, BoundingBoxI source, List<CellTransform> mirrors)
        {
            _actions.Clear();
            _taken.Clear();
            AddAction(grid, source, default(CellTransform), false);
            foreach (var mirror in mirrors)
                AddAction(grid, mirror.Transform(source.Min, source.Max), mirror, true);
            _taken.Clear();
        }

        public void Place(GridRotation rotation, List<Vector3I> offsets)
        {
            if (_actions.Count == 0)
                return;
            BoundingBoxI source = _actions[0].Source;
            foreach (var action in _actions)
            {
                action.Placements.Clear();
                foreach (var offset in offsets)
                {
                    CellTransform primary = CellTransform.About(rotation, source, offset);
                    action.Placements.Add(action.IsMirrored ? primary.Mirrored(action.Mirror) : primary);
                }
            }
        }

        void AddAction(IMyCubeGrid grid, BoundingBoxI source, CellTransform mirror, bool isMirrored)
        {
            GridBlocks.GetContained(grid, source, _found);
            var action = new PlacementAction { Source = source, Mirror = mirror, IsMirrored = isMirrored };
            foreach (var block in _found)
                if (_taken.Add(block))
                    action.Blocks.Add(block);
            _found.Clear();
            if (action.Blocks.Count > 0 || _actions.Count == 0)
                _actions.Add(action);
        }

        /// <summary>
        /// Fills <paramref name="accepted"/> with the jobs that fit, <paramref name="overridden"/> with the blocks
        /// override (or Copy Empty) removes for them and <see cref="Taken"/> with the blocks a move removes. Moved blocks may land in
        /// cells they leave; no two copies may put blocks in the same cell. Returns true if a blocked job stops the
        /// whole edit.
        /// </summary>
        public bool Simulate(IMyCubeGrid grid, PlacementSettings settings, List<PlacementJob> accepted,
            HashSet<IMySlimBlock> overridden, out int jobs, out int skipped)
        {
            _taken.Clear();
            if (!settings.KeepsOriginals)
                foreach (var action in _actions)
                    foreach (var block in action.Blocks)
                        _taken.Add(block);
            _claimedCells.Clear();
            if (settings.MergesCopies)
                ClaimSources();

            // Merging and partial edits weigh each block on its own; else a copy goes whole or not at all.
            bool perBlock = settings.MergesCopies || settings.AllowsPartial;
            var copyObstacles = new HashSet<IMySlimBlock>();
            var blockObstacles = new HashSet<IMySlimBlock>();
            var copyCells = new List<BoundingBoxI>();
            jobs = 0;
            skipped = 0;
            bool stopped = false;
            foreach (var action in _actions)
            {
                for (int copy = 0; copy < action.Placements.Count && !stopped; copy++)
                {
                    jobs++;
                    var job = new PlacementJob { Action = action, Copy = copy };
                    copyObstacles.Clear();
                    copyCells.Clear();
                    bool ok = true;
                    foreach (var block in action.Blocks)
                    {
                        BoundingBoxI cells = action.Placements[copy].Transform(block.Min, block.Max);
                        if (perBlock)
                        {
                            // Where an earlier copy or an original already is, a merging block merges into it; a
                            // partial one is blocked there.
                            if (IsClaimed(cells))
                            {
                                if (!settings.MergesCopies)
                                    skipped++;
                                continue;
                            }
                            blockObstacles.Clear();
                            if (GridBlocks.GetObstacles(grid, cells.Min, cells.Max, _taken, blockObstacles) &&
                                !settings.Overrides)
                            {
                                // Allow Partial: No: merging copies too stop at the first blocked block.
                                if (!settings.AllowPartial)
                                {
                                    stopped = true;
                                    break;
                                }
                                skipped++;
                                continue;
                            }

                            Claim(cells);
                            overridden.UnionWith(blockObstacles);
                            job.Blocks.Add(block);
                            continue;
                        }

                        copyCells.Add(cells);
                        if (IsClaimed(cells) ||
                            GridBlocks.GetObstacles(grid, cells.Min, cells.Max, _taken, copyObstacles) &&
                            !settings.Overrides)
                        {
                            ok = false;
                            break;
                        }
                    }

                    if (stopped)
                        break;
                    if (perBlock)
                    {
                        if (job.Blocks.Count > 0)
                            accepted.Add(job);
                        continue;
                    }

                    if (ok)
                    {
                        job.Blocks.AddRange(action.Blocks);
                        accepted.Add(job);
                        foreach (var cells in copyCells)
                            Claim(cells);
                        overridden.UnionWith(copyObstacles);
                    }
                    else if (!settings.AllowsPartial)
                        stopped = true;
                }

                if (stopped)
                    break;
            }

            _claimedCells.Clear();
            if (settings.CopyEmpty && !stopped)
                ClearEmptyCells(grid, settings, accepted, overridden);
            return stopped;
        }

        // Each placed copy's box ends up as its source: a block with a cell where the source has none is removed.
        // The grid's blocks are walked rather than the box's cells, which may number millions. A smear merges into
        // what is there, so its originals stay.
        void ClearEmptyCells(IMyCubeGrid grid, PlacementSettings settings, List<PlacementJob> accepted,
            HashSet<IMySlimBlock> overridden)
        {
            _gridBlocks.Clear();
            grid.GetBlocks(_gridBlocks);
            foreach (var job in accepted)
            {
                BoundingBoxI box = job.Action.Destination(job.Copy);
                CellTransform placement = job.Placement;
                foreach (var block in _gridBlocks)
                {
                    if (_taken.Contains(block) || overridden.Contains(block) ||
                        settings.MergesCopies && IsOriginal(block))
                        continue;
                    Vector3I min = Vector3I.Max(block.Min, box.Min);
                    Vector3I max = Vector3I.Min(block.Max, box.Max);
                    if (HasEmptySource(grid, placement, min, max))
                        overridden.Add(block);
                }
            }
            _gridBlocks.Clear();
        }

        static bool HasEmptySource(IMyCubeGrid grid, CellTransform placement, Vector3I min, Vector3I max)
        {
            for (int x = min.X; x <= max.X; x++)
            for (int y = min.Y; y <= max.Y; y++)
            for (int z = min.Z; z <= max.Z; z++)
                if (grid.GetCubeBlock(placement.InverseTransform(new Vector3I(x, y, z))) == null)
                    return true;
            return false;
        }

        bool IsOriginal(IMySlimBlock block)
        {
            foreach (var action in _actions)
                if (action.Blocks.Contains(block))
                    return true;
            return false;
        }

        public void ClearClaims()
        {
            _claimedCells.Clear();
        }

        /// <summary>The originals' cells count as filled: copies merging onto them place nothing there.</summary>
        public void ClaimSources()
        {
            foreach (var action in _actions)
                foreach (var block in action.Blocks)
                    Claim(new BoundingBoxI(block.Min, block.Max));
        }

        public bool IsClaimed(BoundingBoxI cells)
        {
            for (int x = cells.Min.X; x <= cells.Max.X; x++)
            for (int y = cells.Min.Y; y <= cells.Max.Y; y++)
            for (int z = cells.Min.Z; z <= cells.Max.Z; z++)
                if (_claimedCells.Contains(new Vector3I(x, y, z)))
                    return true;
            return false;
        }

        public void Claim(BoundingBoxI cells)
        {
            for (int x = cells.Min.X; x <= cells.Max.X; x++)
            for (int y = cells.Min.Y; y <= cells.Max.Y; y++)
            for (int z = cells.Min.Z; z <= cells.Max.Z; z++)
                _claimedCells.Add(new Vector3I(x, y, z));
        }
    }
}
