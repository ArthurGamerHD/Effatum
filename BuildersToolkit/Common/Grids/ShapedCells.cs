using System.Collections.Generic;
using BuildersToolkit.Common.Editing;
using VRageMath;

namespace BuildersToolkit.Common.Grids
{
    /// <summary>
    /// The shape in each cell of a box of a grid, for a worker thread to go through: what can be seen of a block, and
    /// what stands in the light's way, down to an eighth of a cell.
    /// </summary>
    public sealed class ShapedCells
    {
        const ushort EMPTY = 0, SOLID = 1, OPEN = 2, FIRST_PIECE = 3;
        const int SIDE = ArmorShapes.FINE;

        public readonly BoundingBoxI Box;
        readonly Vector3I _size;
        readonly ushort[] _cells;
        readonly List<ArmorPiece> _pieces = new List<ArmorPiece>();
        readonly Dictionary<ArmorPiece, ushort> _indexes = new Dictionary<ArmorPiece, ushort>();

        /// <param name="box">Of <see cref="GridCells.MAX_CELLS"/> at most.</param>
        public ShapedCells(BoundingBoxI box)
        {
            Box = box;
            _size = box.Max - box.Min + Vector3I.One;
            _cells = new ushort[CellBoxes.Volume(box)];
        }

        public void Set(Vector3I cell, ArmorPiece piece)
        {
            ushort index;
            if (!_indexes.TryGetValue(piece, out index))
            {
                _indexes[piece] = index = (ushort)(FIRST_PIECE + _pieces.Count);
                _pieces.Add(piece);
            }
            Put(cell, index);
        }

        /// <param name="seeThrough">It blocks light, but the blocks behind it can be seen past it.</param>
        public void SetWhole(Vector3I cell, bool seeThrough)
        {
            Put(cell, seeThrough ? OPEN : SOLID);
        }

        void Put(Vector3I cell, ushort value)
        {
            if (Contains(cell))
                _cells[Index(cell)] = value;
        }

        ushort At(Vector3I cell)
        {
            return Contains(cell) ? _cells[Index(cell)] : EMPTY;
        }

        public bool Contains(Vector3I cell)
        {
            return cell.X >= Box.Min.X && cell.Y >= Box.Min.Y && cell.Z >= Box.Min.Z && cell.X <= Box.Max.X &&
                   cell.Y <= Box.Max.Y && cell.Z <= Box.Max.Z;
        }

        int Index(Vector3I cell)
        {
            return cell.X - Box.Min.X + _size.X * (cell.Y - Box.Min.Y + _size.Y * (cell.Z - Box.Min.Z));
        }

        /// <summary>The armor shape in a cell; null for an empty cell or a block that fills it whole.</summary>
        public ArmorPiece Piece(Vector3I cell)
        {
            ushort value = At(cell);
            return value < FIRST_PIECE ? null : _pieces[value - FIRST_PIECE];
        }

        public bool IsSeeThrough(Vector3I cell)
        {
            return At(cell) == OPEN;
        }

        /// <summary>Which of the 64 samples along a cell's side the neighbour there leaves in sight.</summary>
        /// <param name="direction">An index of <see cref="Base6Directions.IntDirections"/>.</param>
        public ulong OpenSide(Vector3I cell, int direction)
        {
            ushort own = At(cell);
            if (own == EMPTY)
                return 0;
            ushort next = At(cell + Base6Directions.IntDirections[direction]);
            ulong side = own < FIRST_PIECE ? ulong.MaxValue : _pieces[own - FIRST_PIECE].Sides[direction];
            ulong covered = next == EMPTY || next == OPEN ? 0
                : next == SOLID ? ulong.MaxValue : _pieces[next - FIRST_PIECE].Sides[direction ^ 1];
            return side & ~covered;
        }

        /// <param name="point">In cells, a cell's middle being whole.</param>
        public bool IsFilled(Vector3 point)
        {
            Vector3I cell = Vector3I.Floor(point + 0.5f);
            ushort value = At(cell);
            if (value < FIRST_PIECE)
                return value != EMPTY;
            Vector3I sample = Vector3I.Clamp(Vector3I.Floor((point - (Vector3)cell + 0.5f) * SIDE), Vector3I.Zero,
                new Vector3I(SIDE - 1));
            int index = sample.X + SIDE * (sample.Y + SIDE * sample.Z);
            return (_pieces[value - FIRST_PIECE].Fine[index >> 6] & (1UL << (index & 63))) != 0;
        }

        public bool IsEmpty(Vector3I cell)
        {
            return At(cell) == EMPTY;
        }
    }
}
