using System.Collections.Generic;
using Sandbox.ModAPI;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.ObjectBuilders;
using BuildersToolkit.Common.Grids;
using VRageMath;

namespace BuildersToolkit.Server.Editing
{
    /// <summary>
    /// The entities a placement takes along with its blocks (Copy Entities): grids lying entirely inside the
    /// selection with every grid mechanically joined to them (rotors, pistons, hinges, wheels), floating objects,
    /// inventory bags and NPCs. Grids joined to the selection's own grid count when every grid on their side of the
    /// joint is inside and the joining block is one of the copied blocks: their copies are joined to the copied
    /// block. Mirrored copies take no entities (an entity cannot be mirrored).
    /// </summary>
    public sealed class SelectionEntities
    {
        sealed class GridGroup
        {
            public readonly List<IMyCubeGrid> Grids = new List<IMyCubeGrid>();

            // Blocks of the selection's grid joining this group to it (a base whose top is in the group, or a top whose
            // base is): empty for a free group.
            public readonly List<IMySlimBlock> Links = new List<IMySlimBlock>();
        }

        const double TOLERANCE = 0.05;

        readonly IMyCubeGrid _grid;
        readonly List<GridGroup> _groups = new List<GridGroup>();
        readonly List<IMyEntity> _objects = new List<IMyEntity>();
        readonly HashSet<IMySlimBlock> _links = new HashSet<IMySlimBlock>();

        SelectionEntities(IMyCubeGrid grid)
        {
            _grid = grid;
        }

        public bool IsEmpty => _groups.Count == 0 && _objects.Count == 0;

        /// <summary>
        /// Whether <paramref name="block"/> joins a taken grid to the selection's grid: its copies must keep their
        /// entity id until <see cref="Copy"/> remaps it with the grids, so the joint is made again.
        /// </summary>
        public bool IsLink(IMySlimBlock block)
        {
            return _links.Contains(block);
        }

        public static SelectionEntities Find(IMyCubeGrid grid, BoundingBoxI cells)
        {
            var found = new SelectionEntities(grid);
            double size = grid.GridSize;
            var box = new BoundingBoxD((new Vector3D(cells.Min) - 0.5) * size - TOLERANCE,
                (new Vector3D(cells.Max) + 0.5) * size + TOLERANCE);
            BoundingBoxD world = new MyOrientedBoundingBoxD(box, grid.WorldMatrix).GetAABB();
            MatrixD toLocal = grid.WorldMatrixNormalizedInv;

            var visited = new HashSet<IMyCubeGrid> { grid };
            found.FindJoined(cells, box, toLocal, visited);

            var group = new List<IMyCubeGrid>();
            foreach (var entity in MyAPIGateway.Entities.GetTopMostEntitiesInBox(ref world))
            {
                if (entity == null || entity.MarkedForClose || entity.Closed)
                    continue;
                var other = entity as IMyCubeGrid;
                if (other != null)
                {
                    if (visited.Contains(other) || !IsRealGrid(other))
                        continue;
                    group.Clear();
                    other.GetGridGroup(GridLinkTypeEnum.Mechanical).GetGrids(group);
                    var taken = new GridGroup();
                    bool inside = true;
                    foreach (var member in group)
                    {
                        visited.Add(member);
                        inside &= IsRealGrid(member) && IsInside(member, box, toLocal);
                        taken.Grids.Add(member);
                    }
                    if (inside)
                        found._groups.Add(taken);
                    continue;
                }

                var character = entity as IMyCharacter;
                bool takes = entity is IMyFloatingObject || entity is IMyInventoryBag ||
                             character != null && !character.IsPlayer;
                if (takes && IsInside(entity, box, toLocal))
                    found._objects.Add(entity);
            }
            return found;
        }

