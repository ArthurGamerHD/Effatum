namespace BuildersToolkit.Client.Tools
{
    /// <summary>What a <see cref="ToolHint"/> is pressed with.</summary>
    public enum HintInput
    {
        /// <summary>No input: a line of the tool's state, e.g. "Copies: 3".</summary>
        Status,
        LeftClick,
        RightClick,
        MiddleClick,
        Scroll,
        /// <summary>A key or a chord, named by <see cref="ToolHint.Key"/>: "Delete", "Ctrl+R".</summary>
        Key
    }

    /// <summary>
    /// One control hint of the active tool. Simple hints (a mouse button, the wheel or a single key) are shown at the
    /// centre of the screen as "[icon] - text"; complex ones (chords like Ctrl+R) and status lines go to the tool's
    /// panel on the right, in the vanilla block info's place.
    /// </summary>
    public struct ToolHint
    {
        public readonly HintInput Input;
        public readonly string Key;
        public readonly string Text;

        ToolHint(HintInput input, string key, string text)
        {
            Input = input;
            Key = key;
            Text = text;
        }

        /// <summary>A mouse input or a lone key; anything else (chords, status) is complex.</summary>
        public bool IsSimple => Input != HintInput.Status && (Input != HintInput.Key || Key.IndexOf('+') < 0);

        public static ToolHint LeftClick(string text)
        {
            return new ToolHint(HintInput.LeftClick, null, text);
        }

        public static ToolHint RightClick(string text)
        {
            return new ToolHint(HintInput.RightClick, null, text);
        }

        public static ToolHint MiddleClick(string text)
        {
            return new ToolHint(HintInput.MiddleClick, null, text);
        }

        public static ToolHint Scroll(string text)
        {
            return new ToolHint(HintInput.Scroll, null, text);
        }

        /// <param name="key">The key or chord as shown: "Delete", "Ctrl+R".</param>
        public static ToolHint Press(string key, string text)
        {
            return new ToolHint(HintInput.Key, key, text);
        }

        public static ToolHint Status(string text)
        {
            return new ToolHint(HintInput.Status, null, text);
        }
    }
}
