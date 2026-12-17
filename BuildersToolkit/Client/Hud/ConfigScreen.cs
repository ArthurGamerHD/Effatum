using System;
using System.Collections.Generic;
using Acrux.Controls;
using Acrux.Core;
using Acrux.Core.Input;
using Acrux.Core.Invalidation;
using Acrux.ScreenSpace;
using Acrux.Styling;
using BuildersToolkit.Client.Keybinding;
using BuildersToolkit.Client.View;
using BuildersToolkit.Client.ViewModel;
using Sandbox.ModAPI;
using VRage.Input;
using VRageMath;
using GuiHost = Acrux.Gui;
using MessageBoxResult = Acrux.Controls.MessageBoxResult;

namespace BuildersToolkit.Client.Hud
{
    /// <summary>
    /// The config screen, opened from the build modes' config button: <see cref="ConfigView"/> on the game's screen
    /// stack, in the Space Engineers theme, laid out as the game's Keyboard &amp; Mouse options. A keybind button opens
    /// the game's SELECT CONTROL box, which takes the next chord (a key, mouse button or the wheel, with the modifiers
    /// held, or modifiers alone) into its slot; a right click on it asks, then clears that slot. Changes are kept on OK only.
    /// </summary>
    public sealed class ConfigScreen : MyModScreen
    {
        static readonly MyKeys[] MouseButtons =
            { MyKeys.LeftButton, MyKeys.RightButton, MyKeys.MiddleButton, MyKeys.ExtraButton1, MyKeys.ExtraButton2 };

        static ConfigScreen _shown;

        readonly GuiHost _gui = GuiHost.PrepareRender(new ScreenSpaceRenderer());
        readonly List<KeybindRowViewModel> _rows = new List<KeybindRowViewModel>();
        readonly List<MyKeys> _pressed = new List<MyKeys>();
        VisualTree _tree;
        ConfigView _root;
        bool _closing;
        bool _keep;
        List<KeybindContext> _saved;

        KeybindRowViewModel _capturing;
        int _captureSlot;
        bool _captureStarted;
        Modifiers _captureModifiers;
        MyKeys _captureKey;

        ConfigScreen()
            : base("BuildersToolkit Config", new Vector2(0.5f, 0.5f), new Vector2(1f, 1f), Vector4.Zero)
        {
            CloseButtonEnabled = false;
            CloseOnEscape = false;
            EnabledBackgroundFade = true;
            PausesGameInSinglePlayer = false;
        }

        /// <summary>The screen is open: the HUD's own keys are held off, so a chord being captured does nothing else.</summary>
        public static bool IsShown => _shown != null && _shown.IsOpen;

        public static void Show()
        {
            if (IsShown)
                return;
            _shown = new ConfigScreen();
            _shown.Open();
        }

        public static void Unload()
        {
            if (IsShown)
                _shown.CloseNow();
            _shown = null;
        }

        protected override void OnOpened()
        {
            _closing = false;
            _keep = false;
            _saved = Keybinds.CopyUserKeys();
            var groups = new List<KeybindGroupViewModel>();
            foreach (KeybindContext context in Keybinds.Contexts)
            {
                if (context?.Binds == null || string.IsNullOrEmpty(context.Name))
                    continue;
                var rows = new List<KeybindRowViewModel>();
                foreach (KeybindEntry entry in context.Binds)
                {
                    if (entry == null || string.IsNullOrEmpty(entry.Action))
                        continue;
                    var row = new KeybindRowViewModel(context.Name, entry.Action, entry.Label, BeginCapture);
                    rows.Add(row);
                    _rows.Add(row);
                }
                groups.Add(new KeybindGroupViewModel(KeybindRowViewModel.Words(context.Name), rows));
            }
            RefreshRows();

            _root = new ConfigView
            {
                DataContext = new ConfigViewModel(groups, Ok, Close, ConfirmResetAll),
                CloseOnEscape = false,
                Platform = HostedWindowPlatform.Instance
            };
            _root.Closed += () =>
            {
                if (!_closing)
                    Close();
            };
            _tree = _gui.CreateVisualTree(_root);
            _root.Open();
            Layout();
        }

