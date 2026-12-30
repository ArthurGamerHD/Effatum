using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Serialization;
using Adk.Utils;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Utils;

namespace BuildersToolkit.Client.Keybinding
{
    /// <summary>
    /// Every key the mod reads, by context. The defaults are Data/Keybinds.xml in the mod's folder; its ModOverride
    /// entries replace some of them while a listed mod is loaded (another mod's Ctrl+Z); then the player's own, from
    /// the Keybinds list of Settings.xml (<see cref="UserSettings"/>). Each layer replaces an action's chords whole.
    /// Vanilla controls the mod follows (toolbar slots and pages, the character's movement, the cube builder's place
    /// and remove, the spectator's speed) stay on the game's own bindings.
    /// </summary>
    public static class Keybinds
    {
        const string FILE = "Data/Keybinds.xml";

        static readonly Dictionary<string, Chord[]> Bindings = new Dictionary<string, Chord[]>();
        static readonly Dictionary<string, Chord[]> DefaultChords = new Dictionary<string, Chord[]>();
        static readonly List<KeybindContext> Layout = new List<KeybindContext>();
        static readonly List<KeybindContext> Dynamic = new List<KeybindContext>();
        static KeybindFile _file;
        static readonly List<string> Notices = new List<string>();
        static bool _loaded;

        /// <summary>Raised by each <see cref="Load"/>: a <see cref="Keybind"/> reads its chords again when it changes.</summary>
        public static int Generation { get; private set; }

        public static void Load(MyObjectBuilder_Checkpoint.ModItem mod)
        {
            _loaded = true;
            _file = ReadModFile(mod);
            Notices.Clear();
            if (_file != null)
                foreach (KeybindModOverride modOverride in _file.ModOverrides)
                {
                    ulong[] ids = ParseIds(modOverride.Mods);
                    if (ids.Length > 0 && SessionHelper.HasMods(ModMatch.Any, ids))
                    {
                        string notice = OverrideNotice(ids, modOverride);
                        LogHelper.Log(MyLogSeverity.Warning, "BuildersToolkit: " + notice);
                        Notices.Add(notice);
                    }
                }
            Rebuild();
        }

        // The file is read once; the layers are put together again on every change of the player's keys or of the
        // dynamic actions.
        static void Rebuild()
        {
            Bindings.Clear();
            DefaultChords.Clear();
            Layout.Clear();
            Generation++;
            if (_file != null)
            {
                Layout.AddRange(_file.Contexts);
                Apply(_file.Contexts, FILE);
                foreach (KeybindModOverride modOverride in _file.ModOverrides)
                {
                    ulong[] ids = ParseIds(modOverride.Mods);
                    if (ids.Length > 0 && SessionHelper.HasMods(ModMatch.Any, ids))
                        Apply(modOverride.Contexts, FILE + " (ModOverride " + modOverride.Mods + ")");
                }
            }
            MergeDynamic();
            foreach (KeyValuePair<string, Chord[]> binding in Bindings)
                DefaultChords[binding.Key] = binding.Value;
            Apply(UserSettings.Current.Keybinds, "Settings.xml");
        }

        /// <summary>
        /// Lists an action the code registers rather than Data/Keybinds.xml (one per tool, one per build mode),
        /// unbound unless the file or the player binds it. A context the file has gets the action at its end, a new
        /// one is listed after the file's.
        /// </summary>
        /// <param name="label">What the config screen shows for it; the action's words when null.</param>
        public static void AddDynamic(string context, string action, string label)
        {
            KeybindContext dynamicContext = Dynamic.Find(c => c.Name == context);
            if (dynamicContext == null)
            {
                dynamicContext = new KeybindContext { Name = context };
                Dynamic.Add(dynamicContext);
            }
            if (dynamicContext.Binds.Exists(e => e.Action == action))
                return;
            dynamicContext.Binds.Add(new KeybindEntry { Action = action, Keys = "", Label = label });
            if (_loaded)
                Rebuild();
        }

