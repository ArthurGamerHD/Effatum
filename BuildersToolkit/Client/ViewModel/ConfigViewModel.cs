using System;
using System.Collections.Generic;
using Acrux.Core.Input;
using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel
{
    /// <summary>
    /// The config screen (<see cref="View.ConfigView"/>), as the game's Keyboard &amp; Mouse options: a combo box picks
    /// one context of Data/Keybinds.xml, whose actions are listed below it. Changes are saved to Settings.xml as they
    /// are made, and put back on Cancel.
    /// </summary>
    public sealed partial class ConfigViewModel : ObservableObject
    {
        public ConfigViewModel(IReadOnlyList<KeybindGroupViewModel> groups, Action ok, Action cancel, Action defaults)
        {
            Groups = groups;
            var names = new List<string>();
            foreach (KeybindGroupViewModel group in groups)
                names.Add(group.Heading);
            CategoryOptions = names;
            OkCommand = new DelegateCommand(_ => ok());
            CancelCommand = new DelegateCommand(_ => cancel());
            DefaultsCommand = new DelegateCommand(_ => defaults());
            Select(0);
        }

        [PreviewWith(1)]
        public IReadOnlyList<KeybindGroupViewModel> Groups { get; }

        [PreviewWith("Placement")]
        public IReadOnlyList<string> CategoryOptions { get; }

        /// <summary>Keeps the changes and closes.</summary>
        public ICommand OkCommand { get; }

        /// <summary>Puts the keybinds back as they were when the screen opened, and closes (also the close button).</summary>
        public ICommand CancelCommand { get; }

        /// <summary>Asks, then puts every keybind back to its default; kept only on OK.</summary>
        public ICommand DefaultsCommand { get; }

        /// <summary>The game's SELECT CONTROL box is up, waiting for a chord.</summary>
        [PreviewWith(false)] [ObservableProperty]
        bool _isSelecting;

        /// <summary>AssignControlKeyboard or AssignControlMouse: what the box waits for.</summary>
        [PreviewWith("Please, press and release keys combination")] [ObservableProperty]
        string _selectText = "";

        /// <summary>The action being bound.</summary>
        [PreviewWith("Resize Selection")] [ObservableProperty]
        string _selectControl = "";

        /// <summary>The chord held so far.</summary>
        [PreviewWith("Ctrl+R")] [ObservableProperty]
        string _selectKeys = "";

        int _categoryIndex = -1;

        /// <summary>The combo box's choice: only that context's actions are shown.</summary>
        public int CategoryIndex
        {
            get { return _categoryIndex; }
            set { Select(value); }
        }

        void Select(int index)
        {
            if (index < 0 || index >= Groups.Count || index == _categoryIndex)
                return;
            _categoryIndex = index;
            for (int i = 0; i < Groups.Count; i++)
                Groups[i].IsSelected = i == index;
            RaisePropertyChanged<int>(nameof(CategoryIndex));
        }
    }

    /// <summary>One context of Data/Keybinds.xml: a heading and its actions.</summary>
    public sealed partial class KeybindGroupViewModel : ObservableObject
    {
        public KeybindGroupViewModel(string heading, IReadOnlyList<KeybindRowViewModel> rows)
        {
            _heading = heading;
            Rows = rows;
        }

        [PreviewWith("Placement")] [ObservableProperty]
        string _heading;

        [PreviewWith(true)] [ObservableProperty]
        bool _isSelected;

        [PreviewWith(10)]
        public IReadOnlyList<KeybindRowViewModel> Rows { get; }
    }

    /// <summary>
    /// One action, as a row of the game's controls screen: its name, then two keyboard chords and one mouse chord. A
    /// cell's button takes the next chord pressed in its place; a right click on it clears it.
    /// </summary>
    public sealed partial class KeybindRowViewModel : ObservableObject
    {
        /// <param name="label">The action's name on screen; its words when null.</param>
        /// <param name="capture">Takes the next chord into the given slot.</param>
        /// <param name="clear">Clears the given slot.</param>
        public KeybindRowViewModel(string context, string action, string label,
            Action<KeybindRowViewModel, int> capture, Action<KeybindRowViewModel, int> clear)
        {
            Context = context;
            Action = action;
            _label = label ?? Words(action);
            CaptureKeyboard1Command = new DelegateCommand(_ => capture(this, 0));
            CaptureKeyboard2Command = new DelegateCommand(_ => capture(this, 1));
            CaptureMouseCommand = new DelegateCommand(_ => capture(this, 2));
            ClearKeyboard1 = () => clear(this, 0);
            ClearKeyboard2 = () => clear(this, 1);
            ClearMouse = () => clear(this, 2);
        }

        public string Context { get; }

        public string Action { get; }

        public ICommand CaptureKeyboard1Command { get; }

        public ICommand CaptureKeyboard2Command { get; }

        public ICommand CaptureMouseCommand { get; }

        // A right click on a cell (ContextRequested, which takes an Action).
        public Action ClearKeyboard1 { get; }

        public Action ClearKeyboard2 { get; }

        public Action ClearMouse { get; }

        [PreviewWith("Cancel", "Confirm", "Move To", "Nudge", "Resize Selection", "Grow Selection", "Move Selection",
            "Rotate", "Flip", "Keep Existing")]
        [ObservableProperty]
        string _label;

        [PreviewWith("none", "none", "none", "none", "none", "none", "none", "Ctrl+R", "Ctrl+F", "Ctrl+O")]
        [ObservableProperty]
        string _keyboard1Text = "";

        [PreviewWith("none")] [ObservableProperty]
        string _keyboard2Text = "";

        [PreviewWith("Left Click", "Right Click", "Middle Click", "Scroll", "Shift+Scroll", "Ctrl+Shift+Scroll",
            "Ctrl+Scroll", "none", "none", "none")]
        [ObservableProperty]
        string _mouseText = "";

        [PreviewWith("Default: Shift+Scroll")] [ObservableProperty]
        string _defaultTip = "";

        // "MaxBlocksBy10" reads "Max Blocks By 10".
        public static string Words(string name)
        {
            var text = new System.Text.StringBuilder(name.Length + 8);
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (i > 0)
                {
                    char previous = name[i - 1];
                    bool upper = char.IsUpper(c) && !char.IsUpper(previous);
                    bool digit = char.IsDigit(c) && !char.IsDigit(previous);
                    if (upper || digit)
                        text.Append(' ');
                }
                text.Append(c);
            }
            return text.ToString();
        }
    }
}
