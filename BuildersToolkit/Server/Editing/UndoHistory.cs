using System;
using System.Collections.Generic;
using Adk.Utils;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Server.Jobs;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.ObjectBuilders;
using VRage.Utils;
using VRageMath;

namespace BuildersToolkit.Server.Editing
{
    /// <summary>
    /// One player's Ctrl+Z, kept by the server. A snapshot keeps every block touching its regions, whole, so blocks
    /// reaching across a region's edge come back too; entities an edit took along (Copy Entities) are put back as well.
    /// Only the newest snapshots stay in memory: older ones are offloaded to <see cref="SnapshotFiles"/>, at most
    /// 16 MB per player (the oldest are dropped to fit), and snapshots expire after <see cref="MaxAge"/>. Undo first
    /// saves what it is about to change, for Ctrl+Y (redo), which saves the same way for undo again; redo entries live
    /// in memory only and go as soon as a new edit takes a snapshot.
    /// </summary>
    public sealed class UndoHistory : IDisposable
    {
        const int CAPACITY = 32;
        const int IN_MEMORY = 4;
        internal const int PAINT_BATCH = 256;
        const long MAX_OFFLOADED_BYTES = 16L * 1024 * 1024;
        const int MAX_CLOSE_FRAMES = 10;
        const int SETTLE_FRAMES = 5;

        public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(30);

        readonly ulong _owner;
        readonly List<Entry> _entries = new List<Entry>();
        readonly List<Entry> _redo = new List<Entry>();

        sealed class Entry
        {
            public long GridId;
            public string Label;
            public DateTime Time;
            public BoundingBoxI[] Regions;

            // Null while offloaded to File, with Removed.
            public List<Saved> Blocks;
            public string File;
            public long FileBytes;
            public readonly List<long> Created = new List<long>();
            public List<MyObjectBuilder_EntityBase> Removed = new List<MyObjectBuilder_EntityBase>();
            public readonly List<KeyValuePair<long, MatrixD>> Moved = new List<KeyValuePair<long, MatrixD>>();
            // Grids the edit made a station or a ship, and whether they were static before.
            public readonly List<KeyValuePair<long, bool>> Converted = new List<KeyValuePair<long, bool>>();
            // Pairs of parts (block entity ids) the edit joined, which undo parts, and parted, which undo joins.
            public readonly List<KeyValuePair<long, long>> Linked = new List<KeyValuePair<long, long>>();
            public readonly List<KeyValuePair<long, long>> Unlinked = new List<KeyValuePair<long, long>>();
            // Heads the edit joined or parted hang from other bases too, which joining them again must not let go.
            public bool KeepsBases;
            // How the edit moved joints; putting the entry back plays it backwards, or forwards when it is a redo.
            public LoopMotion Motion;
            public bool MotionForward;
            // Pistons the edit moved, as they were.
            public readonly List<PistonDrive.State> Pistons = new List<PistonDrive.State>();
            // Blocks the edit only painted, and their colours before it; with no regions, nothing else changed.
            public List<Painted> Colors;
        }

        struct Painted
        {
            public Vector3I Min;
            public Vector3 Color;
        }

        public UndoHistory(ulong owner)
        {
            _owner = owner;
        }

        struct Saved
        {
            public MyObjectBuilder_CubeBlock Builder;
            public Vector3I Min;
            public Vector3I Max;
        }

        public int Count => _entries.Count;

        public int RedoCount => _redo.Count;

        public IEnumerable<JobStep> Snapshot(IMyCubeGrid grid, string label, BoundingBoxI[] regions)
        {
            _redo.Clear();
            var blocks = new List<IMySlimBlock>();
            GridBlocks.GetIntersecting(grid, regions, blocks);
            var saved = new List<Saved>(blocks.Count);
            foreach (var block in blocks)
            {
                saved.Add(new Saved { Builder = GridBlocks.Capture(block), Min = block.Min, Max = block.Max });
                yield return JobStep.Next;
            }

            _entries.Add(new Entry
            {
                GridId = grid.EntityId, Label = label, Time = DateTime.UtcNow, Regions = regions, Blocks = saved
            });
            if (_entries.Count > CAPACITY)
                Drop(0);
        }

