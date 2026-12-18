using System;
using Sandbox.ModAPI;
using VRage.Input;

namespace BuildersToolkit.Client.Keybinding
{
    [Flags]
    public enum Modifiers
    {
        None = 0,
        Ctrl = 1,
        Shift = 2,
        Alt = 4
    }

    public enum ChordKind
    {
        /// <summary>Only the modifiers, held: a mode while dragging, or a menu held open.</summary>
        Modifiers,
        Key,
        Mouse,
        Wheel
    }

    /// <summary>
    /// A key, mouse button or the wheel with the modifiers that must be held with it, written "Ctrl+Shift+Z",
    /// "LeftButton", "Ctrl+Wheel" or "Ctrl+Alt". The modifiers match exactly: Shift+Z does not fire while Ctrl is
    /// also held, so another mod's Ctrl+Z never runs ours, and ours never runs a Ctrl chord of someone else's.
    /// A left or right modifier key ("RightShift") is bound alone and matches exactly: only while no other key is held.
    /// </summary>
    public struct Chord
    {
        public readonly ChordKind Kind;
        public readonly MyKeys Key;
        public readonly Modifiers Modifiers;

        static readonly System.Collections.Generic.List<MyKeys> Pressed = new System.Collections.Generic.List<MyKeys>();

        Chord(ChordKind kind, MyKeys key, Modifiers modifiers)
        {
            Kind = kind;
            Key = key;
            Modifiers = modifiers;
        }

        public static Modifiers HeldModifiers(VRage.ModAPI.IMyInput input)
        {
            var held = Modifiers.None;
            if (input.IsAnyCtrlKeyPressed())
                held |= Modifiers.Ctrl;
            if (input.IsAnyShiftKeyPressed())
                held |= Modifiers.Shift;
            if (input.IsAnyAltKeyPressed())
                held |= Modifiers.Alt;
            return held;
        }

        /// <param name="ignore">Modifiers held for something else, as Alt keeping the cursor out: left out of the match.</param>
        public bool IsNewPressed(VRage.ModAPI.IMyInput input, Modifiers ignore = Modifiers.None)
        {
            if (IsSidedModifierKey(Key))
                return input.IsNewKeyPressed(Key) && IsAlone(input);
            if ((HeldModifiers(input) & ~ignore) != (Modifiers & ~ignore))
                return false;
            switch (Kind)
            {
                case ChordKind.Key:
                    return input.IsNewKeyPressed(Key);
                case ChordKind.Mouse:
                    return IsNewMousePressed(input, Key);
                default:
                    return false;
            }
        }

        /// <param name="exact">
        /// False keeps a hold going while other modifiers join it: Alt opens the tool picker, Alt with Shift keeps it.
        /// </param>
        /// <summary>A mouse button or the wheel: the controls screen's mouse column, the others its keyboard ones.</summary>
        public bool IsMouse => Kind == ChordKind.Mouse || Kind == ChordKind.Wheel;

        public bool IsHeld(VRage.ModAPI.IMyInput input, bool exact, Modifiers ignore = Modifiers.None)
        {
            if (IsSidedModifierKey(Key))
                return input.IsKeyPress(Key) && (!exact || IsAlone(input));
            Modifiers held = HeldModifiers(input) & ~ignore;
            Modifiers wanted = Modifiers & ~ignore;
            if (exact ? held != wanted : (held & wanted) != wanted)
                return false;
            switch (Kind)
            {
                case ChordKind.Modifiers:
                    return (Modifiers & ~ignore) != Modifiers.None;
                case ChordKind.Key:
                    return input.IsKeyPress(Key);
                case ChordKind.Mouse:
                    return IsMousePressed(input, Key);
                default:
                    return false;
            }
        }

        public bool IsWheelHeld(VRage.ModAPI.IMyInput input, Modifiers ignore = Modifiers.None)
        {
            return Kind == ChordKind.Wheel && (HeldModifiers(input) & ~ignore) == (Modifiers & ~ignore);
        }

        // The chord's key is the only keyboard key held; mouse buttons do not count.
        bool IsAlone(VRage.ModAPI.IMyInput input)
        {
            Pressed.Clear();
            input.GetListOfPressedKeys(Pressed);
            foreach (MyKeys key in Pressed)
                if (key != Key && key != MyKeys.None && !IsMouseButton(key) && !IsSameModifier(key, Key))
                    return false;
            return true;
        }

