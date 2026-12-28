using System.Collections.Generic;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Server.Jobs;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using VRage;
using VRage.Game;
using SpaceEngineers.Game.ModAPI;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.ObjectBuilders;
using VRageMath;
using IMyAttachableTopBlock = Sandbox.ModAPI.IMyAttachableTopBlock;
using IMyMechanicalConnectionBlock = Sandbox.ModAPI.IMyMechanicalConnectionBlock;
using IMyShipConnector = Sandbox.ModAPI.IMyShipConnector;

namespace BuildersToolkit.Server.Editing
{
    /// <summary>
    /// The editor's whole-grid edits: Move turns and shifts a grid and the grids joined to it, Move Pivot puts a grid's
    /// origin on another cell without moving a block in the world, Convert makes it a station or a ship.
    /// </summary>
    public static class GridMoveEdits
    {
        const string MOVE_LABEL = "Move";
        const string PIVOT_LABEL = "Move Pivot";
        const string STATIC_LABEL = "Convert to Static";
        const string SHIP_LABEL = "Convert to Ship";

        // Forced: neither the world's EnableConvertToStation nor the vanilla terrain test (ShouldBeStatic) refuses it;
        // the editor asks before making a ship of a grid in the terrain.
        public static IEnumerable<JobStep> Convert(JobContext context, IMyCubeGrid grid, bool toStatic)
        {
            if (grid.IsStatic == toStatic)
            {
                context.Outcome = JobOutcome.Nothing(toStatic ? "The grid is already static" : "The grid is already a ship");
                yield break;
            }
            MatrixD world = grid.WorldMatrix;
            StaticRestore.Convert(grid, toStatic);
            if (grid.IsStatic != toStatic)
            {
                context.Outcome = JobOutcome.Failed("The grid could not be converted");
                yield break;
            }
            context.History.SnapshotEntities(grid, toStatic ? STATIC_LABEL : SHIP_LABEL);
            context.History.RecordConverted(grid, !toStatic);
            // A ship may fall or fly off: undo makes it a station where it was.
            if (!toStatic)
                context.History.RecordMoved(grid, world);
            context.Outcome = JobOutcome.Done(toStatic ? "Converted to static" : "Converted to ship");
        }

        /// <param name="rotation">The grid's turn about its origin, in its own frame (<see cref="MoveTransform"/>).</param>
        public static IEnumerable<JobStep> Move(JobContext context, IMyCubeGrid grid, MatrixD rotation,
            Vector3D offset, bool connected, bool magnetic, bool mechanical, bool checkCollision)
        {
            var moving = new List<IMyCubeGrid>();
            GridLinks.Collect(grid, connected, magnetic, mechanical, moving);
            var set = new HashSet<IMyCubeGrid>(moving);
            MatrixD transform = MoveTransform.Of(grid.WorldMatrix, rotation, offset);
            if (checkCollision)
            {
                string hit = FindCollision(moving, set, transform);
                if (hit != null)
                {
                    context.Outcome = JobOutcome.Failed("Not moved: it would hit " + hit);
                    yield break;
                }
            }

            int released = Release(moving, set);
            context.History.SnapshotEntities(grid, MOVE_LABEL);
            foreach (IMyCubeGrid member in moving)
                context.History.RecordMoved(member, member.WorldMatrix);
            Transform(moving, transform);
            string message = moving.Count > 1 ? "Moved " + moving.Count + " grids" : "Moved";
            if (released > 0)
                message += ", " + released + (released == 1 ? " link" : " links") + " let go";
            context.Outcome = JobOutcome.Done(message);
        }

        // Every link from the moving grids to one left behind opens: a lock or a mechanical part still holding would
        // pull the grids back together, or tear them apart.
        static int Release(List<IMyCubeGrid> moving, HashSet<IMyCubeGrid> set)
        {
            int released = 0;
            foreach (IMyCubeGrid member in moving)
            foreach (IMyCubeBlock block in GridLinks.FatBlocks(member))
            {
                IMyEntity lockedTo = GridLinks.LockedTo(block);
                if (lockedTo != null && !set.Contains(lockedTo as IMyCubeGrid))
                {
                    var connector = block as IMyShipConnector;
                    if (connector != null)
                        connector.Disconnect();
                    else
                        ((IMyLandingGear)block).Unlock();
                    released++;
                    continue;
                }

                var mechanical = block as IMyMechanicalConnectionBlock;
                if (mechanical != null && mechanical.IsAttached && mechanical.Top != null &&
                    !set.Contains(mechanical.Top.CubeGrid))
                {
                    mechanical.Detach();
                    released++;
                    continue;
                }

                var top = block as IMyAttachableTopBlock;
                if (top != null && top.Base != null && !set.Contains(top.Base.CubeGrid))
                {
                    top.Base.Detach();
                    released++;
                }
            }
            return released;
        }