        // The grids joined to the selection's grid: each side of it (the joined grids reachable without crossing the
        // selection's grid) is taken when all its grids are inside and every joint to the selection's grid is a block
        // lying inside the selection.
        void FindJoined(BoundingBoxI cells, BoundingBoxD box, MatrixD toLocal, HashSet<IMyCubeGrid> visited)
        {
            var group = new List<IMyCubeGrid>();
            _grid.GetGridGroup(GridLinkTypeEnum.Mechanical).GetGrids(group);
            if (group.Count < 2)
                return;

            var joints = new List<IMyMechanicalConnectionBlock>();
            var blocks = new List<IMySlimBlock>();
            foreach (var member in group)
            {
                blocks.Clear();
                member.GetBlocks(blocks, b => b.FatBlock is IMyMechanicalConnectionBlock);
                foreach (var block in blocks)
                {
                    var joint = (IMyMechanicalConnectionBlock)block.FatBlock;
                    if (joint.TopGrid != null && joint.Top != null)
                        joints.Add(joint);
                }
            }

            foreach (var start in group)
            {
                if (visited.Contains(start))
                    continue;
                var side = new GridGroup();
                var queue = new List<IMyCubeGrid> { start };
                visited.Add(start);
                for (int i = 0; i < queue.Count; i++)
                {
                    var current = queue[i];
                    side.Grids.Add(current);
                    foreach (var joint in joints)
                    {
                        IMyCubeGrid other = null;
                        if (joint.CubeGrid == current)
                            other = joint.TopGrid;
                        else if (joint.TopGrid == current)
                            other = joint.CubeGrid;
                        if (other == null || other == _grid || visited.Contains(other))
                            continue;
                        visited.Add(other);
                        queue.Add(other);
                    }
                }

                bool taken = true;
                foreach (var member in side.Grids)
                    taken &= IsRealGrid(member) && IsInside(member, box, toLocal);
                foreach (var joint in joints)
                {
                    IMySlimBlock link = null;
                    if (joint.CubeGrid == _grid && side.Grids.Contains(joint.TopGrid))
                        link = joint.SlimBlock;
                    else if (joint.TopGrid == _grid && side.Grids.Contains(joint.CubeGrid))
                        link = joint.Top.SlimBlock;
                    if (link == null)
                        continue;
                    if (!Contains(cells, link))
                        taken = false;
                    else
                        side.Links.Add(link);
                }
                if (!taken)
                    continue;
                _groups.Add(side);
                foreach (var link in side.Links)
                    _links.Add(link);
            }
        }

        /// <summary>
        /// Places a copy of every entity moved by <paramref name="placement"/>, recording them for undo.
        /// <paramref name="linkBuilders"/> are this copy's builders of the <see cref="IsLink"/> blocks, still holding
        /// their entity ids: they are remapped with the grids they join, so add them to the grid after this.
        /// </summary>
        public void Copy(CellTransform placement, Dictionary<IMySlimBlock, MyObjectBuilder_CubeBlock> linkBuilders,
            UndoHistory history)
        {
            if (placement.Rotation.Determinant < 0)
                return;
            MatrixD move = Move(placement);
            foreach (var group in _groups)
                CopyGroup(group, move, linkBuilders, history);
            foreach (var entity in _objects)
                CopyObject(entity, move, history);
        }

        /// <summary>
        /// Moves the entities by <paramref name="placement"/> (Move): free grids, objects and NPCs are moved; grids
        /// joined to moved blocks are copied onto the moved blocks and the originals removed, as their joints are.
        /// </summary>
        public void MoveAll(CellTransform placement, Dictionary<IMySlimBlock, MyObjectBuilder_CubeBlock> linkBuilders,
            UndoHistory history)
        {
            if (placement.Rotation.Determinant < 0)
                return;
            MatrixD move = Move(placement);
            foreach (var group in _groups)
            {
                if (group.Links.Count == 0)
                {
                    foreach (var grid in group.Grids)
                        Teleport(grid, move, history);
                    continue;
                }
                if (!CopyGroup(group, move, linkBuilders, history))
                    continue;
                foreach (var grid in group.Grids)
                {
                    history.RecordRemoved(grid.GetObjectBuilder(false));
                    grid.Close();
                }
            }
            foreach (var entity in _objects)
                Teleport(entity, move, history);
        }

