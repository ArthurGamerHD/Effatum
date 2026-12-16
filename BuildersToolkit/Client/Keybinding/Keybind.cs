using System.Collections.Generic;
using BuildersToolkit.Client.Tools;
using Sandbox.ModAPI;

namespace BuildersToolkit.Client.Keybinding
{
    /// <summary>
    /// One action of a context, bound to any number of chords (none: unbound). Its chords come from
    /// <see cref="Keybinds"/>, read again after each load.
    /// </summary>
    public sealed class Keybind
    {
        static readonly Chord[] None = new Chord[0];

        Chord[] _chords = None;
        int _generation = -1;

        public Keybind(string context, string action)
        {
            Context = context;
            Action = action;
        }

        public string Context { get; }

        public string Action { get; }

        public Chord[] Chords
        {
            get
            {
                if (_generation != Keybinds.Generation)
                {
                    _chords = Keybinds.Lookup(Context, Action) ?? None;
                    _generation = Keybinds.Generation;
                }
                return _chords;
            }
        }

        public bool IsBound => Chords.Length > 0;

        /// <summary>The modifiers of all its chords: what holding it holds, for others to ignore.</summary>
        public Modifiers Modifiers
        {
            get
            {
                var modifiers = Modifiers.None;
                foreach (Chord chord in Chords)
                    modifiers |= chord.Modifiers;
                return modifiers;
            }
        }

        /// <param name="ignore">Modifiers held for something else, left out of the match (see <see cref="Chord.IsNewPressed"/>).</param>
        public bool IsNewPressed(Modifiers ignore = Modifiers.None)
        {
            var input = MyAPIGateway.Input;
            if (input == null)
                return false;
            foreach (Chord chord in Chords)
                if (chord.IsNewPressed(input, ignore))
                    return true;
            return false;
        }

        /// <param name="exact">False: still held while other modifiers are held with it.</param>
        public bool IsHeld(bool exact = true, Modifiers ignore = Modifiers.None)
        {
            var input = MyAPIGateway.Input;
            if (input == null)
                return false;
            foreach (Chord chord in Chords)
                if (chord.IsHeld(input, exact, ignore))
                    return true;
            return false;
        }

        /// <summary>Whether the wheel, turned now, is this action's: one of its chords is the wheel with exactly the modifiers held.</summary>
        public bool IsWheelHeld(Modifiers ignore = Modifiers.None)
        {
            var input = MyAPIGateway.Input;
            if (input == null)
                return false;
            foreach (Chord chord in Chords)
                if (chord.IsWheelHeld(input, ignore))
                    return true;
            return false;
        }

        /// <summary>The wheel's turn this frame when it is this action's, else 0.</summary>
        public int Wheel(Modifiers ignore = Modifiers.None)
        {
            var input = MyAPIGateway.Input;
            return input != null && IsWheelHeld(ignore) ? input.DeltaMouseScrollWheelValue() : 0;
        }

        /// <summary>The first chord's label, "" when unbound.</summary>
        public override string ToString()
        {
            Chord[] chords = Chords;
            return chords.Length > 0 ? chords[0].ToString() : "";
        }

        /// <summary>
        /// Adds a hint for the first chord: a lone mouse button or the wheel shows as its icon, anything else as a key
        /// hint. Nothing when unbound.
        /// </summary>
        public void AddHint(List<ToolHint> hints, string text)
        {
            Chord[] chords = Chords;
            if (chords.Length == 0)
                return;
            Chord chord = chords[0];
            if (chord.Modifiers == Modifiers.None && chord.Kind == ChordKind.Wheel)
                hints.Add(ToolHint.Scroll(text));
            else if (chord.Modifiers == Modifiers.None && chord.Kind == ChordKind.Mouse &&
                     chord.Key == VRage.Input.MyKeys.LeftButton)
                hints.Add(ToolHint.LeftClick(text));
            else if (chord.Modifiers == Modifiers.None && chord.Kind == ChordKind.Mouse &&
                     chord.Key == VRage.Input.MyKeys.RightButton)
                hints.Add(ToolHint.RightClick(text));
            else if (chord.Modifiers == Modifiers.None && chord.Kind == ChordKind.Mouse &&
                     chord.Key == VRage.Input.MyKeys.MiddleButton)
                hints.Add(ToolHint.MiddleClick(text));
            else
                hints.Add(ToolHint.Press(chord.ToString(), text));
        }
    }
}
