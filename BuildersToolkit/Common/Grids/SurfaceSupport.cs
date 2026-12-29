using System.Collections.Generic;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using VRage.Game;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Common.Grids
{
    /// <summary>
    /// Whether new blocks that only exist attached to others (the definition's <c>IsStandAlone</c> is false: symbols,
    /// signs, lights, cameras, panels) would hold on to the grid: by their mount points, directly or through others of
    /// their kind, to a block that can stand alone. The game deletes those that do not the next time it tests the grid
    /// for disconnected parts.
    /// </summary>
    public sealed class SurfaceSupport
    {
        sealed class Part
        {
            public MyCubeBlockDefinition Definition;
            public MyCubeBlockDefinition.MountPoint[] MountPoints;
            public MyBlockOrientation Orientation;
            public Vector3I Position, Min, Max;
            public bool Supported;
            public int Visit;
        }

        readonly List<Part> _attached = new List<Part>();
        readonly Dictionary<Vector3I, Part> _cells = new Dictionary<Vector3I, Part>(Vector3I.Comparer);
        readonly Dictionary<IMySlimBlock, Part> _existing = new Dictionary<IMySlimBlock, Part>();
        readonly List<Part> _visited = new List<Part>();
        IMyCubeGrid _grid;
        ICollection<IMySlimBlock> _removed;
        int _visit;

        /// <summary>How many of the new blocks need something to hold on to.</summary>
        public int Count => _attached.Count;

        /// <summary>Takes the blocks to build; touches no grid, so a worker thread may call it.</summary>
        public void Add(List<MyObjectBuilder_CubeBlock> builders)
        {
            bool any = false;
            MyCubeBlockDefinition definition;
            foreach (var builder in builders)
                if (MyDefinitionManager.Static.TryGetCubeBlockDefinition(builder.GetId(), out definition) &&
                    !definition.IsStandAlone)
                {
                    any = true;
                    break;
                }
            if (!any)
                return;
            foreach (var builder in builders)
                if (MyDefinitionManager.Static.TryGetCubeBlockDefinition(builder.GetId(), out definition))
                    Add(definition, builder.Min,
                        new MyBlockOrientation(builder.BlockOrientation.Forward, builder.BlockOrientation.Up),
                        builder.BuildPercent);
        }

        public void Add(MyCubeBlockDefinition definition, Vector3I min, MyBlockOrientation orientation,
            float buildRatio = 1f)
        {
            Matrix matrix;
            orientation.GetMatrix(out matrix);
            Vector3I near = Vector3I.Round(Vector3.TransformNormal((Vector3)(-definition.Center), matrix));
            Vector3I far = Vector3I.Round(Vector3.TransformNormal(
                (Vector3)(definition.Size - Vector3I.One - definition.Center), matrix));
            var part = new Part
            {
                Definition = definition,
                MountPoints = definition.GetBuildProgressModelMountPoints(buildRatio),
                Orientation = orientation,
                Min = min,
                Max = BlockFootprint.Max(min, orientation, definition),
                Position = min - Vector3I.Min(near, far)
            };
            for (int x = part.Min.X; x <= part.Max.X; x++)
            for (int y = part.Min.Y; y <= part.Max.Y; y++)
            for (int z = part.Min.Z; z <= part.Max.Z; z++)
                _cells[new Vector3I(x, y, z)] = part;
            if (!definition.IsStandAlone)
                _attached.Add(part);
        }

        /// <param name="removed">Blocks the edit removes, which hold nothing; may be null.</param>
        public void Begin(IMyCubeGrid grid, ICollection<IMySlimBlock> removed)
        {
            _grid = grid;
            _removed = removed;
        }

        /// <summary>Whether the new block <paramref name="index"/> of <see cref="Count"/> would hold.</summary>
        public bool IsSupported(int index, out Vector3I min)
        {
            Part start = _attached[index];
            min = start.Min;
            if (start.Supported)
                return true;
            _visit++;
            _visited.Clear();
            start.Visit = _visit;
            _visited.Add(start);
            bool supported = false;
            for (int i = 0; i < _visited.Count && !supported; i++)
                supported = Reaches(_visited[i]);
            if (supported)
                foreach (Part part in _visited)
                    part.Supported = true;
            return supported;
        }

        // Adds the attached blocks the part holds on to to the visited ones; true once one of them is known to hold.
        bool Reaches(Part part)
        {
            foreach (Vector3I normal in Base6Directions.IntDirections)
            {
                Vector3I min = part.Min, max = part.Max;
                if (normal.X + normal.Y + normal.Z > 0)
                    min = (Vector3I.One - normal) * min + normal * max;
                else
                    max = (Vector3I.One + normal) * max - normal * min;
                for (int x = min.X; x <= max.X; x++)
                for (int y = min.Y; y <= max.Y; y++)
                for (int z = min.Z; z <= max.Z; z++)
                {
                    Part other = Find(new Vector3I(x, y, z) + normal);
                    if (other == null || other.Visit == _visit || !Connects(part, normal, other))
                        continue;
                    if (other.Supported || other.Definition.IsStandAlone)
                        return true;
                    other.Visit = _visit;
                    _visited.Add(other);
                }
            }
            return false;
        }

        Part Find(Vector3I cell)
        {
            Part part;
            if (_cells.TryGetValue(cell, out part))
                return part;
            IMySlimBlock block = _grid.GetCubeBlock(cell);
            if (block == null || _removed != null && _removed.Contains(block))
                return null;
            if (_existing.TryGetValue(block, out part))
                return part;
            var definition = (MyCubeBlockDefinition)block.BlockDefinition;
            part = new Part
            {
                Definition = definition,
                MountPoints = definition.GetBuildProgressModelMountPoints(block.BuildLevelRatio),
                Orientation = block.Orientation,
                Min = block.Min,
                Max = block.Max,
                Position = block.Position
            };
            _existing[block] = part;
            return part;
        }

        // As the game finds a block's neighbours (MySlimBlock.AddNeighbour), which its disconnection test follows.
        static bool Connects(Part a, Vector3I normal, Part b)
        {
            return MyCubeGrid.CheckMountPointsForSide(a.Definition, a.MountPoints, ref a.Orientation, ref a.Position,
                ref normal, b.Definition, b.MountPoints, ref b.Orientation, ref b.Position);
        }

        public static string Reason(int count)
        {
            return count + (count == 1 ? " block needs" : " blocks need") + " a surface to attach to, but none was found";
        }
    }
}
