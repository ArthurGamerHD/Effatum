using System.Collections.Generic;
using BuildersToolkit.Common.Grids;
using VRage.Game;
using VRageMath;

namespace BuildersToolkit.Common.Editing
{
    /// <summary>Where a text's lines lie about its anchor's column.</summary>
    public enum TextAlign
    {
        Left,
        Center,
        Right
    }

    /// <summary>A text of the game's symbol blocks on a grid, one character a cell.</summary>
    public struct TextSpec
    {
        public string Text;

        /// <summary>The cell the first line starts at, is centred on or ends at, by <see cref="Align"/>.</summary>
        public Vector3I Anchor;

        /// <summary>The way the text reads, a signed unit axis.</summary>
        public Vector3I Right;

        /// <summary>The way the characters' tops point, a signed unit axis at a right angle to <see cref="Right"/>.</summary>
        public Vector3I Up;

        public TextAlign Align;

        /// <summary>Empty cells between two characters.</summary>
        public int LetterSpacing;

        /// <summary>Empty cells between two lines.</summary>
        public int LineSpacing;
    }

    /// <summary>One character of a text and its cell.</summary>
    public struct TextCell
    {
        public char Character;
        public Vector3I Cell;
        public MyBlockOrientation Orientation;
    }

    /// <summary>The cells and symbol blocks of a <see cref="TextSpec"/>, the same on the client and the server.</summary>
    public static class TextCells
    {
        public const int MAX_LENGTH = 512;
        public const int MAX_SPACING = 10;

        /// <summary>The characters with a block, for the player to read; small letters use the capitals' blocks.</summary>
        public const string CHARACTERS = "A-Z 0-9 . : ' ! ? & - _";

        /// <summary>The character whose block shows <paramref name="character"/>, or 0 when the game has none.</summary>
        public static char Normalize(char character)
        {
            if (character >= 'a' && character <= 'z')
                return (char)(character - 'a' + 'A');
            return SymbolName(character) != null ? character : '\0';
        }

        static string SymbolName(char character)
        {
            if (character >= 'A' && character <= 'Z' || character >= '0' && character <= '9')
                return character.ToString();
            switch (character)
            {
                case '.': return "Dot";
                case ':': return "Colon";
                case '\'': return "Apostrophe";
                case '!': return "ExclamationMark";
                case '?': return "QuestionMark";
                case '&': return "And";
                case '-': return "Hyphen";
                case '_': return "Underscore";
                default: return null;
            }
        }

        /// <param name="character">As <see cref="Normalize"/> gives it.</param>
        public static MyDefinitionId BlockId(char character, MyCubeSize gridSize)
        {
            return new MyDefinitionId(typeof(MyObjectBuilder_CubeBlock),
                (gridSize == MyCubeSize.Large ? "LargeSymbol" : "SmallSymbol") + SymbolName(character));
        }

        /// <summary>
        /// The symbol blocks' models lie on their bottom side, their characters' tops to the front.
        /// </summary>
        static MyBlockOrientation Orientation(TextSpec spec, GridRotation turn)
        {
            return new MyBlockOrientation(Base6Directions.GetDirection(turn.Transform(spec.Up)),
                Base6Directions.GetDirection(turn.Transform(GridRotation.Cross(spec.Right, spec.Up))));
        }

        public static bool IsValid(TextSpec spec)
        {
            return spec.Text != null && spec.Text.Length <= MAX_LENGTH &&
                   spec.Align >= TextAlign.Left && spec.Align <= TextAlign.Right &&
                   spec.LetterSpacing >= 0 && spec.LetterSpacing <= MAX_SPACING &&
                   spec.LineSpacing >= 0 && spec.LineSpacing <= MAX_SPACING &&
                   GridRotation.Dot(spec.Right, spec.Right) == 1 && GridRotation.Dot(spec.Up, spec.Up) == 1 &&
                   GridRotation.Dot(spec.Right, spec.Up) == 0;
        }

        /// <summary>The text's characters where they stand; those with no block are left out and take no cell.</summary>
        public static void GetCells(TextSpec spec, List<TextCell> cells)
        {
            GetCells(spec, new CellTransform(GridRotation.Identity, Vector3I.Zero), cells);
        }

        /// <summary>
        /// The text's copy in each symmetry mirror. The text is turned over within its bounding box first, so that the
        /// copy takes the box's mirror image but reads as the text does rather than backwards. A copy that would run into the text
        /// or an earlier copy is left out whole (an empty list): some characters of each would read as neither.
        /// </summary>
        public static List<List<TextCell>> GetCopies(TextSpec spec, List<TextCell> cells, List<CellTransform> mirrors)
        {
            var copies = new List<List<TextCell>>(mirrors.Count);
            var taken = new HashSet<Vector3I>(Vector3I.Comparer);
            foreach (TextCell cell in cells)
                taken.Add(cell.Cell);
            foreach (CellTransform mirror in mirrors)
            {
                var copy = new List<TextCell>(cells.Count);
                GetCells(spec, mirror, copy);
                foreach (TextCell cell in copy)
                    if (taken.Contains(cell.Cell))
                    {
                        copy.Clear();
                        break;
                    }
                foreach (TextCell cell in copy)
                    taken.Add(cell.Cell);
                copies.Add(copy);
            }
            return copies;
        }

        static void GetCells(TextSpec spec, CellTransform transform, List<TextCell> cells)
        {
            cells.Clear();
            MyBlockOrientation orientation = Orientation(spec, transform.Rotation);
            string[] lines = spec.Text.Split('\n');
            var characters = new List<char>();
            for (int row = 0; row < lines.Length; row++)
            {
                characters.Clear();
                foreach (char typed in lines[row])
                {
                    char character = typed == ' ' ? ' ' : Normalize(typed);
                    if (character != '\0')
                        characters.Add(character);
                }

                int step = spec.LetterSpacing + 1;
                int last = (characters.Count - 1) * step;
                int start = spec.Align == TextAlign.Left ? 0 : spec.Align == TextAlign.Center ? -(last / 2) : -last;
                Vector3I line = spec.Anchor - spec.Up * (row * (spec.LineSpacing + 1));
                for (int i = 0; i < characters.Count; i++)
                {
                    if (characters[i] == ' ')
                        continue;
                    cells.Add(new TextCell
                    {
                        Character = characters[i], Orientation = orientation,
                        Cell = line + spec.Right * (start + i * step)
                    });
                }
            }

            int min = int.MaxValue, max = int.MinValue;
            foreach (TextCell cell in cells)
            {
                int place = GridRotation.Dot(cell.Cell, spec.Right);
                min = System.Math.Min(min, place);
                max = System.Math.Max(max, place);
            }
            bool mirrored = transform.Rotation.Determinant < 0;
            for (int i = 0; i < cells.Count; i++)
            {
                TextCell cell = cells[i];
                if (mirrored)
                    cell.Cell += spec.Right * (min + max - 2 * GridRotation.Dot(cell.Cell, spec.Right));
                cell.Cell = transform.Transform(cell.Cell);
                cells[i] = cell;
            }
        }

        /// <summary>The box around the characters; the anchor alone when there are none.</summary>
        public static BoundingBoxI Bounds(TextSpec spec, List<TextCell> cells)
        {
            if (cells.Count == 0)
                return new BoundingBoxI(spec.Anchor, spec.Anchor);
            Vector3I min = cells[0].Cell, max = min;
            foreach (TextCell cell in cells)
            {
                min = Vector3I.Min(min, cell.Cell);
                max = Vector3I.Max(max, cell.Cell);
            }
            return new BoundingBoxI(min, max);
        }
    }
}
