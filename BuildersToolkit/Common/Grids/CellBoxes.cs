using System.Collections.Generic;
using VRageMath;

namespace BuildersToolkit.Common.Grids
{
    /// <summary>Joins boxes of cells that do not overlap (min and max inclusive) into fewer, larger ones.</summary>
    public static class CellBoxes
    {
        public static List<BoundingBoxI> Merge(IList<BoundingBoxI> boxes)
        {
            var merged = new List<BoundingBoxI>(boxes);
            for (int axis = 0; axis < 3; axis++)
                merged = MergeAlong(merged, axis);
            return merged;
        }

        public static List<BoundingBoxI> Merge(IList<Vector3I> cells)
        {
            var boxes = new List<BoundingBoxI>(cells.Count);
            foreach (Vector3I cell in cells)
                boxes.Add(new BoundingBoxI(cell, cell));
            return Merge(boxes);
        }

        public static long Volume(IList<BoundingBoxI> boxes)
        {
            long cells = 0;
            foreach (BoundingBoxI box in boxes)
                cells += Volume(box);
            return cells;
        }

        public static long Volume(BoundingBoxI box)
        {
            Vector3I size = box.Max - box.Min + Vector3I.One;
            return (long)size.X * size.Y * size.Z;
        }

        public static BoundingBoxI Bounds(IList<BoundingBoxI> boxes)
        {
            Vector3I min = boxes[0].Min, max = boxes[0].Max;
            foreach (BoundingBoxI box in boxes)
            {
                min = Vector3I.Min(min, box.Min);
                max = Vector3I.Max(max, box.Max);
            }
            return new BoundingBoxI(min, max);
        }

        // Boxes alike across the axis, end to end along it, become one.
        static List<BoundingBoxI> MergeAlong(List<BoundingBoxI> boxes, int axis)
        {
            int u = (axis + 1) % 3, v = (axis + 2) % 3;
            boxes.Sort((a, b) =>
            {
                int order = a.Min[u].CompareTo(b.Min[u]);
                if (order == 0) order = a.Max[u].CompareTo(b.Max[u]);
                if (order == 0) order = a.Min[v].CompareTo(b.Min[v]);
                if (order == 0) order = a.Max[v].CompareTo(b.Max[v]);
                return order != 0 ? order : a.Min[axis].CompareTo(b.Min[axis]);
            });
            var merged = new List<BoundingBoxI>(boxes.Count);
            foreach (BoundingBoxI box in boxes)
            {
                if (merged.Count > 0)
                {
                    BoundingBoxI last = merged[merged.Count - 1];
                    if (last.Min[u] == box.Min[u] && last.Max[u] == box.Max[u] && last.Min[v] == box.Min[v] &&
                        last.Max[v] == box.Max[v] && last.Max[axis] + 1 == box.Min[axis])
                    {
                        merged[merged.Count - 1] = new BoundingBoxI(last.Min, box.Max);
                        continue;
                    }
                }
                merged.Add(box);
            }
            return merged;
        }
    }

    /// <summary>A set of cells as one bit each over the box around them: made once, asked often.</summary>
    public sealed class CellMask
    {
        readonly Vector3I _min;
        readonly Vector3I _size;
        readonly ulong[] _bits;

        public CellMask(BoundingBoxI bounds)
        {
            _min = bounds.Min;
            _size = bounds.Max - bounds.Min + Vector3I.One;
            _bits = new ulong[(CellBoxes.Volume(bounds) + 63) / 64];
        }

        public CellMask(IList<BoundingBoxI> boxes) : this(CellBoxes.Bounds(boxes))
        {
            foreach (BoundingBoxI box in boxes)
                for (int x = box.Min.X; x <= box.Max.X; x++)
                for (int y = box.Min.Y; y <= box.Max.Y; y++)
                for (int z = box.Min.Z; z <= box.Max.Z; z++)
                    Add(new Vector3I(x, y, z));
        }

        public bool Contains(Vector3I cell)
        {
            long index = Index(cell);
            return index >= 0 && (_bits[index >> 6] & (1UL << (int)(index & 63))) != 0;
        }

        /// <summary>Adds a cell of the mask's box; false when it was there already, or lies outside.</summary>
        public bool Add(Vector3I cell)
        {
            long index = Index(cell);
            if (index < 0)
                return false;
            ulong bit = 1UL << (int)(index & 63);
            if ((_bits[index >> 6] & bit) != 0)
                return false;
            _bits[index >> 6] |= bit;
            return true;
        }

        public bool Intersects(Vector3I min, Vector3I max)
        {
            for (int x = min.X; x <= max.X; x++)
            for (int y = min.Y; y <= max.Y; y++)
            for (int z = min.Z; z <= max.Z; z++)
                if (Contains(new Vector3I(x, y, z)))
                    return true;
            return false;
        }

        long Index(Vector3I cell)
        {
            int x = cell.X - _min.X, y = cell.Y - _min.Y, z = cell.Z - _min.Z;
            if (x < 0 || y < 0 || z < 0 || x >= _size.X || y >= _size.Y || z >= _size.Z)
                return -1;
            return x + (long)_size.X * (y + (long)_size.Y * z);
        }
    }
}
