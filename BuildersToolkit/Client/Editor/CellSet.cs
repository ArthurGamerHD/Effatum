using System.Collections.Generic;
using VRageMath;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>How a confirmed box joins the cells already selected, as Axiom's selection modes.</summary>
    enum SelectionMode
    {
        Replace,
        Add,
        Subtract,
        Intersect
    }

    /// <summary>A set of grid cells, kept as boxes that do not overlap (min and max inclusive).</summary>
    sealed class CellSet
    {
        readonly List<BoundingBoxI> _boxes = new List<BoundingBoxI>();
        readonly List<BoundingBoxI> _scratch = new List<BoundingBoxI>();

        public IList<BoundingBoxI> Boxes => _boxes;

        public bool IsEmpty => _boxes.Count == 0;

        public long CellCount
        {
            get
            {
                long count = 0;
                foreach (BoundingBoxI box in _boxes)
                    count += Volume(box);
                return count;
            }
        }

        public void Clear()
        {
            _boxes.Clear();
        }

        public void CopyFrom(CellSet other)
        {
            _boxes.Clear();
            _boxes.AddRange(other._boxes);
        }

        public void Apply(SelectionMode mode, BoundingBoxI box)
        {
            switch (mode)
            {
                case SelectionMode.Replace:
                    _boxes.Clear();
                    _boxes.Add(box);
                    break;
                case SelectionMode.Add:
                    // Only the parts of the box not selected yet, so the boxes stay apart.
                    _scratch.Clear();
                    _scratch.Add(box);
                    foreach (BoundingBoxI existing in _boxes)
                        SubtractAll(_scratch, existing);
                    _boxes.AddRange(_scratch);
                    _scratch.Clear();
                    break;
                case SelectionMode.Subtract:
                    SubtractAll(_boxes, box);
                    break;
                case SelectionMode.Intersect:
                    for (int i = _boxes.Count - 1; i >= 0; i--)
                    {
                        BoundingBoxI common;
                        if (Intersection(_boxes[i], box, out common))
                            _boxes[i] = common;
                        else
                            _boxes.RemoveAt(i);
                    }
                    break;
            }
        }

        /// <summary>Adds a box known to share no cell with the set's.</summary>
        public void AddDisjoint(BoundingBoxI box)
        {
            _boxes.Add(box);
        }

        /// <summary>Joins every cell of <paramref name="region"/> to the set by <paramref name="mode"/>.</summary>
        public void Apply(SelectionMode mode, CellSet region)
        {
            switch (mode)
            {
                case SelectionMode.Replace:
                    CopyFrom(region);
                    break;
                case SelectionMode.Add:
                case SelectionMode.Subtract:
                    foreach (BoundingBoxI box in region._boxes)
                        Apply(mode, box);
                    break;
                case SelectionMode.Intersect:
                    // Both sets' boxes are apart, so their pairwise overlaps are too.
                    _scratch.Clear();
                    foreach (BoundingBoxI box in _boxes)
                    foreach (BoundingBoxI other in region._boxes)
                    {
                        BoundingBoxI common;
                        if (Intersection(box, other, out common))
                            _scratch.Add(common);
                    }
                    _boxes.Clear();
                    _boxes.AddRange(_scratch);
                    _scratch.Clear();
                    break;
            }
        }

        static void SubtractAll(List<BoundingBoxI> boxes, BoundingBoxI cut)
        {
            int count = boxes.Count;
            for (int i = 0; i < count; i++)
            {
                BoundingBoxI box = boxes[i];
                BoundingBoxI common;
                if (!Intersection(box, cut, out common))
                    continue;
                // The box less the cut: the slabs beside the cut along X, then Y, then Z, each trimmed off the rest.
                Vector3I min = box.Min;
                Vector3I max = box.Max;
                for (int axis = 0; axis < 3; axis++)
                {
                    if (min[axis] < common.Min[axis])
                    {
                        Vector3I sliceMax = max;
                        sliceMax[axis] = common.Min[axis] - 1;
                        boxes.Add(new BoundingBoxI(min, sliceMax));
                        min[axis] = common.Min[axis];
                    }
                    if (max[axis] > common.Max[axis])
                    {
                        Vector3I sliceMin = min;
                        sliceMin[axis] = common.Max[axis] + 1;
                        boxes.Add(new BoundingBoxI(sliceMin, max));
                        max[axis] = common.Max[axis];
                    }
                }
                boxes.RemoveAt(i);
                i--;
                count--;
            }
        }

        static bool Intersection(BoundingBoxI a, BoundingBoxI b, out BoundingBoxI common)
        {
            Vector3I min = Vector3I.Max(a.Min, b.Min);
            Vector3I max = Vector3I.Min(a.Max, b.Max);
            common = new BoundingBoxI(min, max);
            return min.X <= max.X && min.Y <= max.Y && min.Z <= max.Z;
        }

        static long Volume(BoundingBoxI box)
        {
            Vector3I size = box.Max - box.Min + Vector3I.One;
            return (long)size.X * size.Y * size.Z;
        }
    }
}