        // Copies, so the file's own contexts stay as read.
        static void MergeDynamic()
        {
            foreach (KeybindContext dynamicContext in Dynamic)
            {
                int index = Layout.FindIndex(c => c != null && c.Name == dynamicContext.Name);
                var merged = new KeybindContext { Name = dynamicContext.Name };
                if (index >= 0)
                    merged.Binds.AddRange(Layout[index].Binds);
                foreach (KeybindEntry entry in dynamicContext.Binds)
                {
                    int existing = merged.Binds.FindIndex(e => e != null && e.Action == entry.Action);
                    if (existing < 0)
                        merged.Binds.Add(entry);
                    else
                        merged.Binds[existing] = new KeybindEntry
                            { Action = entry.Action, Keys = merged.Binds[existing].Keys, Label = entry.Label };
                }
                if (index >= 0)
                    Layout[index] = merged;
                else
                    Layout.Add(merged);
            }
        }

        /// <summary>
        /// Takes the messages of the ModOverrides that matched on load, one per mod, for the HUD to show once.
        /// </summary>
        public static List<string> TakeNotices()
        {
            var notices = new List<string>(Notices);
            Notices.Clear();
            return notices;
        }

        // "Undo is loaded: Undo moved to Shift+Z, Redo to Shift+Y", with the mods' names as the session lists them.
        static string OverrideNotice(ulong[] ids, KeybindModOverride modOverride)
        {
            var names = new List<string>();
            foreach (var mod in MyAPIGateway.Session.Mods)
                if (Array.IndexOf(ids, mod.PublishedFileId) >= 0)
                    names.Add(string.IsNullOrEmpty(mod.FriendlyName) ? mod.PublishedFileId.ToString() : mod.FriendlyName);
            var moves = new List<string>();
            foreach (KeybindContext context in modOverride.Contexts)
                foreach (KeybindEntry entry in context.Binds)
                    moves.Add(ViewModel.KeybindRowViewModel.Words(entry.Action) + (moves.Count == 0 ? " moved to " : " to ")
                        + (string.IsNullOrEmpty(entry.Keys) ? "none" : entry.Keys));
            return string.Join(", ", names) + (names.Count > 1 ? " are" : " is") + " loaded: "
                + string.Join(", ", moves);
        }

        public static void Unload()
        {
            Notices.Clear();
            Bindings.Clear();
            DefaultChords.Clear();
            Layout.Clear();
            Dynamic.Clear();
            _file = null;
            _loaded = false;
            Generation++;
        }

        /// <summary>Every context and action of Data/Keybinds.xml, in its order: what a settings screen lists.</summary>
        public static IReadOnlyList<KeybindContext> Contexts => Layout;

        /// <summary>The action's chords before the player's own: the mod's defaults with any ModOverride applied.</summary>
        public static string GetDefaultKeys(string context, string action)
        {
            Chord[] chords;
            return DefaultChords.TryGetValue(Key(context, action), out chords) ? Describe(chords) : "";
        }

        /// <summary>The player's chords for the action, null when it keeps the default.</summary>
        public static string GetUserKeys(string context, string action)
        {
            KeybindEntry entry = FindUserEntry(context, action, false);
            return entry?.Keys;
        }

        /// <summary>
        /// Sets the player's chords for the action (null: back to the default, "": unbound), saves Settings.xml and
        /// applies every binding again.
        /// </summary>
        public static void SetUserKeys(string context, string action, string keys)
        {
            if (keys == null)
            {
                KeybindContext userContext = FindUserContext(context, false);
                if (userContext != null)
                {
                    userContext.Binds.RemoveAll(e => e != null && e.Action == action);
                    if (userContext.Binds.Count == 0 && UserSettings.Current.Keybinds != null)
                        UserSettings.Current.Keybinds.Remove(userContext);
                }
            }
            else
                FindUserEntry(context, action, true).Keys = keys;
            UserSettings.Save();
            if (_loaded)
                Rebuild();
        }

        public const int SLOT_KEYBOARD_1 = 0;
        public const int SLOT_KEYBOARD_2 = 1;
        public const int SLOT_MOUSE = 2;
        public const int SLOT_COUNT = 3;

        /// <summary>
        /// The action's chords as the game's controls screen shows them: two keyboard slots, then one mouse slot (a
        /// button or the wheel), each null when empty. Chords past those are not shown.
        /// </summary>
        public static Chord?[] GetSlots(Chord[] chords)
        {
            var slots = new Chord?[SLOT_COUNT];
            int keyboard = 0;
            if (chords == null)
                return slots;
            foreach (Chord chord in chords)
            {
                if (chord.IsMouse)
                {
                    if (slots[SLOT_MOUSE] == null)
                        slots[SLOT_MOUSE] = chord;
                }
                else if (keyboard < SLOT_MOUSE)
                    slots[keyboard++] = chord;
            }
            return slots;
        }