        // The game lists a held left shift both as LeftShift and as the generic Shift key.
        static bool IsSameModifier(MyKeys generic, MyKeys sided)
        {
            switch (generic)
            {
                case MyKeys.Shift: return sided == MyKeys.LeftShift || sided == MyKeys.RightShift;
                case MyKeys.Control: return sided == MyKeys.LeftControl || sided == MyKeys.RightControl;
                case MyKeys.Alt: return sided == MyKeys.LeftAlt || sided == MyKeys.RightAlt;
                default: return false;
            }
        }

        static bool IsSidedModifierKey(MyKeys key)
        {
            return key == MyKeys.LeftShift || key == MyKeys.RightShift || key == MyKeys.LeftControl ||
                   key == MyKeys.RightControl || key == MyKeys.LeftAlt || key == MyKeys.RightAlt;
        }

        static bool IsNewMousePressed(VRage.ModAPI.IMyInput input, MyKeys button)
        {
            switch (button)
            {
                case MyKeys.LeftButton: return input.IsNewLeftMousePressed();
                case MyKeys.RightButton: return input.IsNewRightMousePressed();
                case MyKeys.MiddleButton: return input.IsNewMiddleMousePressed();
                case MyKeys.ExtraButton1: return input.IsNewXButton1MousePressed();
                case MyKeys.ExtraButton2: return input.IsNewXButton2MousePressed();
                default: return false;
            }
        }

        static bool IsMousePressed(VRage.ModAPI.IMyInput input, MyKeys button)
        {
            switch (button)
            {
                case MyKeys.LeftButton: return input.IsLeftMousePressed();
                case MyKeys.RightButton: return input.IsRightMousePressed();
                case MyKeys.MiddleButton: return input.IsMiddleMousePressed();
                case MyKeys.ExtraButton1: return input.IsXButton1MousePressed();
                case MyKeys.ExtraButton2: return input.IsXButton2MousePressed();
                default: return false;
            }
        }

        static bool IsMouseButton(MyKeys key)
        {
            return key == MyKeys.LeftButton || key == MyKeys.RightButton || key == MyKeys.MiddleButton ||
                   key == MyKeys.ExtraButton1 || key == MyKeys.ExtraButton2;
        }

        static bool IsModifierKey(MyKeys key)
        {
            return key == MyKeys.Control || key == MyKeys.LeftControl || key == MyKeys.RightControl ||
                   key == MyKeys.Shift || key == MyKeys.LeftShift || key == MyKeys.RightShift ||
                   key == MyKeys.Alt || key == MyKeys.LeftAlt || key == MyKeys.RightAlt;
        }

