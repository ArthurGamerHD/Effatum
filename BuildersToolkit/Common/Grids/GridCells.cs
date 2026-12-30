using VRageMath;

namespace BuildersToolkit.Common.Grids
{
    /// <summary>
    /// What fills each cell of a box of a grid, taken at once so a worker thread can go through it. Directions are
    /// indexes of <see cref="Base6Directions.IntDirections"/>, where <c>direction ^ 1</c> is the opposite one.
    /// </summary>
    public sealed class GridCells
    {
        /// <summary>The most cells one box may take: a byte each.</summary>
        public const long MAX_CELLS = 8 * 1024 * 1024;

        public const int ALL_SIDES = 0x3F;
        const int TAKEN = 0x40;
        const int ARMOR = 0x80;

        public readonly BoundingBoxI Box;
        public readonly Vector3I Size;
        readonly byte[] _cells;

        public GridCells(BoundingBoxI box)
        {
            Box = box;
            Size = box.Max - box.Min + Vector3I.One;
            _cells = new byte[CellBoxes.Volume(box)];
        }

        public int Count => _cells.Length;

        /// <param name="sealedSides">A bit per direction the block closes airtight in this cell.</param>
        public void Set(Vector3I cell, bool armor, int sealedSides)
        {
            if (Contains(cell))
                _cells[Index(cell)] = (byte)(TAKEN | (armor ? ARMOR : 0) | (sealedSides & ALL_SIDES));
        }

        public bool Contains(Vector3I cell)
        {
            return cell.X >= Box.Min.X && cell.Y >= Box.Min.Y && cell.Z >= Box.Min.Z && cell.X <= Box.Max.X &&
                   cell.Y <= Box.Max.Y && cell.Z <= Box.Max.Z;
        }

        public int Index(Vector3I cell)
        {
            return cell.X - Box.Min.X + Size.X * (cell.Y - Box.Min.Y + Size.Y * (cell.Z - Box.Min.Z));
        }

        public Vector3I Cell(int index)
        {
            int x = index % Size.X;
            index /= Size.X;
            return Box.Min + new Vector3I(x, index % Size.Y, index / Size.Y);
        }

        /// <summary>A cell outside the box counts as empty.</summary>
        public bool IsTaken(Vector3I cell)
        {
            return Contains(cell) && (_cells[Index(cell)] & TAKEN) != 0;
        }

        public bool IsArmor(Vector3I cell)
        {
            return Contains(cell) && (_cells[Index(cell)] & ARMOR) != 0;
        }

        public bool IsSealed(Vector3I cell, int direction)
        {
            return Contains(cell) && (_cells[Index(cell)] & (1 << direction)) != 0;
        }
    }
}