        /// <summary>
        /// Puts <paramref name="chord"/> in one slot of the action (null empties it) as the player's own binding; the
        /// same chord leaves the action's other slots. Back to the default when that is what results.
        /// </summary>
        public static void SetSlot(string context, string action, int slot, Chord? chord)
        {
            Chord?[] slots = GetSlots(Lookup(context, action));
            if (chord.HasValue)
                for (int i = 0; i < SLOT_COUNT; i++)
                    if (slots[i].HasValue && slots[i].Value.ToFileText() == chord.Value.ToFileText())
                        slots[i] = null;
            slots[slot] = chord;

            var chords = new List<Chord>();
            var text = new System.Text.StringBuilder();
            foreach (Chord? each in slots)
            {
                if (!each.HasValue)
                    continue;
                chords.Add(each.Value);
                if (text.Length > 0)
                    text.Append(", ");
                text.Append(each.Value.ToFileText());
            }
            Chord[] defaults;
            DefaultChords.TryGetValue(Key(context, action), out defaults);
            bool isDefault = SameChords(chords, defaults);
            SetUserKeys(context, action, isDefault ? null : text.ToString());
        }

        /// <summary>
        /// The other action of <paramref name="context"/> that already has <paramref name="chord"/>, and its slot, as the
        /// game's "key binding is in collision" check: contexts are separate, so only one context is searched.
        /// </summary>
        public static bool FindCollision(string context, string action, Chord chord, out string otherAction,
            out int otherSlot)
        {
            string text = chord.ToFileText();
            foreach (KeybindContext each in Layout)
            {
                if (each?.Binds == null || each.Name != context)
                    continue;
                foreach (KeybindEntry entry in each.Binds)
                {
                    if (entry == null || entry.Action == action)
                        continue;
                    Chord?[] slots = GetSlots(Lookup(context, entry.Action));
                    for (int i = 0; i < SLOT_COUNT; i++)
                        if (slots[i].HasValue && slots[i].Value.ToFileText() == text)
                        {
                            otherAction = entry.Action;
                            otherSlot = i;
                            return true;
                        }
                }
            }
            otherAction = null;
            otherSlot = -1;
            return false;
        }

        static bool SameChords(List<Chord> chords, Chord[] others)
        {
            others = others ?? new Chord[0];
            if (chords.Count != others.Length)
                return false;
            foreach (Chord other in others)
                if (!chords.Exists(c => c.ToFileText() == other.ToFileText()))
                    return false;
            return true;
        }

        /// <summary>A copy of the player's own bindings, to put back with <see cref="RestoreUserKeys"/>.</summary>
        public static List<KeybindContext> CopyUserKeys()
        {
            var copy = new List<KeybindContext>();
            if (UserSettings.Current.Keybinds == null)
                return copy;
            foreach (KeybindContext context in UserSettings.Current.Keybinds)
            {
                if (context == null)
                    continue;
                var contextCopy = new KeybindContext { Name = context.Name };
                foreach (KeybindEntry entry in context.Binds)
                    if (entry != null)
                        contextCopy.Binds.Add(new KeybindEntry { Action = entry.Action, Keys = entry.Keys });
                copy.Add(contextCopy);
            }
            return copy;
        }

        public static void RestoreUserKeys(List<KeybindContext> keys)
        {
            UserSettings.Current.Keybinds = keys;
            UserSettings.Save();
            if (_loaded)
                Rebuild();
        }

        /// <summary>Puts every action back to its default.</summary>
        public static void ResetAll()
        {
            UserSettings.Current.Keybinds?.Clear();
            UserSettings.Save();
            if (_loaded)
                Rebuild();
        }

        /// <summary>The chords as written in the files, for a label: "Ctrl+Y, Ctrl+Shift+Z".</summary>
        public static string Describe(Chord[] chords)
        {
            if (chords == null || chords.Length == 0)
                return "";
            var text = new System.Text.StringBuilder();
            for (int i = 0; i < chords.Length; i++)
            {
                if (i > 0)
                    text.Append(", ");
                text.Append(chords[i].ToString());
            }
            return text.ToString();
        }

