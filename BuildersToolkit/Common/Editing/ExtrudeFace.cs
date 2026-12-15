using System;
using System.Collections.Generic;
using BuildersToolkit.Common.Grids;
using Sandbox.Definitions;
using VRage.Game;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Common.Editing
{
    /// <summary>
    /// The face Extrude pushes or pulls, found from the aimed cell and side alone: the aimed block's side, if it has a
    /// mount point, and every block joined to it showing that same side: side by side in the same outer layer, joined
    /// by mount points on the sides they share, with nothing in front and mount points on both the face's side and the
    /// opposite one (so each copy, placed in front, joins its original); then the same in every mirror. The client
    /// previews it, the server finds it again for the edit.
    /// </summary>
    public sealed class ExtrudeFace
    {
        /// <summary>The most blocks one face (and each of its mirrors) may take; the nearest to the aim are kept.</summary>
        public const int MAX_BLOCKS = 1024;
        public const int MAX_BLOCKS_DEFAULT = 64;

        public struct Target
        {
            public IMySlimBlock Block;

            // The face's outward normal for this block (mirrored for the mirrors' faces).
            public Vector3I Normal;
        }

        readonly List<Target> _targets = new List<Target>();
        readonly List<BoundingBoxI> _groups = new List<BoundingBoxI>();
        readonly HashSet<IMySlimBlock> _seen = new HashSet<IMySlimBlock>();
        readonly HashSet<Vector3I> _visited = new HashSet<Vector3I>();
        readonly Queue<Vector3I> _queue = new Queue<Vector3I>();

        public List<Target> Targets => _targets;

        /// <summary>One box per face found: its blocks and where their copies go (the undo regions).</summary>
        public List<BoundingBoxI> Groups => _groups;

        public bool Truncated { get; private set; }

        public void Find(IMyCubeGrid grid, Vector3I cell, Vector3I face, List<CellTransform> mirrors, int maxBlocks = MAX_BLOCKS_DEFAULT)
        {
            _targets.Clear();
            _seen.Clear();
            _groups.Clear();
            Truncated = false;
            Flood(grid, cell, face, maxBlocks);
            foreach (var mirror in mirrors)
                Flood(grid, mirror.Transform(cell), mirror.Rotation.Transform(face), maxBlocks);
            _seen.Clear();
        }

        public void Clear()
        {
            _targets.Clear();
            _groups.Clear();
            Truncated = false;
        }

        public static Vector3I Offset(Target target)
        {
            int thickness = Math.Abs(GridRotation.Dot(target.Block.Max - target.Block.Min, target.Normal)) + 1;
            return target.Normal * thickness;
        }

        public static MyObjectBuilder_CubeBlock Extruded(Target target)
        {
            var builder = GridBlocks.Capture(target.Block);
            builder.Min = target.Block.Min + Offset(target);
            return builder;
        }

        void Flood(IMyCubeGrid grid, Vector3I start, Vector3I n, int maxBlocks = MAX_BLOCKS_DEFAULT)
        {
            IMySlimBlock first = grid.GetCubeBlock(start);
            if (first == null || n == Vector3I.Zero || !Extrudable(first, n))
                return;
            int layer = Outer(first, n);
            Vector3I u, v;
            PlaneAxes(n, out u, out v);

            int before = _targets.Count;
            _visited.Clear();
            _queue.Clear();
            _queue.Enqueue(start);
            _visited.Add(start);
            while (_queue.Count > 0)
            {
                Vector3I cell = _queue.Dequeue();
                IMySlimBlock block = grid.GetCubeBlock(cell);
                if (block == null || Outer(block, n) != layer || GridRotation.Dot(cell, n) != layer ||
                    grid.GetCubeBlock(cell + n) != null || !Extrudable(block, n))
                    continue;

                if (_seen.Add(block))
                {
                    if (_targets.Count - before >= Math.Min(maxBlocks, MAX_BLOCKS))
                    {
                        Truncated = true;
                        break;
                    }

                    _targets.Add(new Target { Block = block, Normal = n });
                }

                Spread(grid, block, cell, u);
                Spread(grid, block, cell, -u);
                Spread(grid, block, cell, v);
                Spread(grid, block, cell, -v);
            }

            _visited.Clear();
            _queue.Clear();

            if (_targets.Count > before)
            {
                Vector3I min = Vector3I.MaxValue, max = Vector3I.MinValue;
                for (int i = before; i < _targets.Count; i++)
                {
                    Target target = _targets[i];
                    Vector3I offset = Offset(target);
                    min = Vector3I.Min(min, Vector3I.Min(target.Block.Min, target.Block.Min + offset));
                    max = Vector3I.Max(max, Vector3I.Max(target.Block.Max, target.Block.Max + offset));
                }

                _groups.Add(new BoundingBoxI(min, max));
            }
        }

        // Steps to the neighbouring cell: within the same block always, into another block only through mount points
        // on both sides of the face they share.
        void Spread(IMyCubeGrid grid, IMySlimBlock block, Vector3I cell, Vector3I direction)
        {
            Vector3I next = cell + direction;
            if (_visited.Contains(next))
                return;
            IMySlimBlock neighbour = grid.GetCubeBlock(next);
            if (neighbour == null)
                return;
            if (neighbour != block && (!HasMountPoint(block, direction) || !HasMountPoint(neighbour, -direction)))
                return;
            _visited.Add(next);
            _queue.Enqueue(next);
        }

        // A copy goes in front of the block, turned the same way: it joins the block only if the block has mount points
        // both on the face's side and on the opposite one (an LCD, mounted by its back alone, would float off).
        static bool Extrudable(IMySlimBlock block, Vector3I n)
        {
            return HasMountPoint(block, n) && HasMountPoint(block, -n);
        }

        static bool HasMountPoint(IMySlimBlock block, Vector3I gridDirection)
        {
            var definition = block.BlockDefinition as MyCubeBlockDefinition;
            if (definition == null || definition.MountPoints == null)
                return false;
            Base6Directions.Direction local =
                block.Orientation.TransformDirectionInverse(Base6Directions.GetDirection(gridDirection));
            Vector3I normal = Base6Directions.GetIntVector(local);
            foreach (var mountPoint in definition.MountPoints)
                if (mountPoint.Enabled && mountPoint.Normal == normal)
                    return true;
            return false;
        }

        static int Outer(IMySlimBlock block, Vector3I n)
        {
            return Math.Max(GridRotation.Dot(block.Min, n), GridRotation.Dot(block.Max, n));
        }

        static void PlaneAxes(Vector3I n, out Vector3I u, out Vector3I v)
        {
            if (n.X != 0)
            {
                u = Vector3I.UnitY;
                v = Vector3I.UnitZ;
            }
            else if (n.Y != 0)
            {
                u = Vector3I.UnitX;
                v = Vector3I.UnitZ;
            }
            else
            {
                u = Vector3I.UnitX;
                v = Vector3I.UnitY;
            }
        }
    }
}
