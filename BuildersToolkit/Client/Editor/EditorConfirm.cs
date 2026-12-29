using System;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>The editor's question before an edit a player may not mean, as the game asks: Yes or No.</summary>
    static class EditorConfirm
    {
        static Action<string, string, Action, Action> _ask;

        /// <summary>The editor's window, which shows the question; null once it closes.</summary>
        public static void SetHost(Action<string, string, Action, Action> ask)
        {
            _ask = ask;
        }

        public static bool IsAvailable => _ask != null;

        /// <summary>Asks; <paramref name="onYes"/> runs only on Yes. Without the editor nothing is asked or done.</summary>
        public static void Ask(string title, string text, Action onYes, Action onNo = null)
        {
            if (_ask != null)
                _ask(title, text, onYes, onNo);
        }

        /// <summary>Before an edit of <paramref name="blocks"/> blocks: asked past <c>EditLimits.CONFIRM_BLOCKS</c>.</summary>
        public static void AskForLarge(int blocks, Action apply)
        {
            if (blocks <= Common.Editing.EditLimits.CONFIRM_BLOCKS)
            {
                apply();
                return;
            }
            Ask("LARGE EDIT", "This operation will edit over " + blocks + " blocks. Are you sure you want to apply it?",
                apply);
        }
    }
}