        // A block of a moving grid, moved, on a block of a grid staying put, or a ship's inside the terrain (stations may
        // stand in it). Each pair of grids is tested from the finer grid's cells, so small blocks are not missed
        // between large cells' centres.
        static string FindCollision(List<IMyCubeGrid> moving, HashSet<IMyCubeGrid> set, MatrixD transform)
        {
            MatrixD inverse = MatrixD.Invert(transform);
            foreach (IMyCubeGrid member in moving)
            {
                BoundingBoxD box = ((BoundingBoxD)member.LocalAABB).TransformFast(member.WorldMatrix * transform);
                foreach (IMyEntity entity in MyAPIGateway.Entities.GetTopMostEntitiesInBox(ref box))
                {
                    var other = entity as IMyCubeGrid;
                    if (other != null && !set.Contains(other) && other.Physics != null && !other.MarkedForClose)
                    {
                        bool fromOther = other.GridSize < member.GridSize ||
                                         other.GridSize == member.GridSize &&
                                         ((MyCubeGrid)other).BlocksCount < ((MyCubeGrid)member).BlocksCount;
                        bool overlaps = fromOther
                            ? Overlaps(other, inverse, member)
                            : Overlaps(member, transform, other);
                        if (overlaps)
                            return other.CustomName ?? other.DisplayName;
                        continue;
                    }

                    var voxel = entity as MyVoxelBase;
                    if (voxel != null && !member.IsStatic && GridTerrain.IsInside(member, transform, voxel))
                        return "the terrain";
                }
            }
            return null;
        }

        static readonly List<IMySlimBlock> Blocks = new List<IMySlimBlock>();

        // Whether a cell of from, put through the world transform, lands on a block of onto.
        static bool Overlaps(IMyCubeGrid from, MatrixD transform, IMyCubeGrid onto)
        {
            BoundingBoxD reach = onto.WorldAABB;
            Blocks.Clear();
            from.GetBlocks(Blocks);
            try
            {
                foreach (IMySlimBlock block in Blocks)
                for (int x = block.Min.X; x <= block.Max.X; x++)
                for (int y = block.Min.Y; y <= block.Max.Y; y++)
                for (int z = block.Min.Z; z <= block.Max.Z; z++)
                {
                    Vector3D world = Vector3D.Transform(from.GridIntegerToWorld(new Vector3I(x, y, z)), transform);
                    if (reach.Contains(world) != ContainmentType.Disjoint &&
                        onto.GetCubeBlock(onto.WorldToGridInteger(world)) != null)
                        return true;
                }
                return false;
            }
            finally
            {
                Blocks.Clear();
            }
        }