        /// <summary>Reads one chord; <paramref name="error"/> says what is wrong with it otherwise.</summary>
        public static bool TryParse(string text, out Chord chord, out string error)
        {
            chord = default(Chord);
            error = null;
            var modifiers = Modifiers.None;
            ChordKind kind = ChordKind.Modifiers;
            MyKeys key = MyKeys.None;
            string[] parts = text.Split('+');
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i].Trim();
                Modifiers modifier;
                if (TryParseModifier(part, out modifier))
                {
                    if ((modifiers & modifier) != 0)
                    {
                        error = part + " is given twice";
                        return false;
                    }
                    modifiers |= modifier;
                    continue;
                }
                if (kind != ChordKind.Modifiers)
                {
                    error = "only one key, button or the wheel may be given";
                    return false;
                }
                if (part.Equals("Wheel", StringComparison.OrdinalIgnoreCase))
                {
                    kind = ChordKind.Wheel;
                    continue;
                }
                if (!TryParseKey(part, out key))
                {
                    error = "unknown key " + part;
                    return false;
                }
                if (IsModifierKey(key) && !IsSidedModifierKey(key))
                {
                    error = "write " + part + " as Ctrl, Shift or Alt, or name its side (LeftShift)";
                    return false;
                }
                kind = IsMouseButton(key) ? ChordKind.Mouse : ChordKind.Key;
            }
            if (IsSidedModifierKey(key) && (modifiers != Modifiers.None || parts.Length > 1))
            {
                error = text + ": a left or right modifier key is bound alone";
                return false;
            }
            if (kind == ChordKind.Modifiers && modifiers == Modifiers.None)
            {
                error = "empty chord";
                return false;
            }
            chord = new Chord(kind, key, modifiers);
            return true;
        }

        static bool TryParseModifier(string text, out Modifiers modifier)
        {
            if (text.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) ||
                text.Equals("Control", StringComparison.OrdinalIgnoreCase))
                modifier = Modifiers.Ctrl;
            else if (text.Equals("Shift", StringComparison.OrdinalIgnoreCase))
                modifier = Modifiers.Shift;
            else if (text.Equals("Alt", StringComparison.OrdinalIgnoreCase))
                modifier = Modifiers.Alt;
            else
                modifier = Modifiers.None;
            return modifier != Modifiers.None;
        }

        static bool TryParseKey(string text, out MyKeys key)
        {
            if (text.Equals("LMB", StringComparison.OrdinalIgnoreCase))
                key = MyKeys.LeftButton;
            else if (text.Equals("RMB", StringComparison.OrdinalIgnoreCase))
                key = MyKeys.RightButton;
            else if (text.Equals("MMB", StringComparison.OrdinalIgnoreCase))
                key = MyKeys.MiddleButton;
            else if (!Enum.TryParse(text, true, out key) || key == MyKeys.None)
                return false;
            return true;
        }

        public Chord(MyKeys key, Modifiers modifiers)
            : this(IsMouseButton(key) ? ChordKind.Mouse : ChordKind.Key, key, modifiers)
        {
        }

        public static Chord ForWheel(Modifiers modifiers)
        {
            return new Chord(ChordKind.Wheel, MyKeys.None, modifiers);
        }

        public static Chord ForModifiers(Modifiers modifiers)
        {
            return new Chord(ChordKind.Modifiers, MyKeys.None, modifiers);
        }

        public static bool IsModifier(MyKeys key)
        {
            return IsModifierKey(key);
        }

        /// <summary>As written in Keybinds.xml and Settings.xml: "Ctrl+Wheel", "Shift+Z", "LeftButton".</summary>
        public string ToFileText()
        {
            string text = "";
            if ((Modifiers & Modifiers.Ctrl) != 0)
                text += "Ctrl+";
            if ((Modifiers & Modifiers.Shift) != 0)
                text += "Shift+";
            if ((Modifiers & Modifiers.Alt) != 0)
                text += "Alt+";
            switch (Kind)
            {
                case ChordKind.Wheel:
                    return text + "Wheel";
                case ChordKind.Key:
                case ChordKind.Mouse:
                    return text + Key;
                default:
                    return text.TrimEnd('+');
            }
        }

        /// <summary>As shown to the player: "Ctrl+Scroll", "Shift+Z", "Left Click".</summary>
        public override string ToString()
        {
            string name;
            switch (Kind)
            {
                case ChordKind.Wheel:
                    name = "Scroll";
                    break;
                case ChordKind.Mouse:
                    name = MouseName(Key);
                    break;
                case ChordKind.Key:
                    name = KeyName(Key);
                    break;
                default:
                    name = null;
                    break;
            }
            string text = "";
            if ((Modifiers & Modifiers.Ctrl) != 0)
                text += "Ctrl+";
            if ((Modifiers & Modifiers.Shift) != 0)
                text += "Shift+";
            if ((Modifiers & Modifiers.Alt) != 0)
                text += "Alt+";
            return name != null ? text + name : text.TrimEnd('+');
        }

        static string MouseName(MyKeys button)
        {
            switch (button)
            {
                case MyKeys.LeftButton: return "Left Click";
                case MyKeys.RightButton: return "Right Click";
                case MyKeys.MiddleButton: return "Middle Click";
                case MyKeys.ExtraButton1: return "Mouse 4";
                default: return "Mouse 5";
            }
        }

        static string KeyName(MyKeys key)
        {
            string name = MyAPIGateway.Input?.GetKeyName(key);
            return string.IsNullOrEmpty(name) ? key.ToString() : name;
        }
    }
}
