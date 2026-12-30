using System.Collections.Generic;
using BuildersToolkit.Common.Grids;
using VRageMath;

namespace BuildersToolkit.Common.Editing
{
    /// <summary>Which of a selection's cells a Fill takes, as Axiom's; up is the grid's own.</summary>
    public enum FillMode
    {
        All,
        /// <summary>Those with a neighbour outside the selection.</summary>
        Outline,
        /// <summary>Those with a neighbour outside it sideways.</summary>
        Walls,
        Top,
        Bottom
    }

    /// <summary>
    /// The cells the editor's operations work on, from a selection's boxes and what the grid holds. Touches no grid, so
    /// a worker thread may run it.
    /// </summary>
    public static class RegionCells
    {
        /// <summary>The widest gap Fill Gaps closes, in cells.</summary>
        public const int MAX_GAP = 10;

        /// <summary>The thickest wall Hollow leaves, in cells.</summary>
        public const int MAX_WALL = 20;

        const int NONE = -1;

        /// <param name="regions">Boxes that do not overlap.</param>
        public static List<Vector3I> Fill(IList<BoundingBoxI> regions, FillMode mode)
        {
            var cells = new List<Vector3I>();
            CellMask mask = mode == FillMode.All ? null : new CellMask(regions);
            foreach (BoundingBoxI box in regions)
                for (int x = box.Min.X; x <= box.Max.X; x++)
                for (int y = box.Min.Y; y <= box.Max.Y; y++)
                for (int z = box.Min.Z; z <= box.Max.Z; z++)
                {
                    var cell = new Vector3I(x, y, z);
                    if (mode == FillMode.All || IsEdge(mask, cell, mode))
                        cells.Add(cell);
                }
            return cells;
        }

        static bool IsEdge(CellMask mask, Vector3I cell, FillMode mode)
        {
            bool sideways = mode == FillMode.Outline || mode == FillMode.Walls;
            if (sideways && (!mask.Contains(cell + Vector3I.UnitX) || !mask.Contains(cell - Vector3I.UnitX) ||
                             !mask.Contains(cell + Vector3I.UnitZ) || !mask.Contains(cell - Vector3I.UnitZ)))
                return true;
            if ((mode == FillMode.Outline || mode == FillMode.Top) && !mask.Contains(cell + Vector3I.UnitY))
                return true;
            return (mode == FillMode.Outline || mode == FillMode.Bottom) && !mask.Contains(cell - Vector3I.UnitY);
        }

        /// <summary>The boxes and their images in each mirror, none overlapping another.</summary>
        public static List<BoundingBoxI> Union(IList<BoundingBoxI> regions, IList<CellTransform> mirrors)
        {
            var union = new List<BoundingBoxI>(regions);
            if (mirrors.Count == 0)
                return union;
            var images = new List<BoundingBoxI>();
            foreach (CellTransform mirror in mirrors)
                foreach (BoundingBoxI box in regions)
                    images.Add(mirror.Transform(box.Min, box.Max));
            var all = new List<BoundingBoxI>(regions);
            all.AddRange(images);
            var mask = new CellMask(CellBoxes.Bounds(all));
            foreach (BoundingBoxI box in regions)
                Add(mask, box, null);
            var left = new List<Vector3I>();
            foreach (BoundingBoxI box in images)
            {
                if (!mask.Intersects(box.Min, box.Max))
                {
                    Add(mask, box, null);
                    union.Add(box);
                }
                else
                    Add(mask, box, left);
            }
            union.AddRange(CellBoxes.Merge(left));
            return union;
        }

        static void Add(CellMask mask, BoundingBoxI box, List<Vector3I> added)
        {
            for (int x = box.Min.X; x <= box.Max.X; x++)
            for (int y = box.Min.Y; y <= box.Max.Y; y++)
            for (int z = box.Min.Z; z <= box.Max.Z; z++)
            {
                var cell = new Vector3I(x, y, z);
                if (mask.Add(cell) && added != null)
                    added.Add(cell);
            }
        }

        /// <summary>
        /// The selection's empty cells that nothing outside the grid can reach: neither through empty cells nor through
        /// the open sides of blocks.
        /// </summary>
        /// <param name="grid">Every block of the grid, with at least one empty cell around them.</param>
        public static List<Vector3I> Unreachable(GridCells grid, IList<BoundingBoxI> regions)
        {
            var reached = new bool[grid.Count];
            var open = new Queue<int>();
            BoundingBoxI box = grid.Box;
            open.Enqueue(grid.Index(box.Min));
            reached[grid.Index(box.Min)] = true;
            while (open.Count > 0)
            {
                Vector3I cell = grid.Cell(open.Dequeue());
                for (int i = 0; i < 6; i++)
                {
                    Vector3I next = cell + Base6Directions.IntDirections[i];
                    if (!grid.Contains(next) || grid.IsSealed(cell, i) || grid.IsSealed(next, i ^ 1))
                        continue;
                    int index = grid.Index(next);
                    if (reached[index])
                        continue;
                    reached[index] = true;
                    open.Enqueue(index);
                }
            }

            var cells = new List<Vector3I>();
            foreach (Vector3I cell in Fill(regions, FillMode.All))
                if (grid.Contains(cell) && !grid.IsTaken(cell) && !reached[grid.Index(cell)])
                    cells.Add(cell);
            return cells;
        }

