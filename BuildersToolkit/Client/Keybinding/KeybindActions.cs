using System;
using System.Collections.Generic;

namespace BuildersToolkit.Client.Keybinding
{
    /// <summary>
    /// Keybinds the code registers with what they do: one per tool ("Switch to Tool") and one per build mode, listed
    /// on the config screen unbound until the player binds them (<see cref="Keybinds.AddDynamic"/>). The HUD runs
    /// them from its input.
    /// </summary>
    public static class KeybindActions
    {
        sealed class Entry
        {
            public Keybind Bind;
            public Action Run;
        }

        static readonly List<Entry> Entries = new List<Entry>();

        public static void Register(string context, string action, string label, Action run)
        {
            Keybinds.AddDynamic(context, action, label);
            Entries.Add(new Entry { Bind = new Keybind(context, action), Run = run });
        }

        public static void HandleInput()
        {
            foreach (Entry entry in Entries)
                if (entry.Bind.IsBound && entry.Bind.IsNewPressed())
                    entry.Run();
        }

        public static void Clear()
        {
            Entries.Clear();
        }
    }
}
