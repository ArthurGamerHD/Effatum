using System;
using BuildersToolkit.Common.Editing;
using VRageMath;

namespace BuildersToolkit.Client.Editor.ToolSettings
{
    /// <summary>
    /// Text's options: what it says, and how its characters are spaced and its lines aligned; the Fill window gives its
    /// skin and colour. They outlive the tool, which is made again for each context grid.
    /// </summary>
    [ToolSettings]
    sealed partial class TextSettings
    {
        static string _content = "TEXT";
        static TextAlign _align = TextAlign.Left;
        static int _letterSpacing;
        static int _lineSpacing;

        [Section("Text")]
        [TextBox("Text", MaxLength = TextCells.MAX_LENGTH,
            Tooltip = "One block a character: " + TextCells.CHARACTERS + ". Small letters use the capitals. Enter " +
                      "starts another line")]
        public string Content
        {
            get { return _content; }
            set { _content = value; }
        }

        [Choice("Align", Tooltip = "Where lines of different lengths meet")]
        public TextAlign Align
        {
            get { return _align; }
            set { _align = value; }
        }

        [Number("Letter spacing", Minimum = 0, Maximum = TextCells.MAX_SPACING,
            Tooltip = "Empty blocks between two characters")]
        public int LetterSpacing
        {
            get { return _letterSpacing; }
            set { _letterSpacing = Clamp(value); }
        }

        [Number("Line spacing", Minimum = 0, Maximum = TextCells.MAX_SPACING, Tooltip = "Empty blocks between two lines")]
        public int LineSpacing
        {
            get { return _lineSpacing; }
            set { _lineSpacing = Clamp(value); }
        }

        public TextSpec Spec(Vector3I anchor, Vector3I right, Vector3I up)
        {
            return new TextSpec
            {
                Text = _content,
                Anchor = anchor,
                Right = right,
                Up = up,
                Align = _align,
                LetterSpacing = _letterSpacing,
                LineSpacing = _lineSpacing
            };
        }

        static int Clamp(int value)
        {
            return Math.Max(0, Math.Min(TextCells.MAX_SPACING, value));
        }
    }
}
