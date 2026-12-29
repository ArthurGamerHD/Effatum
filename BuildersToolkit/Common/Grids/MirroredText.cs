using System;
using System.Collections.Generic;
using VRage.Game;
using VRageMath;

namespace BuildersToolkit.Common.Grids
{
    /// <summary>
    /// The texts written in symbol blocks among pasted blocks, for the paste's copies in the symmetry mirrors. The game
    /// has no mirrored letters, so a mirrored text would read backwards: each text is turned over within its own
    /// bounding box first, and the mirror then reads as the original does. A text is symbol blocks turned the same way
    /// in one plane, its characters and lines at most <see cref="MAX_GAP"/> empty cells apart.
    /// </summary>
    public sealed class MirroredText
    {
        // Enough for a space between words with a cell between letters; signs further apart are texts of their own,
        // which keep their places.
        const int MAX_GAP = 3;

        struct Symbol
        {
            public Vector3I Cell;
            public Vector3I Right;
            public Vector3I Up;
            public int Place;
            public int Row;
            public int Depth;
        }

        sealed class Line
        {
            public int Start;
            public int End;
            public int Text;
        }

        readonly List<Symbol> _symbols = new List<Symbol>();
        readonly HashSet<Vector3I> _filled = new HashSet<Vector3I>(Vector3I.Comparer);
        readonly Dictionary<Vector3I, Vector3I> _swapped = new Dictionary<Vector3I, Vector3I>(Vector3I.Comparer);
        readonly Dictionary<Vector3I, List<Vector3I>> _texts =
            new Dictionary<Vector3I, List<Vector3I>>(Vector3I.Comparer);

        MirroredText()
        {
        }

        public static MirroredText Of(List<SourceBlock> blocks)
        {
            var text = new MirroredText();
            foreach (SourceBlock block in blocks)
                text.AddSymbol(block.Builder.GetId(), block.Min, block.Max, block.Orientation);
            if (text._symbols.Count > 1)
            {
                foreach (SourceBlock block in blocks)
                    text.Fill(block.Min, block.Max);
                text.FindTexts();
            }
            return text;
        }

        public static bool IsSymbol(MyDefinitionId id)
        {
            return id.TypeId == typeof(MyObjectBuilder_CubeBlock) &&
                   (id.SubtypeName.StartsWith("LargeSymbol", StringComparison.Ordinal) ||
                    id.SubtypeName.StartsWith("SmallSymbol", StringComparison.Ordinal));
        }

        /// <summary>Where <paramref name="placement"/> puts the block of these cells, a mirrored text's put in order.</summary>
        public BoundingBoxI Place(CellTransform placement, Vector3I min, Vector3I max)
        {
            Vector3I swapped;
            if (_swapped.Count > 0 && placement.Rotation.Determinant < 0 && _swapped.TryGetValue(min, out swapped))
                return placement.Transform(swapped, swapped);
            return placement.Transform(min, max);
        }

        /// <summary>The cells of the text with a character at <paramref name="cell"/>, null when there is none.</summary>
        public List<Vector3I> TextAt(Vector3I cell)
        {
            List<Vector3I> cells;
            return _texts.TryGetValue(cell, out cells) ? cells : null;
        }

        void AddSymbol(MyDefinitionId id, Vector3I min, Vector3I max, MyBlockOrientation orientation)
        {
            if (min != max || !IsSymbol(id))
                return;
            // The models lie on their bottom side, their characters' tops to the front.
            Vector3I up = Base6Directions.GetIntVector(orientation.Forward);
            Vector3I face = Base6Directions.GetIntVector(orientation.Up);
            Vector3I right = GridRotation.Cross(up, face);
            _symbols.Add(new Symbol
            {
                Cell = min, Right = right, Up = up, Place = GridRotation.Dot(min, right),
                Row = GridRotation.Dot(min, up), Depth = GridRotation.Dot(min, face)
            });
        }

        void Fill(Vector3I min, Vector3I max)
        {
            for (int x = min.X; x <= max.X; x++)
            for (int y = min.Y; y <= max.Y; y++)
            for (int z = min.Z; z <= max.Z; z++)
                _filled.Add(new Vector3I(x, y, z));
        }