        /// <summary>
        /// A grid's blocks cannot be moved in place, so the grid is merged into a new one whose origin is on
        /// <paramref name="cell"/> with <paramref name="axes"/>, in one frame: MyCubeGrid.MergeGridInternal moves the blocks themselves (they keep
        /// their entity ids, groups and mechanical links) and defers releasing the old render, so nothing flickers.
        /// The new grid needs a block to exist: a temporary one, outside the merged blocks, removed right after.
        /// The grid's entity id changes: the old grid is saved whole for undo, which closes the new one and brings the
        /// old one back with its own ids, so the grid's earlier edits can still be undone.
        /// </summary>
        /// <param name="axes">The new grid's axes, as directions of the old grid.</param>
        public static IEnumerable<JobStep> MovePivot(JobContext context, IMyCubeGrid grid, Vector3I cell, GridRotation axes)
        {
            if (cell == Vector3I.Zero && axes.IsIdentity)
            {
                context.Outcome = JobOutcome.Nothing("The pivot is already there");
                yield break;
            }

            var saved = grid.GetObjectBuilder(true) as MyObjectBuilder_CubeGrid;
            if (saved == null)
            {
                context.Outcome = JobOutcome.Failed("The grid could not be saved for undo");
                yield break;
            }

            var source = (MyCubeGrid)grid;
            // An old cell c is the new cell n with c - cell = n.X axes.X + n.Y axes.Y + n.Z axes.Z; the axes are
            // orthonormal, so n is their dot products. The temporary block sits past the old grid's +X side.
            Vector3I tempCell = NewCell(new Vector3I(grid.Max.X + 2, 0, 0), cell, axes);
            Vector3I offset = NewCell(Vector3I.Zero, cell, axes);
            MatrixD world = grid.WorldMatrix;
            MatrixD matrix = MatrixD.CreateWorld(grid.GridIntegerToWorld(cell),
                Vector3D.TransformNormal(-(Vector3D)axes.Z, world), Vector3D.TransformNormal((Vector3D)axes.Y, world));
            var builder = new MyObjectBuilder_CubeGrid
            {
                GridSizeEnum = grid.GridSizeEnum,
                IsStatic = grid.IsStatic,
                DisplayName = grid.CustomName ?? grid.DisplayName,
                PersistentFlags = MyPersistentEntityFlags2.Enabled | MyPersistentEntityFlags2.InScene,
                PositionAndOrientation = new MyPositionAndOrientation(matrix)
            };
            builder.CubeBlocks.Add(new MyObjectBuilder_CubeBlock
            {
                SubtypeName = grid.GridSizeEnum == MyCubeSize.Large ? "LargeBlockArmorBlock" : "SmallBlockArmorBlock",
                Min = tempCell
            });

            var target = MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(builder) as IMyCubeGrid;
            if (target == null)
            {
                context.Outcome = JobOutcome.Failed("The new grid could not be created");
                yield break;
            }
            // The builder's name alone gives way to a generated one (Grid_S_Large_...).
            target.CustomName = builder.DisplayName;

            Vector3 linear = grid.Physics != null ? grid.Physics.LinearVelocity : Vector3.Zero;
            Vector3 angular = grid.Physics != null ? grid.Physics.AngularVelocity : Vector3.Zero;
            var merging = (MyCubeGrid)target;
            // checkMergeOrder false: the game would otherwise keep the grid with more blocks, the old one.
            MyCubeGrid merged = merging.CanMergeCubes(source, offset)
                ? merging.MergeGrid_MergeBlock(source, offset, false)
                : null;
            if (merged == null || !grid.MarkedForClose)
            {
                target.Close();
                context.Outcome = JobOutcome.Failed("The grid could not be rebuilt around the new pivot");
                yield break;
            }

            IMySlimBlock temp = target.GetCubeBlock(tempCell);
            if (temp != null)
                target.RemoveBlock(temp, true);
            if (target.Physics != null && !target.IsStatic)
            {
                target.Physics.LinearVelocity = linear;
                target.Physics.AngularVelocity = angular;
            }
            context.History.SnapshotEntities(target, PIVOT_LABEL);
            context.History.RecordRemoved(saved);
            context.History.RecordCreated(target);
            yield return JobStep.InBackground(context.History.OffloadOld);
            context.Outcome = JobOutcome.Done("Pivot moved");
        }

        static Vector3I NewCell(Vector3I old, Vector3I pivot, GridRotation axes)
        {
            Vector3I d = old - pivot;
            return new Vector3I(GridRotation.Dot(d, axes.X), GridRotation.Dot(d, axes.Y), GridRotation.Dot(d, axes.Z));
        }

        /// <summary>
        /// Puts every grid of <paramref name="group"/> through <paramref name="transform"/>, a world transform, and
        /// stops them.
        /// </summary>
        public static void Transform(List<IMyCubeGrid> group, MatrixD transform)
        {
            foreach (IMyCubeGrid member in group)
            {
                MatrixD world = member.WorldMatrix * transform;
                member.WorldMatrix = world;
                if (member.Physics == null)
                    continue;
                member.Physics.LinearVelocity = Vector3.Zero;
                member.Physics.AngularVelocity = Vector3.Zero;
            }
        }

        /// <summary>Whether a grid of the group is held in place: a station, or joined to one.</summary>
        public static bool IsAnchored(List<IMyCubeGrid> group)
        {
            foreach (IMyCubeGrid member in group)
                if (member.IsStatic)
                    return true;
            return false;
        }
    }
}