        /// <summary>
        /// A snapshot of the blocks' colours alone, for an edit that only paints them: undo paints them back.
        /// </summary>
        public void SnapshotColors(IMyCubeGrid grid, string label, List<IMySlimBlock> blocks)
        {
            _redo.Clear();
            _entries.Add(new Entry
            {
                GridId = grid.EntityId, Label = label, Time = DateTime.UtcNow, Regions = new BoundingBoxI[0],
                Blocks = new List<Saved>(), Colors = CaptureColors(blocks)
            });
            if (_entries.Count > CAPACITY)
                Drop(0);
        }

        /// <summary>
        /// A snapshot of no blocks, for an edit on whole grids: what it removes and moves is recorded after
        /// (<see cref="RecordRemoved"/>, <see cref="RecordMoved"/>), and undo needs no grid to bring them back.
        /// </summary>
        public void SnapshotEntities(IMyCubeGrid grid, string label)
        {
            _redo.Clear();
            _entries.Add(new Entry
            {
                GridId = grid.EntityId, Label = label, Time = DateTime.UtcNow, Regions = new BoundingBoxI[0],
                Blocks = new List<Saved>()
            });
            if (_entries.Count > CAPACITY)
                Drop(0);
        }

        /// <summary>
        /// Offloads the snapshots past the newest few to files. Touches no game state: run it on a worker thread, with
        /// nothing else using this history meanwhile.
        /// </summary>
        public void OffloadOld()
        {
            // The newest snapshot still collects the entities its edit records, so it is never the one offloaded.
            for (int i = 0; i < _entries.Count - IN_MEMORY; i++)
            {
                if (Offload(_entries[i]))
                    continue;
                // Too big for the cap alone: it and everything older go.
                for (int j = i; j >= 0; j--)
                    Drop(j);
                i = -1;
            }

            long offloaded = 0;
            foreach (var entry in _entries)
                offloaded += entry.FileBytes;
            while (offloaded > MAX_OFFLOADED_BYTES && _entries.Count > 0 && _entries[0].File != null)
            {
                offloaded -= _entries[0].FileBytes;
                Drop(0);
            }
        }

        public void Prune(DateTime now)
        {
            while (_redo.Count > 0 && now - _redo[0].Time > MaxAge)
                _redo.RemoveAt(0);
            while (_entries.Count > 0 && now - _entries[0].Time > MaxAge)
                Drop(0);
        }

        public void Dispose()
        {
            _redo.Clear();
            while (_entries.Count > 0)
                Drop(_entries.Count - 1);
        }

        void Drop(int index)
        {
            if (_entries[index].File != null)
                SnapshotFiles.Delete(_entries[index].File);
            _entries.RemoveAt(index);
        }

        bool Offload(Entry entry)
        {
            if (entry.File != null || entry.Colors != null && entry.Regions.Length == 0)
                return true;
            var data = new OffloadedSnapshot();
            foreach (var saved in entry.Blocks)
            {
                data.Blocks.Add(saved.Builder);
                data.Mins.Add(saved.Min);
                data.Maxs.Add(saved.Max);
            }
            data.Removed.AddRange(entry.Removed);

            byte[] bytes = MyAPIGateway.Utilities.SerializeToBinary(data);
            if (bytes.Length > MAX_OFFLOADED_BYTES)
                return false;
            entry.File = SnapshotFiles.Write(_owner, bytes);
            entry.FileBytes = bytes.Length;
            entry.Blocks = null;
            entry.Removed = null;
            return true;
        }

        /// <summary>Blocks the last snapshot's edit is about to paint, beside those it rebuilds.</summary>
        public void RecordColors(List<IMySlimBlock> blocks)
        {
            if (_entries.Count > 0)
                _entries[_entries.Count - 1].Colors = CaptureColors(blocks);
        }

        public void RecordCreated(IMyEntity entity)
        {
            if (_entries.Count > 0 && entity != null)
                _entries[_entries.Count - 1].Created.Add(entity.EntityId);
        }

        /// <summary>An entity the last snapshot's edit removed, as it was (its own ids): undo makes it again.</summary>
        public void RecordRemoved(MyObjectBuilder_EntityBase builder)
        {
            if (_entries.Count > 0 && builder != null)
                _entries[_entries.Count - 1].Removed.Add(builder);
        }

        public void RecordMoved(IMyEntity entity, MatrixD previous)
        {
            if (_entries.Count > 0 && entity != null)
                _entries[_entries.Count - 1].Moved.Add(new KeyValuePair<long, MatrixD>(entity.EntityId, previous));
        }