        void FindTexts()
        {
            _symbols.Sort(ByLine);
            var lines = new List<Line>();
            int start = 0;
            for (int i = 1; i <= _symbols.Count; i++)
            {
                if (i < _symbols.Count && Follows(_symbols[i - 1], _symbols[i]))
                    continue;
                lines.Add(new Line { Start = start, End = i, Text = lines.Count });
                start = i;
            }

            // Lines are sorted by plane, then row.
            for (int i = 0; i < lines.Count; i++)
            for (int j = i + 1; j < lines.Count && IsNear(lines[i], lines[j]); j++)
                if (Overlap(lines[i], lines[j]))
                    Join(lines, i, j);

            var texts = new Dictionary<int, List<Line>>();
            for (int i = 0; i < lines.Count; i++)
            {
                int text = Root(lines, i);
                List<Line> joined;
                if (!texts.TryGetValue(text, out joined))
                    texts[text] = joined = new List<Line>();
                joined.Add(lines[i]);
            }
            foreach (List<Line> text in texts.Values)
                if (!AddText(text))
                    foreach (Line line in text)
                        AddText(new List<Line> { line });
            _filled.Clear();
            _symbols.Clear();
        }

        // False, and nothing added, when another block stands in the box where a character would go: each line is then
        // turned over on its own, which never leaves the cells between its ends.
        bool AddText(List<Line> lines)
        {
            int min = int.MaxValue, max = int.MinValue;
            var cells = new List<Vector3I>();
            foreach (Line line in lines)
            {
                min = Math.Min(min, _symbols[line.Start].Place);
                max = Math.Max(max, _symbols[line.End - 1].Place);
                for (int i = line.Start; i < line.End; i++)
                    cells.Add(_symbols[i].Cell);
            }
            if (lines.Count > 1)
            {
                var own = new HashSet<Vector3I>(cells, Vector3I.Comparer);
                foreach (Line line in lines)
                    for (int i = line.Start; i < line.End; i++)
                    {
                        Vector3I cell = Swapped(_symbols[i], min + max);
                        if (_filled.Contains(cell) && !own.Contains(cell))
                            return false;
                    }
            }
            foreach (Line line in lines)
                for (int i = line.Start; i < line.End; i++)
                {
                    _swapped[_symbols[i].Cell] = Swapped(_symbols[i], min + max);
                    _texts[_symbols[i].Cell] = cells;
                }
            return true;
        }

        static Vector3I Swapped(Symbol symbol, int ends)
        {
            return symbol.Cell + symbol.Right * (ends - 2 * symbol.Place);
        }

        // A block between two characters parts them.
        bool Follows(Symbol before, Symbol after)
        {
            int step = after.Place - before.Place;
            if (!SamePlane(before, after) || after.Row != before.Row || step > MAX_GAP + 1)
                return false;
            for (int i = 1; i < step; i++)
                if (_filled.Contains(before.Cell + before.Right * i))
                    return false;
            return true;
        }

        bool IsNear(Line a, Line b)
        {
            Symbol first = _symbols[a.Start], second = _symbols[b.Start];
            return SamePlane(first, second) && second.Row - first.Row <= MAX_GAP + 1;
        }

        bool Overlap(Line a, Line b)
        {
            return _symbols[a.Start].Row != _symbols[b.Start].Row &&
                   _symbols[a.Start].Place <= _symbols[b.End - 1].Place &&
                   _symbols[b.Start].Place <= _symbols[a.End - 1].Place;
        }

        static int Root(List<Line> lines, int line)
        {
            while (lines[line].Text != line)
                line = lines[line].Text = lines[lines[line].Text].Text;
            return line;
        }

        static void Join(List<Line> lines, int a, int b)
        {
            lines[Root(lines, b)].Text = Root(lines, a);
        }

        static bool SamePlane(Symbol a, Symbol b)
        {
            return a.Right == b.Right && a.Up == b.Up && a.Depth == b.Depth;
        }

        static int ByLine(Symbol a, Symbol b)
        {
            int order = Compare(a.Right, b.Right);
            if (order == 0)
                order = Compare(a.Up, b.Up);
            if (order == 0)
                order = a.Depth.CompareTo(b.Depth);
            if (order == 0)
                order = a.Row.CompareTo(b.Row);
            return order != 0 ? order : a.Place.CompareTo(b.Place);
        }

        static int Compare(Vector3I a, Vector3I b)
        {
            if (a.X != b.X)
                return a.X.CompareTo(b.X);
            return a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.Z.CompareTo(b.Z);
        }
    }
}