        /// <summary>
        /// The selection's empty cells in gaps at most <paramref name="width"/> cells wide: those that no empty cube one
        /// cell wider fits over. Holes, slits and trenches go; the corner between a floor and a wall stays.
        /// </summary>
        /// <param name="grid">The selection's bounds and <paramref name="width"/> + 1 cells around them.</param>
        public static List<Vector3I> Gaps(GridCells grid, IList<BoundingBoxI> regions, int width)
        {
            int side = width + 1;
            Vector3I size = grid.Size;
            var taken = new Sums(size);
            for (int z = 0; z < size.Z; z++)
            for (int y = 0; y < size.Y; y++)
            for (int x = 0; x < size.X; x++)
                taken.Append(x, y, z, grid.IsTaken(grid.Box.Min + new Vector3I(x, y, z)));

            // By each cube's lowest cell.
            var empty = new Sums(size);
            for (int z = 0; z < size.Z; z++)
            for (int y = 0; y < size.Y; y++)
            for (int x = 0; x < size.X; x++)
                empty.Append(x, y, z, x + side <= size.X && y + side <= size.Y && z + side <= size.Z &&
                                      taken.Count(x, y, z, x + side - 1, y + side - 1, z + side - 1) == 0);

            var cells = new List<Vector3I>();
            foreach (Vector3I cell in Fill(regions, FillMode.All))
            {
                if (!grid.Contains(cell) || grid.IsTaken(cell))
                    continue;
                Vector3I at = cell - grid.Box.Min;
                Vector3I low = Vector3I.Max(Vector3I.Zero, at - new Vector3I(width));
                if (empty.Count(low.X, low.Y, low.Z, at.X, at.Y, at.Z) == 0)
                    cells.Add(cell);
            }
            return cells;
        }

        // Counts of marked cells in any box, from running sums.
        sealed class Sums
        {
            readonly int _row;
            readonly int _layer;
            readonly int[] _sums;

            public Sums(Vector3I size)
            {
                _row = size.X + 1;
                _layer = _row * (size.Y + 1);
                _sums = new int[_layer * (size.Z + 1)];
            }

            // In order of x, then y, then z.
            public void Append(int x, int y, int z, bool marked)
            {
                int i = x + 1 + _row * (y + 1) + _layer * (z + 1);
                _sums[i] = (marked ? 1 : 0) + _sums[i - 1] + _sums[i - _row] + _sums[i - _layer] -
                    _sums[i - 1 - _row] - _sums[i - 1 - _layer] - _sums[i - _row - _layer] + _sums[i - 1 - _row - _layer];
            }

            public int Count(int x0, int y0, int z0, int x1, int y1, int z1)
            {
                x1++;
                y1++;
                z1++;
                return At(x1, y1, z1) - At(x0, y1, z1) - At(x1, y0, z1) - At(x1, y1, z0) + At(x0, y0, z1) +
                    At(x0, y1, z0) + At(x1, y0, z0) - At(x0, y0, z0);
            }

            int At(int x, int y, int z)
            {
                return _sums[x + _row * y + _layer * z];
            }
        }

        /// <summary>
        /// For each empty cell of the selection, the nearest of <paramref name="sources"/> (cells of the grid's box),
        /// counted in steps between neighbours. Empty when there are no sources.
        /// </summary>
        public static List<KeyValuePair<Vector3I, Vector3I>> Nearest(GridCells grid, IList<BoundingBoxI> regions,
            IList<Vector3I> sources)
        {
            var source = new int[grid.Count];
            for (int i = 0; i < source.Length; i++)
                source[i] = NONE;
            var open = new Queue<int>();
            for (int i = 0; i < sources.Count; i++)
            {
                if (!grid.Contains(sources[i]))
                    continue;
                int index = grid.Index(sources[i]);
                source[index] = i;
                open.Enqueue(index);
            }
            while (open.Count > 0)
            {
                int index = open.Dequeue();
                Vector3I cell = grid.Cell(index);
                for (int i = 0; i < 6; i++)
                {
                    Vector3I next = cell + Base6Directions.IntDirections[i];
                    if (!grid.Contains(next) || source[grid.Index(next)] != NONE)
                        continue;
                    source[grid.Index(next)] = source[index];
                    open.Enqueue(grid.Index(next));
                }
            }

            var nearest = new List<KeyValuePair<Vector3I, Vector3I>>();
            foreach (Vector3I cell in Fill(regions, FillMode.All))
                if (grid.Contains(cell) && !grid.IsTaken(cell) && source[grid.Index(cell)] != NONE)
                    nearest.Add(new KeyValuePair<Vector3I, Vector3I>(cell, sources[source[grid.Index(cell)]]));
            return nearest;
        }