        protected override void OnLayoutChanged()
        {
            Layout();
        }

        protected override void OnHandleInput()
        {
            var input = MyAPIGateway.Input;
            if (input == null)
                return;
            bool confirming = _root != null && _root.ConfirmElement.IsOpen;
            if (_capturing != null && !confirming)
            {
                Capture(input);
                return;
            }
            if (input.IsNewKeyPressed(MyKeys.Escape))
            {
                if (confirming)
                    _root.ConfirmElement.Close(MessageBoxResult.Cancel);
                else if (_root != null && _root.CategoryElement.IsOpen)
                    _root.CategoryElement.Close();
                else
                    Close();
                return;
            }
            KeybindRowViewModel row;
            int slot;
            if (!confirming && input.IsNewRightMousePressed() && TryFindHoveredSlot(out row, out slot))
            {
                ConfirmRemove(row, slot);
                return;
            }
            _tree?.HandleInput(new ScreenSpaceInputSource(input));
        }

        protected override void OnDraw(float transitionAlpha)
        {
            if (_root == null)
                return;
            if ((_root.PendingInvalidation & (UiInvalidation.Measure | UiInvalidation.Arrange)) != 0)
                Layout();
            _tree?.Draw(transitionAlpha);
        }

        protected override void OnClosed(bool isUnloading)
        {
            _closing = true;
            if (!_keep && _saved != null)
                Keybinds.RestoreUserKeys(_saved);
            _saved = null;
            _capturing = null;
            _tree?.ResetInput();
            _root?.Dispose();
            _tree = null;
            _root = null;
            _rows.Clear();
            if (_shown == this)
                _shown = null;
        }

        // A keybind button opens the game's SELECT CONTROL box over the screen until a chord is taken or Esc.
        void BeginCapture(KeybindRowViewModel row, int slot)
        {
            _capturing = row;
            _captureSlot = slot;
            RestartCapture();
            var model = (ConfigViewModel)_root.DataContext;
            model.SelectText = slot == Keybinds.SLOT_MOUSE
                ? "Please click a mouse button"
                : "Please, press and release keys combination";
            model.SelectControl = row.Label;
            model.SelectKeys = "";
            model.IsSelecting = true;
            _tree?.ResetInput();
        }

        void RestartCapture()
        {
            _captureStarted = false;
            _captureKey = MyKeys.None;
            _captureModifiers = Modifiers.None;
        }

        // As MyGuiControlAssignKeyMessageBox: the click that opened the box is let go first, so it is not taken. The
        // mouse column takes the next button (or the wheel) with the modifiers held; a keyboard column shows the
        // chord as it is held and takes it when its key is let go, or modifiers alone once they all are. Esc cancels.
        void Capture(VRage.ModAPI.IMyInput input)
        {
            if (input.IsNewKeyPressed(MyKeys.Escape))
            {
                EndCapture();
                return;
            }
            Modifiers held = Chord.HeldModifiers(input);
            if (!_captureStarted)
            {
                _captureStarted = !input.IsAnyMousePressed() && held == Modifiers.None;
                return;
            }

            if (_captureSlot == Keybinds.SLOT_MOUSE)
            {
                foreach (MyKeys button in MouseButtons)
                {
                    if (IsNewMousePressed(input, button))
                    {
                        Assign(new Chord(button, held));
                        return;
                    }
                }
                if (input.DeltaMouseScrollWheelValue() != 0)
                    Assign(Chord.ForWheel(held));
                else
                    ShowHeld(held == Modifiers.None ? (Chord?)null : Chord.ForModifiers(held));
                return;
            }

            _pressed.Clear();
            input.GetListOfPressedKeys(_pressed);
            if (_captureKey != MyKeys.None)
            {
                if (!_pressed.Contains(_captureKey))
                    Assign(new Chord(_captureKey, _captureModifiers));
                return;
            }
            foreach (MyKeys key in _pressed)
            {
                if (key == MyKeys.None || Chord.IsModifier(key) || IsMouseButton(key) || !input.IsNewKeyPressed(key))
                    continue;
                _captureKey = key;
                _captureModifiers = held;
                ShowHeld(new Chord(key, held));
                return;
            }
            _captureModifiers |= held;
            if (held == Modifiers.None && _captureModifiers != Modifiers.None)
                Assign(Chord.ForModifiers(_captureModifiers));
            else
                ShowHeld(_captureModifiers == Modifiers.None ? (Chord?)null : Chord.ForModifiers(_captureModifiers));
        }