        public void RecordConverted(IMyCubeGrid grid, bool wasStatic)
        {
            if (_entries.Count > 0)
                _entries[_entries.Count - 1].Converted.Add(new KeyValuePair<long, bool>(grid.EntityId, wasStatic));
        }

        /// <summary>The motion the last snapshot's edit is about to make: undo plays it backwards.</summary>
        public void RecordMotion(LoopMotion motion)
        {
            if (_entries.Count > 0)
                _entries[_entries.Count - 1].Motion = motion;
        }

        /// <summary>A piston the last snapshot's edit is about to move: undo moves it back.</summary>
        public void RecordPiston(PistonDrive.State state)
        {
            if (_entries.Count > 0)
                _entries[_entries.Count - 1].Pistons.Add(state);
        }

        /// <summary>Two parts the last snapshot's edit joined (see <see cref="LinkEdit"/>): undo parts them first.</summary>
        public void RecordLinked(IMyCubeBlock first, IMyCubeBlock second)
        {
            if (_entries.Count > 0 && first != null && second != null)
                _entries[_entries.Count - 1].Linked.Add(new KeyValuePair<long, long>(first.EntityId, second.EntityId));
        }

        /// <summary>The last snapshot's edit left heads on more than one base: undo and redo keep the others.</summary>
        public void RecordKeepsBases()
        {
            if (_entries.Count > 0)
                _entries[_entries.Count - 1].KeepsBases = true;
        }

        /// <summary>Two joined parts the last snapshot's edit parted: undo joins them again, once the grids are back.</summary>
        public void RecordUnlinked(IMyCubeBlock first, IMyCubeBlock second)
        {
            if (_entries.Count > 0 && first != null && second != null)
                _entries[_entries.Count - 1].Unlinked.Add(new KeyValuePair<long, long>(first.EntityId, second.EntityId));
        }

        public IEnumerable<JobStep> Undo(JobContext context)
        {
            return Apply(context, _entries, _redo, "undo", "Undid ");
        }

        public IEnumerable<JobStep> Redo(JobContext context)
        {
            return Apply(context, _redo, _entries, "redo", "Redid ");
        }

        // Takes the newest entry of from, saves the state it is about to replace as an entry of to (the same regions
        // and entities), and puts the entry's state back.
        IEnumerable<JobStep> Apply(JobContext context, List<Entry> from, List<Entry> to, string verb, string done)
        {
            if (from.Count == 0)
            {
                context.Outcome = JobOutcome.Nothing("Nothing to " + verb);
                yield break;
            }

            var entry = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            if (entry.File != null)
            {
                byte[] bytes = SnapshotFiles.Take(entry.File);
                entry.File = null;
                entry.FileBytes = 0;
                if (bytes == null)
                {
                    context.Outcome = JobOutcome.Failed("Cannot " + verb + " " + entry.Label +
                                                        ": its snapshot was lost");
                    yield break;
                }

                yield return JobStep.InBackground(() => Unpack(entry, bytes));
            }

            var inverse = new Entry
            {
                GridId = entry.GridId, Label = entry.Label, Time = DateTime.UtcNow, Regions = entry.Regions,
                Blocks = new List<Saved>()
            };
            if (entry.Colors != null && entry.Regions.Length == 0)
            {
                foreach (var step in Repaint(context, entry, inverse, to, verb, done))
                    yield return step;
                yield break;
            }

            if (entry.Regions.Length == 0)
            {
                SaveEntities(entry, inverse);
                Push(to, inverse);
                foreach (var step in Unlink(entry))
                    yield return step;
                if (entry.Motion != null)
                    foreach (var step in entry.Motion.Drive(!entry.MotionForward))
                        yield return step;
                foreach (var step in PistonDrive.Restore(entry.Pistons))
                    yield return step;
                foreach (var step in RestoreEntities(entry))
                    yield return step;
                if (entry.Linked.Count > 0 || entry.Unlinked.Count > 0 || entry.Motion != null)
                    foreach (var step in Settle(entry))
                        yield return step;
                foreach (var step in Relink(entry))
                    yield return step;
                context.Outcome = JobOutcome.Done(done + entry.Label);
                yield break;
            }

            IMyEntity entity;
            var grid = MyAPIGateway.Entities.TryGetEntityById(entry.GridId, out entity) ? entity as IMyCubeGrid : null;
            if (grid == null || grid.MarkedForClose)
            {
                context.Outcome = JobOutcome.Failed("Cannot " + verb + " " + entry.Label + ": its grid is gone");
                yield break;
            }

            var blocks = new List<IMySlimBlock>();
            GridBlocks.GetIntersecting(grid, entry.Regions, blocks);
            foreach (var block in blocks)
                inverse.Blocks.Add(new Saved { Builder = GridBlocks.Capture(block), Min = block.Min, Max = block.Max });
            if (entry.Colors != null)
                inverse.Colors = CurrentColors(grid, entry.Colors);
            SaveEntities(entry, inverse);
            Push(to, inverse);

            foreach (var step in Unlink(entry))
                yield return step;
            foreach (var step in RestoreEntities(entry))
                yield return step;
            foreach (var step in Relink(entry))
                yield return step;
            yield return JobStep.Next;
            foreach (var step in Restore(grid, entry))
                yield return step;
            if (entry.Colors != null)
                foreach (var step in PaintBack(grid, entry.Colors))
                    yield return step;
            context.Outcome = JobOutcome.Done(done + entry.Label);
        }