        static KeybindContext FindUserContext(string context, bool create)
        {
            List<KeybindContext> contexts = UserSettings.Current.Keybinds;
            if (contexts == null)
            {
                if (!create)
                    return null;
                contexts = UserSettings.Current.Keybinds = new List<KeybindContext>();
            }
            foreach (KeybindContext existing in contexts)
                if (existing != null && existing.Name == context)
                    return existing;
            if (!create)
                return null;
            var added = new KeybindContext { Name = context };
            contexts.Add(added);
            return added;
        }

        static KeybindEntry FindUserEntry(string context, string action, bool create)
        {
            KeybindContext userContext = FindUserContext(context, create);
            if (userContext == null)
                return null;
            foreach (KeybindEntry entry in userContext.Binds)
                if (entry != null && entry.Action == action)
                    return entry;
            if (!create)
                return null;
            var added = new KeybindEntry { Action = action };
            userContext.Binds.Add(added);
            return added;
        }

        public static Chord[] Lookup(string context, string action)
        {
            Chord[] chords;
            return Bindings.TryGetValue(Key(context, action), out chords) ? chords : null;
        }

        static string Key(string context, string action)
        {
            return context + "/" + action;
        }

        static KeybindFile ReadModFile(MyObjectBuilder_Checkpoint.ModItem mod)
        {
            try
            {
                if (!MyAPIGateway.Utilities.FileExistsInModLocation(FILE, mod))
                {
                    LogHelper.Log(MyLogSeverity.Error, "BuildersToolkit: " + FILE + " is missing: nothing is bound");
                    return null;
                }
                string xml;
                using (TextReader reader = MyAPIGateway.Utilities.ReadFileInModLocation(FILE, mod))
                    xml = reader.ReadToEnd();
                return MyAPIGateway.Utilities.SerializeFromXML<KeybindFile>(xml);
            }
            catch (Exception e)
            {
                LogHelper.Log(MyLogSeverity.Error, "BuildersToolkit: could not read " + FILE + ": " + e.Message);
                return null;
            }
        }

        static void Apply(List<KeybindContext> contexts, string source)
        {
            if (contexts == null)
                return;
            foreach (KeybindContext context in contexts)
            {
                if (context?.Binds == null || string.IsNullOrEmpty(context.Name))
                    continue;
                foreach (KeybindEntry entry in context.Binds)
                {
                    if (entry == null || string.IsNullOrEmpty(entry.Action))
                        continue;
                    Chord[] chords;
                    if (TryParseChords(entry.Keys, out chords, context.Name, entry.Action, source))
                        Bindings[Key(context.Name, entry.Action)] = chords;
                }
            }
        }

        static bool TryParseChords(string text, out Chord[] chords, string context, string action, string source)
        {
            var list = new List<Chord>();
            foreach (string part in (text ?? "").Split(','))
            {
                if (part.Trim().Length == 0)
                    continue;
                Chord chord;
                string error;
                if (!Chord.TryParse(part, out chord, out error))
                {
                    LogHelper.Log(MyLogSeverity.Warning, "BuildersToolkit: " + source + ": " + context + "/" + action +
                                                         " \"" + part.Trim() + "\": " + error + "; binding ignored");
                    chords = null;
                    return false;
                }
                list.Add(chord);
            }
            chords = list.ToArray();
            return true;
        }

        static ulong[] ParseIds(string text)
        {
            var ids = new List<ulong>();
            foreach (string part in (text ?? "").Split(','))
            {
                ulong id;
                if (ulong.TryParse(part.Trim(), out id))
                    ids.Add(id);
            }
            return ids.ToArray();
        }

        public static class Global
        {
            const string NAME = "Global";
            public static readonly Keybind Undo = new Keybind(NAME, "Undo");
            public static readonly Keybind Redo = new Keybind(NAME, "Redo");
            public static readonly Keybind BlockPicker = new Keybind(NAME, "BlockPicker");
        }

        public static class Toolbar
        {
            const string NAME = "Toolbar";
            public static readonly Keybind SelectSlot = new Keybind(NAME, "SelectSlot");
            /// <summary>Held with the slot selected: the tool picker, the wheel moving its highlight.</summary>
            public static readonly Keybind ToolPicker = new Keybind(NAME, "ToolPicker");
            /// <summary>Held with the slot not selected: the picker's settings alone.</summary>
            public static readonly Keybind SettingsMenu = new Keybind(NAME, "SettingsMenu");
        }