        void ShowHeld(Chord? chord)
        {
            ((ConfigViewModel)_root.DataContext).SelectKeys = chord.HasValue ? chord.Value.ToString() : "";
        }

        // A chord another action of the context has asks first, as the game's CANNOT ASSIGN CONTROL: Yes moves it
        // here, No waits for another chord.
        void Assign(Chord chord)
        {
            KeybindRowViewModel row = _capturing;
            int slot = _captureSlot;
            string other;
            int otherSlot;
            if (!Keybinds.FindCollision(row.Context, row.Action, chord, out other, out otherSlot))
            {
                Keybinds.SetSlot(row.Context, row.Action, slot, chord);
                EndCapture();
                return;
            }
            ShowHeld(chord);
            string text = string.Format(
                "{0} key binding is in collision with {1}. Binding will be removed.\nDo you want to continue?",
                chord, KeybindRowViewModel.Words(other));
            _root.ConfirmElement.Show("CANNOT ASSIGN CONTROL", text, "Yes", MessageBoxResult.Ok, "No",
                MessageBoxResult.Cancel, result =>
                {
                    if (_root == null || _capturing != row)
                        return;
                    if (result == MessageBoxResult.Ok)
                    {
                        Keybinds.SetSlot(row.Context, other, otherSlot, null);
                        Keybinds.SetSlot(row.Context, row.Action, slot, chord);
                        EndCapture();
                        return;
                    }
                    RestartCapture();
                    ShowHeld(null);
                });
        }

        void EndCapture()
        {
            _capturing = null;
            if (_root != null)
                ((ConfigViewModel)_root.DataContext).IsSelecting = false;
            RefreshRows();
            _tree?.ResetInput();
        }

        void Ok()
        {
            _keep = true;
            Close();
        }

        // Right click on a binding, as the game's OnSecondaryControlClick: ask, then clear that slot.
        void ConfirmRemove(KeybindRowViewModel row, int slot)
        {
            _root.ConfirmElement.Show("WARNING", "Are you sure you want remove binding from this control?",
                "Yes", MessageBoxResult.Ok, "No", MessageBoxResult.Cancel, result =>
                {
                    if (result != MessageBoxResult.Ok || _root == null)
                        return;
                    Keybinds.SetSlot(row.Context, row.Action, slot, null);
                    RefreshRows();
                });
        }

        void ConfirmResetAll()
        {
            _root?.ConfirmElement.Show("RESET CONTROLS",
                "Are you sure you want to reset all control bindings to default settings?",
                "Yes", MessageBoxResult.Ok, "No", MessageBoxResult.Cancel, result =>
                {
                    if (result == MessageBoxResult.Ok && _root != null)
                        ResetAll();
                });
        }