        IEnumerable<JobStep> Repaint(JobContext context, Entry entry, Entry inverse, List<Entry> to, string verb,
            string done)
        {
            IMyEntity entity;
            var grid = MyAPIGateway.Entities.TryGetEntityById(entry.GridId, out entity) ? entity as IMyCubeGrid : null;
            if (grid == null || grid.MarkedForClose)
            {
                context.Outcome = JobOutcome.Failed("Cannot " + verb + " " + entry.Label + ": its grid is gone");
                yield break;
            }

            inverse.Colors = CurrentColors(grid, entry.Colors);
            Push(to, inverse);

            foreach (var step in PaintBack(grid, entry.Colors))
                yield return step;
            context.Outcome = JobOutcome.Done(done + entry.Label);
        }

        static List<Painted> CurrentColors(IMyCubeGrid grid, List<Painted> painted)
        {
            var blocks = new List<IMySlimBlock>(painted.Count);
            foreach (var one in painted)
            {
                IMySlimBlock block = grid.GetCubeBlock(one.Min);
                if (block != null)
                    blocks.Add(block);
            }
            return CaptureColors(blocks);
        }

        static IEnumerable<JobStep> PaintBack(IMyCubeGrid grid, List<Painted> colors)
        {
            for (int i = 0; i < colors.Count; i++)
            {
                if (grid.Closed)
                    break;
                grid.ColorBlocks(colors[i].Min, colors[i].Min, colors[i].Color);
                if (i % PAINT_BATCH == PAINT_BATCH - 1)
                    yield return JobStep.Next;
            }
        }

        static List<Painted> CaptureColors(List<IMySlimBlock> blocks)
        {
            var colors = new List<Painted>(blocks.Count);
            foreach (var block in blocks)
                colors.Add(new Painted { Min = block.Min, Color = block.ColorMaskHSV });
            return colors;
        }

        void Push(List<Entry> list, Entry entry)
        {
            list.Add(entry);
            if (list.Count > CAPACITY)
            {
                if (list == _entries)
                    Drop(0);
                else
                    list.RemoveAt(0);
            }
        }

        // What putting the entry's entities back undoes: the entities it closes (saved whole, with their ids), the
        // ones it makes again and where the moved ones are now.
        static void SaveEntities(Entry entry, Entry inverse)
        {
            IMyEntity entity;
            foreach (long id in entry.Created)
                if (MyAPIGateway.Entities.TryGetEntityById(id, out entity) && !entity.MarkedForClose)
                    inverse.Removed.Add(entity.GetObjectBuilder(true));
            foreach (var builder in entry.Removed)
                if (!MyAPIGateway.Entities.EntityExists(builder.EntityId))
                    inverse.Created.Add(builder.EntityId);
            foreach (var moved in entry.Moved)
                if (MyAPIGateway.Entities.TryGetEntityById(moved.Key, out entity) && !entity.MarkedForClose)
                    inverse.Moved.Add(new KeyValuePair<long, MatrixD>(moved.Key, entity.WorldMatrix));
            foreach (var converted in entry.Converted)
            {
                var grid = MyAPIGateway.Entities.TryGetEntityById(converted.Key, out entity) ? entity as IMyCubeGrid : null;
                if (grid != null && !grid.MarkedForClose)
                    inverse.Converted.Add(new KeyValuePair<long, bool>(converted.Key, grid.IsStatic));
            }
            inverse.KeepsBases = entry.KeepsBases;
            inverse.Motion = entry.Motion;
            inverse.MotionForward = !entry.MotionForward;
            foreach (var state in entry.Pistons)
            {
                var piston = MyAPIGateway.Entities.TryGetEntityById(state.PistonId, out entity)
                    ? entity as IMyPistonBase
                    : null;
                if (piston != null && !piston.MarkedForClose)
                    inverse.Pistons.Add(PistonDrive.Capture(piston));
            }
            inverse.Linked.AddRange(entry.Unlinked);
            inverse.Unlinked.AddRange(entry.Linked);
        }