        /// <summary>
        /// How deep each taken cell lies: 1 beside an empty cell or a slope's open side, 1 more for each block in from
        /// there. 0 for empty cells and those deeper than <paramref name="limit"/>.
        /// </summary>
        /// <param name="armorOnly">Only armor closes a side: cells beside a window or a machine are 1 deep too.</param>
        /// <param name="grid">The cells asked about and <paramref name="limit"/> + 1 cells around them.</param>
        public static byte[] Depths(GridCells grid, int limit, bool armorOnly)
        {
            var depths = new byte[grid.Count];
            var open = new Queue<int>();
            for (int index = 0; index < depths.Length; index++)
            {
                Vector3I cell = grid.Cell(index);
                if (!grid.IsTaken(cell) || !IsExposed(grid, cell, armorOnly))
                    continue;
                depths[index] = 1;
                open.Enqueue(index);
            }
            while (open.Count > 0)
            {
                int index = open.Dequeue();
                if (depths[index] >= limit)
                    continue;
                Vector3I cell = grid.Cell(index);
                for (int i = 0; i < 6; i++)
                {
                    Vector3I next = cell + Base6Directions.IntDirections[i];
                    if (!grid.IsTaken(next) || depths[grid.Index(next)] != 0)
                        continue;
                    depths[grid.Index(next)] = (byte)(depths[index] + 1);
                    open.Enqueue(grid.Index(next));
                }
            }
            return depths;
        }

        /// <summary>
        /// Which of the cells about to be removed must stay so that no part of the grid comes loose: the shortest way
        /// from each part to the others. Parts that were loose already stay so.
        /// </summary>
        /// <param name="grid">Every block of the grid.</param>
        /// <param name="removed">By the cell's index in <paramref name="grid"/>.</param>
        public static HashSet<Vector3I> Struts(GridCells grid, bool[] removed)
        {
            var part = new int[grid.Count];
            int parts = 0, largest = 0, largestSize = 0;
            var open = new Queue<int>();
            for (int start = 0; start < part.Length; start++)
            {
                if (part[start] != 0 || removed[start] || !grid.IsTaken(grid.Cell(start)))
                    continue;
                part[start] = ++parts;
                open.Enqueue(start);
                int size = 0;
                while (open.Count > 0)
                {
                    int index = open.Dequeue();
                    size++;
                    Vector3I cell = grid.Cell(index);
                    for (int i = 0; i < 6; i++)
                    {
                        Vector3I next = cell + Base6Directions.IntDirections[i];
                        if (!grid.IsTaken(next))
                            continue;
                        int at = grid.Index(next);
                        if (removed[at] || part[at] != 0)
                            continue;
                        part[at] = parts;
                        open.Enqueue(at);
                    }
                }
                if (size > largestSize)
                {
                    largestSize = size;
                    largest = parts;
                }
            }

            var struts = new HashSet<Vector3I>(Vector3I.Comparer);
            if (parts < 2)
                return struts;

            // Outwards from the largest part, a layer of removed cells at a time; a part reached joins it whole.
            var cellsOf = new List<int>[parts + 1];
            for (int index = 0; index < part.Length; index++)
            {
                if (part[index] == 0)
                    continue;
                if (cellsOf[part[index]] == null)
                    cellsOf[part[index]] = new List<int>();
                cellsOf[part[index]].Add(index);
            }
            var from = new int[grid.Count];
            for (int i = 0; i < from.Length; i++)
                from[i] = NONE;
            var joined = new bool[parts + 1];
            joined[largest] = true;
            foreach (int index in cellsOf[largest])
            {
                from[index] = index;
                open.Enqueue(index);
            }
            while (open.Count > 0)
            {
                int index = open.Dequeue();
                Vector3I cell = grid.Cell(index);
                for (int i = 0; i < 6; i++)
                {
                    Vector3I next = cell + Base6Directions.IntDirections[i];
                    if (!grid.IsTaken(next))
                        continue;
                    int at = grid.Index(next);
                    if (from[at] != NONE)
                        continue;
                    if (part[at] == 0)
                    {
                        from[at] = index;
                        open.Enqueue(at);
                        continue;
                    }
                    if (joined[part[at]])
                        continue;
                    joined[part[at]] = true;
                    for (int back = index; part[back] == 0; back = from[back])
                        struts.Add(grid.Cell(back));
                    foreach (int member in cellsOf[part[at]])
                    {
                        from[member] = member;
                        open.Enqueue(member);
                    }
                }
            }
            return struts;
        }

        static bool IsExposed(GridCells grid, Vector3I cell, bool armorOnly)
        {
            for (int i = 0; i < 6; i++)
            {
                Vector3I next = cell + Base6Directions.IntDirections[i];
                if (!grid.IsTaken(next) || (grid.IsArmor(next) ? !grid.IsSealed(next, i ^ 1) : armorOnly))
                    return true;
            }
            return false;
        }
    }
}