        public static class Editor
        {
            const string NAME = "Editor";
            public static readonly Keybind Toggle = new Keybind(NAME, "Toggle");
            public static readonly Keybind RotateCamera = new Keybind(NAME, "RotateCamera");
            /// <summary>Turns the camera around the point under the cursor where the drag began.</summary>
            public static readonly Keybind ArcballCamera = new Keybind(NAME, "ArcballCamera");
            public static readonly Keybind PanCamera = new Keybind(NAME, "PanCamera");
            public static readonly Keybind AdjustSpeed = new Keybind(NAME, "AdjustSpeed");
            /// <summary>Each wheel notch flies the camera forward or back, as a moment of W or S would.</summary>
            public static readonly Keybind MoveCamera = new Keybind(NAME, "MoveCamera");
            /// <summary>The current tool's click on the world, e.g. a Box Select corner.</summary>
            public static readonly Keybind UseTool = new Keybind(NAME, "UseTool");
            /// <summary>Confirms the box being made into the selection, or with none, clears the selection (Axiom's Enter).</summary>
            public static readonly Keybind ConfirmSelection = new Keybind(NAME, "ConfirmSelection");
            /// <summary>Removes the selected blocks and floats them where they were, to be placed (Axiom's Cut).</summary>
            public static readonly Keybind Cut = new Keybind(NAME, "Cut");
            /// <summary>Floats a copy of the selected blocks where they are, to be placed (Axiom's Duplicate).</summary>
            public static readonly Keybind Duplicate = new Keybind(NAME, "Duplicate");
            /// <summary>Opens the Fill operation for the selected cells (Axiom's Fill).</summary>
            public static readonly Keybind Fill = new Keybind(NAME, "Fill");
            /// <summary>Opens the Replace operation for the selected blocks (Axiom's Replace).</summary>
            public static readonly Keybind Replace = new Keybind(NAME, "Replace");
            /// <summary>Drops the floating blocks without placing them.</summary>
            public static readonly Keybind CancelPlacement = new Keybind(NAME, "CancelPlacement");
        }

        public static class Ruler
        {
            const string NAME = "Ruler";
            /// <summary>Deletes the Ruler's picked node.</summary>
            public static readonly Keybind DeleteNode = new Keybind(NAME, "DeleteNode");
        }

        public static class Selection
        {
            const string NAME = "Selection";
            public static readonly Keybind FirstCorner = new Keybind(NAME, "FirstCorner");
            public static readonly Keybind SecondCorner = new Keybind(NAME, "SecondCorner");
        }

        public static class Placement
        {
            const string NAME = "Placement";
            public static readonly Keybind Cancel = new Keybind(NAME, "Cancel");
            public static readonly Keybind Confirm = new Keybind(NAME, "Confirm");
            public static readonly Keybind MoveTo = new Keybind(NAME, "MoveTo");
            public static readonly Keybind Nudge = new Keybind(NAME, "Nudge");
            public static readonly Keybind ResizeSelection = new Keybind(NAME, "ResizeSelection");
            public static readonly Keybind GrowSelection = new Keybind(NAME, "GrowSelection");
            public static readonly Keybind MoveSelection = new Keybind(NAME, "MoveSelection");
            public static readonly Keybind Rotate = new Keybind(NAME, "Rotate");
            public static readonly Keybind Flip = new Keybind(NAME, "Flip");
            public static readonly Keybind KeepExisting = new Keybind(NAME, "KeepExisting");
        }

        public static class Clipboard
        {
            const string NAME = "Clipboard";
            public static readonly Keybind Copy = new Keybind(NAME, "Copy");
            public static readonly Keybind Paste = new Keybind(NAME, "Paste");
            public static readonly Keybind EraseSelection = new Keybind(NAME, "EraseSelection");
        }

        public static class Paste
        {
            const string NAME = "Paste";
            public static readonly Keybind Cancel = new Keybind(NAME, "Cancel");
            public static readonly Keybind Confirm = new Keybind(NAME, "Confirm");
            public static readonly Keybind MoveTo = new Keybind(NAME, "MoveTo");
            public static readonly Keybind Nudge = new Keybind(NAME, "Nudge");
            public static readonly Keybind Rotate = new Keybind(NAME, "Rotate");
            public static readonly Keybind Flip = new Keybind(NAME, "Flip");
            public static readonly Keybind KeepExisting = new Keybind(NAME, "KeepExisting");
        }