        // Buttons take no right click from a mod, so the slot comes from the tree: the keybind button under the
        // pointer, by the command it runs.
        bool TryFindHoveredSlot(out KeybindRowViewModel row, out int slot)
        {
            row = null;
            slot = -1;
            if (_root == null)
                return false;
            VisualElement element = _root;
            while (true)
            {
                var button = element as Button;
                row = button?.DataContext as KeybindRowViewModel;
                if (row != null)
                {
                    if (button.Command == row.CaptureKeyboard1Command)
                        slot = Keybinds.SLOT_KEYBOARD_1;
                    else if (button.Command == row.CaptureKeyboard2Command)
                        slot = Keybinds.SLOT_KEYBOARD_2;
                    else if (button.Command == row.CaptureMouseCommand)
                        slot = Keybinds.SLOT_MOUSE;
                    return slot >= 0;
                }
                VisualElement next = null;
                var children = element.VisualChildren;
                if (children != null)
                    for (int i = children.Count - 1; i >= 0; i--)
                        if (children[i] != null && children[i].IsPointerOver)
                        {
                            next = children[i];
                            break;
                        }
                if (next == null)
                    return false;
                element = next;
            }
        }

        void ResetAll()
        {
            Keybinds.ResetAll();
            RefreshRows();
        }

        void RefreshRows()
        {
            foreach (KeybindRowViewModel row in _rows)
            {
                Chord?[] slots = Keybinds.GetSlots(Keybinds.Lookup(row.Context, row.Action));
                row.Keyboard1Text = SlotText(row, Keybinds.SLOT_KEYBOARD_1, slots);
                row.Keyboard2Text = SlotText(row, Keybinds.SLOT_KEYBOARD_2, slots);
                row.MouseText = SlotText(row, Keybinds.SLOT_MOUSE, slots);
                string defaults = Keybinds.GetDefaultKeys(row.Context, row.Action);
                row.DefaultTip = "Default: " + (defaults.Length > 0 ? defaults : "unbound");
            }
        }

        static string SlotText(KeybindRowViewModel row, int slot, Chord?[] slots)
        {
            return slots[slot].HasValue ? slots[slot].Value.ToString() : "none";
        }

        static bool IsMouseButton(MyKeys key)
        {
            return Array.IndexOf(MouseButtons, key) >= 0;
        }

        static bool IsNewMousePressed(VRage.ModAPI.IMyInput input, MyKeys button)
        {
            switch (button)
            {
                case MyKeys.LeftButton: return input.IsNewLeftMousePressed();
                case MyKeys.RightButton: return input.IsNewRightMousePressed();
                case MyKeys.MiddleButton: return input.IsNewMiddleMousePressed();
                case MyKeys.ExtraButton1: return input.IsNewXButton1MousePressed();
                default: return input.IsNewXButton2MousePressed();
            }
        }

        void Layout()
        {
            if (_root == null)
                return;
            Vector2 offset = Vector2.Zero;
            Vector2 size = Vector2.Zero;
            var camera = MyAPIGateway.Session?.Camera;
            if (camera != null)
            {
                offset = camera.ViewportOffset;
                size = camera.ViewportSize;
            }
            if (size.X <= 0f || size.Y <= 0f)
            {
                RectangleF safe = MyScreenSpace.GetSafeGuiArea();
                offset = new Vector2(safe.X, safe.Y);
                size = new Vector2(safe.Width, safe.Height);
            }
            _tree?.ArrangeViewport(new RectangleF(offset, size), ScreenSpaceScale.For(size));
        }

        // The window is drawn by this screen's own tree: its platform only tracks the open state.
        sealed class HostedWindowPlatform : IWindowPlatform
        {
            public static readonly HostedWindowPlatform Instance = new HostedWindowPlatform();

            public IWindowImpl CreateWindowImpl(Window window)
            {
                return new HostedWindowImpl();
            }

            sealed class HostedWindowImpl : IWindowImpl
            {
                public bool IsOpen { get; private set; }
                public void Open() { IsOpen = true; }
                public void Close() { IsOpen = false; }
                public void BindOpen(Key key) { }
                public bool UnbindOpen(Key key) { return false; }
                public void Dispose() { IsOpen = false; }
            }
        }
    }
}