        // Waits for the game to part them, at its next update: grids moved while a link still holds are flung away.
        static IEnumerable<JobStep> Unlink(Entry entry)
        {
            IMyCubeBlock first, second;
            foreach (var pair in entry.Linked)
                if (TryGetParts(pair, out first, out second))
                    LinkEdit.Part(first, second);
            int start = MyAPIGateway.Session.GameplayFrameCounter;
            while (AnyLinked(entry) &&
                   MyAPIGateway.Session.GameplayFrameCounter - start < LinkEdit.MAX_PART_FRAMES)
                yield return JobStep.Next;
        }

        static bool AnyLinked(Entry entry)
        {
            IMyCubeBlock first, second;
            foreach (var pair in entry.Linked)
                if (TryGetParts(pair, out first, out second) && LinkEdit.AreLinked(first, second))
                    return true;
            return false;
        }

        // Holds the moved grids for a few frames: their other joints catch up without pulling them along.
        static IEnumerable<JobStep> Settle(Entry entry)
        {
            int start = MyAPIGateway.Session.GameplayFrameCounter, last = start;
            while (last - start < SETTLE_FRAMES)
            {
                yield return JobStep.Next;
                if (MyAPIGateway.Session.GameplayFrameCounter == last)
                    continue;
                last = MyAPIGateway.Session.GameplayFrameCounter;
                PutBack(entry);
            }
        }

        static IEnumerable<JobStep> Relink(Entry entry)
        {
            IMyCubeBlock first, second;
            foreach (var pair in entry.Unlinked)
                if (TryGetParts(pair, out first, out second))
                    foreach (var step in LinkEdit.Join(first, second, entry.KeepsBases))
                        yield return step;
        }

        static bool TryGetParts(KeyValuePair<long, long> pair, out IMyCubeBlock first, out IMyCubeBlock second)
        {
            IMyEntity entity;
            first = MyAPIGateway.Entities.TryGetEntityById(pair.Key, out entity) ? entity as IMyCubeBlock : null;
            second = MyAPIGateway.Entities.TryGetEntityById(pair.Value, out entity) ? entity as IMyCubeBlock : null;
            return first != null && second != null && !first.MarkedForClose && !second.MarkedForClose;
        }

        static void Unpack(Entry entry, byte[] bytes)
        {
            var data = MyAPIGateway.Utilities.SerializeFromBinary<OffloadedSnapshot>(bytes);
            entry.Blocks = new List<Saved>(data.Blocks.Count);
            for (int i = 0; i < data.Blocks.Count; i++)
                entry.Blocks.Add(new Saved { Builder = data.Blocks[i], Min = data.Mins[i], Max = data.Maxs[i] });
            entry.Removed = data.Removed;
        }

        // Clears the regions and puts the saved blocks back. The plain removal PlacementEdit.Remove falls back to is
        // tested for disconnected parts after the frame, so no frame may end with a hole the undo is about to fill: a
        // batch of saved blocks goes in the same step that clears their cells, and the blocks with nothing to put
        // back go last. Adding never splits a grid, so the adds spread.
        static IEnumerable<JobStep> Restore(IMyCubeGrid grid, Entry entry)
        {
            var current = new List<IMySlimBlock>();
            GridBlocks.GetIntersecting(grid, entry.Regions, current);
            var clearing = new HashSet<IMySlimBlock>(current);
            var pending = new List<Saved>();
            foreach (var saved in entry.Blocks)
            {
                if (GridBlocks.IsFree(grid, saved.Min, saved.Max, null))
                {
                    Add(grid, saved);
                    yield return JobStep.Next;
                }
                else
                    pending.Add(saved);
            }

            var batch = new List<IMySlimBlock>();
            for (int start = 0; start < pending.Count; start += PlacementEdit.REMOVE_BATCH)
            {
                if (grid.Closed)
                    yield break;
                int end = Math.Min(pending.Count, start + PlacementEdit.REMOVE_BATCH);
                batch.Clear();
                for (int i = start; i < end; i++)
                    CollectCells(grid, pending[i].Min, pending[i].Max, clearing, batch);
                PlacementEdit.Remove(grid, batch, 0, batch.Count);
                for (int i = start; i < end; i++)
                    if (!grid.Closed)
                        Add(grid, pending[i]);
                yield return JobStep.Next;
            }

            var leftover = new List<IMySlimBlock>(clearing);
            for (int i = 0; i < leftover.Count; i += PlacementEdit.REMOVE_BATCH)
            {
                PlacementEdit.Remove(grid, leftover, i, PlacementEdit.REMOVE_BATCH);
                yield return JobStep.Next;
            }
        }