        public static class Erase
        {
            const string NAME = "Erase";
            public static readonly Keybind FirstCorner = new Keybind(NAME, "FirstCorner");
            public static readonly Keybind SecondCorner = new Keybind(NAME, "SecondCorner");
            /// <summary>With no selection: erases the blocks connected to the aimed one.</summary>
            public static readonly Keybind EraseConnected = new Keybind(NAME, "EraseConnected");
            public static readonly Keybind GrowSelection = new Keybind(NAME, "GrowSelection");
        }

        public static class Extrude
        {
            const string NAME = "Extrude";
            public static readonly Keybind ExtrudeFace = new Keybind(NAME, "Extrude");
            public static readonly Keybind IntrudeFace = new Keybind(NAME, "Intrude");
            public static readonly Keybind MaxBlocks = new Keybind(NAME, "MaxBlocks");
            public static readonly Keybind MaxBlocksBy10 = new Keybind(NAME, "MaxBlocksBy10");
            public static readonly Keybind MaxBlocksBy100 = new Keybind(NAME, "MaxBlocksBy100");
            public static readonly Keybind MaxBlocksBy1000 = new Keybind(NAME, "MaxBlocksBy1000");
        }

        public static class Link
        {
            const string NAME = "Link";
            public static readonly Keybind Pick = new Keybind(NAME, "Pick");
            public static readonly Keybind Unlink = new Keybind(NAME, "Unlink");
        }

        public static class ReplaceDrag
        {
            const string NAME = "ReplaceDrag";
            public static readonly Keybind Cancel = new Keybind(NAME, "Cancel");
            public static readonly Keybind CycleVariant = new Keybind(NAME, "CycleVariant");
            /// <summary>Held on release: the blocks of its type connected to it too.</summary>
            public static readonly Keybind Connected = new Keybind(NAME, "Connected");
            /// <summary>Held on release: every block of its type on the grid.</summary>
            public static readonly Keybind WholeGrid = new Keybind(NAME, "WholeGrid");
        }

        public static class PaintDrag
        {
            const string NAME = "PaintDrag";
            public static readonly Keybind Cancel = new Keybind(NAME, "Cancel");
            public static readonly Keybind Connected = new Keybind(NAME, "Connected");
            public static readonly Keybind SameColor = new Keybind(NAME, "SameColor");
            public static readonly Keybind WholeGrid = new Keybind(NAME, "WholeGrid");
        }

        public static class BuilderAssist
        {
            const string NAME = "BuilderAssist";
            public static readonly Keybind Tinker = new Keybind(NAME, "Tinker");
            public static readonly Keybind AngelDistance = new Keybind(NAME, "AngelDistance");
        }
    }

    [XmlRoot("Keybinds")]
    public sealed class KeybindFile
    {
        [XmlElement("Context")]
        public List<KeybindContext> Contexts { get; set; } = new List<KeybindContext>();

        [XmlElement("ModOverride")]
        public List<KeybindModOverride> ModOverrides { get; set; } = new List<KeybindModOverride>();
    }

    public sealed class KeybindModOverride
    {
        /// <summary>Workshop ids, comma separated: the override applies when any of them is loaded.</summary>
        [XmlAttribute]
        public string Mods { get; set; }

        [XmlElement("Context")]
        public List<KeybindContext> Contexts { get; set; } = new List<KeybindContext>();
    }

    public sealed class KeybindContext
    {
        [XmlAttribute]
        public string Name { get; set; }

        [XmlElement("Bind")]
        public List<KeybindEntry> Binds { get; set; } = new List<KeybindEntry>();
    }

    public sealed class KeybindEntry
    {
        [XmlAttribute]
        public string Action { get; set; }

        /// <summary>Chords, comma separated ("Ctrl+Y, Ctrl+Shift+Z"); empty unbinds the action.</summary>
        [XmlAttribute]
        public string Keys { get; set; }

        /// <summary>The config screen's name for a dynamic action (<see cref="Keybinds.AddDynamic"/>); not saved.</summary>
        [XmlIgnore]
        public string Label { get; set; }
    }
}