        // False, placing nothing, when a joining block was left out of this copy (blocked): its grids would float free.
        bool CopyGroup(GridGroup group, MatrixD move, Dictionary<IMySlimBlock, MyObjectBuilder_CubeBlock> linkBuilders,
            UndoHistory history)
        {
            foreach (var link in group.Links)
                if (linkBuilders == null || !linkBuilders.ContainsKey(link))
                    return false;
            var builders = new List<MyObjectBuilder_EntityBase>(group.Grids.Count);
            foreach (var grid in group.Grids)
            {
                var builder = grid.GetObjectBuilder(false) as MyObjectBuilder_CubeGrid;
                if (builder == null)
                    return false;
                builder.PositionAndOrientation = new MyPositionAndOrientation(grid.WorldMatrix * move);
                builder.LinearVelocity = Vector3.Zero;
                builder.AngularVelocity = Vector3.Zero;
                builders.Add(builder);
            }
            if (builders.Count == 0)
                return false;

            // The joining blocks' copies are remapped with the grids (one id map for the whole collection), so each
            // base's top id names the copied top: they ride in the first grid's blocks for the remap only.
            var carrier = (MyObjectBuilder_CubeGrid)builders[0];
            int carried = carrier.CubeBlocks.Count;
            foreach (var link in group.Links)
                carrier.CubeBlocks.Add(linkBuilders[link]);
            MyAPIGateway.Entities.RemapObjectBuilderCollection(builders);
            carrier.CubeBlocks.RemoveRange(carried, carrier.CubeBlocks.Count - carried);

            foreach (var builder in builders)
            {
                var created = MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(builder);
                if (created != null)
                    history.RecordCreated(created);
            }
            return true;
        }

        static void CopyObject(IMyEntity entity, MatrixD move, UndoHistory history)
        {
            var builder = entity.GetObjectBuilder(false);
            if (builder == null)
                return;
            builder.PositionAndOrientation = new MyPositionAndOrientation(entity.WorldMatrix * move);
            // The copy of an NPC is a body of its own, belonging to nobody.
            var character = builder as MyObjectBuilder_Character;
            if (character != null)
                character.OwningPlayerIdentityId = null;
            MyAPIGateway.Entities.RemapObjectBuilder(builder);
            var created = MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(builder);
            if (created != null)
                history.RecordCreated(created);
        }

        static void Teleport(IMyEntity entity, MatrixD move, UndoHistory history)
        {
            MatrixD previous = entity.WorldMatrix;
            history.RecordMoved(entity, previous);
            entity.WorldMatrix = previous * move;
            if (entity.Physics != null)
            {
                entity.Physics.LinearVelocity = Vector3.Zero;
                entity.Physics.AngularVelocity = Vector3.Zero;
            }
        }

        // The world-space move of a cell transform of the selection's grid: into grid space, the cell transform
        // (cell c sits at c * size, so it is linear there: the rotation's images as rows), back to world.
        MatrixD Move(CellTransform t)
        {
            var local = MatrixD.Identity;
            local.Right = new Vector3D(t.Rotation.X);
            local.Up = new Vector3D(t.Rotation.Y);
            local.Backward = new Vector3D(t.Rotation.Z);
            local.Translation = new Vector3D(t.Translation) * _grid.GridSize;
            return _grid.WorldMatrixNormalizedInv * local * _grid.WorldMatrix;
        }

        // Preview impostors and projections have no physics: never taken.
        static bool IsRealGrid(IMyCubeGrid grid)
        {
            return grid.Physics != null && !grid.MarkedForClose && !grid.Closed;
        }

        static bool Contains(BoundingBoxI cells, IMySlimBlock block)
        {
            return Vector3I.Min(block.Min, cells.Min) == cells.Min && Vector3I.Max(block.Max, cells.Max) == cells.Max;
        }

        static bool IsInside(IMyEntity entity, BoundingBoxD box, MatrixD toLocal)
        {
            BoundingBoxD local = entity.PositionComp.LocalAABB;
            MatrixD matrix = entity.WorldMatrix * toLocal;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3D((i & 1) == 0 ? local.Min.X : local.Max.X,
                    (i & 2) == 0 ? local.Min.Y : local.Max.Y, (i & 4) == 0 ? local.Min.Z : local.Max.Z);
                if (box.Contains(Vector3D.Transform(corner, matrix)) == ContainmentType.Disjoint)
                    return false;
            }
            return true;
        }
    }
}