        static void CollectCells(IMyCubeGrid grid, Vector3I min, Vector3I max, HashSet<IMySlimBlock> clearing,
                                 List<IMySlimBlock> batch)
        {
            for (int x = min.X; x <= max.X; x++)
            for (int y = min.Y; y <= max.Y; y++)
            for (int z = min.Z; z <= max.Z; z++)
            {
                IMySlimBlock block = grid.GetCubeBlock(new Vector3I(x, y, z));
                if (block != null && clearing.Remove(block))
                    batch.Add(block);
            }
        }

        // Closed entities leave only at the end of a frame. A saved grid can share ids with one just closed: Move Pivot
        // moves the blocks themselves, ids and all, into the grid it creates. Making it again waits for them to go.
        static IEnumerable<JobStep> RestoreEntities(Entry entry)
        {
            IMyEntity entity;
            bool closed = false;
            foreach (long id in entry.Created)
                if (MyAPIGateway.Entities.TryGetEntityById(id, out entity) && !entity.MarkedForClose)
                {
                    entity.Close();
                    closed = true;
                }
            if (closed)
                for (int frame = 0; frame < MAX_CLOSE_FRAMES && AnyTaken(entry.Removed); frame++)
                    yield return JobStep.Next;
            foreach (var builder in entry.Removed)
            {
                if (IsTaken(builder))
                {
                    LogHelper.Log(MyLogSeverity.Warning, "BuildersToolkit: " + entry.Label +
                                                         " could not bring back entity " + builder.EntityId +
                                                         ": its ids are still in use");
                    continue;
                }
                MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(builder);
            }
            PutBack(entry);
            foreach (var converted in entry.Converted)
            {
                var grid = MyAPIGateway.Entities.TryGetEntityById(converted.Key, out entity) ? entity as IMyCubeGrid : null;
                if (grid != null && !grid.MarkedForClose)
                    StaticRestore.Convert(grid, converted.Value);
            }
        }

        static void PutBack(Entry entry)
        {
            IMyEntity entity;
            foreach (var moved in entry.Moved)
            {
                if (!MyAPIGateway.Entities.TryGetEntityById(moved.Key, out entity) || entity.MarkedForClose)
                    continue;
                entity.WorldMatrix = moved.Value;
                if (entity.Physics != null)
                {
                    entity.Physics.LinearVelocity = Vector3.Zero;
                    entity.Physics.AngularVelocity = Vector3.Zero;
                }
            }
        }

        static bool AnyTaken(List<MyObjectBuilder_EntityBase> builders)
        {
            foreach (var builder in builders)
                if (IsTaken(builder))
                    return true;
            return false;
        }

        // The entity's own id, or for a grid one of its blocks'.
        static bool IsTaken(MyObjectBuilder_EntityBase builder)
        {
            if (MyAPIGateway.Entities.EntityExists(builder.EntityId))
                return true;
            var grid = builder as MyObjectBuilder_CubeGrid;
            if (grid == null)
                return false;
            foreach (var block in grid.CubeBlocks)
                if (block.EntityId != 0 && MyAPIGateway.Entities.EntityExists(block.EntityId))
                    return true;
            return false;
        }

        static void Add(IMyCubeGrid grid, Saved saved)
        {
            if (GridSync.AddBlock(grid, saved.Builder) == null)
                LogHelper.Log(MyLogSeverity.Warning,"BuildersToolkit: undo could not restore a " +
                                                    saved.Builder.SubtypeName + " at " + saved.Min);
        }
    }
}
