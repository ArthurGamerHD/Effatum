using System;
using System.Collections.Generic;
using Acrux.Controls;
using Acrux.Core;
using Acrux.Core.Input;
using Acrux.Core.Invalidation;
using Acrux.ScreenSpace;
using Acrux.Styling;
using Adk.Utils;
using BuildersToolkit.Client.Keybinding;
using BuildersToolkit.Client.View;
using BuildersToolkit.Client.ViewModel;
using Sandbox.ModAPI;
using VRage.Input;
using VRage.Utils;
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
        const string STYLE_SOURCE = "/Data/Gui/Styles/BuildersToolkit/Config.xaml";

        // MyGuiScreenOptionsMouseKeyboard's numbers, in the game's normalized GUI units: X across a 4:3 GUI as wide as
        // 4/3 of the screen's height (1440 px at 1080p), Y down the height (1080 px). Sizes from GUI_OPTIMAL_SIZE
        // (1600 x 1200) pixels are 0.9 of a 1080p pixel.
        const float GUI_X_PIXELS = 1440f;
        const float GUI_Y_PIXELS = 1080f;
        const float OPTIMAL_TO_PIXELS = 0.9f;
        const float SCREEN_WIDTH = 2925f / 4095f;
        const float SCREEN_HEIGHT = 0.9465649f;
        const float CAPTION_Y = 0.05f + 0.003f;
        const float CLOSE_OFFSET_X = 0.013f;
        const float CLOSE_OFFSET_Y = 0.015f;
        const float CLOSE_WIDTH_OPTIMAL = 34f;
        const float CLOSE_HEIGHT_OPTIMAL = 31f;
        const float SEPARATOR_WIDTH = 0.84f;
        const float TOP_SEPARATOR_Y = 0.075f;
        const float MIDDLE_SEPARATOR_Y = 0.144f;
        const float BOTTOM_SEPARATOR_FROM_BOTTOM = 0.123f;
        // button_default.dds, 281 x 62: Default as is, ComboBoxButton x 0.78, ControlSetting x (0.75, 0.8).
        const float BUTTON_WIDTH_OPTIMAL = 281f;
        const float BUTTON_HEIGHT_OPTIMAL = 62f;
        const float DEFAULTS_SCALE = 0.78f;
        const float DEFAULTS_RIGHT = 0.845f / 2f;
        const float DEFAULTS_Y = 0.113f;
        const float CATEGORY_WIDTH = 0.625f;
        const float CATEGORY_HEIGHT_OPTIMAL = 48f;
        const float CATEGORY_GAP = 0.009f;
        const float CATEGORY_Y = 0.11f;
        const float CONTROLS_MARGIN_X = 90f / 1600f;
        const float CONTROLS_TOP = 90f / 1200f + 0.05f;
        const float CONTROLS_RIGHT_SHIFT_X = 0.146f;
        const float CONTROLS_RIGHT_SHIFT_Y = 0.01f;
        const float CONTROLS_DELTA = 0.0525f;
        const float ROW_STEP = 0.85f;
        const float COLUMN_SHIFT = 0.265f;
        const float BUTTON_SHIFT_Y = 0.015f;
        const float LABEL_SHIFT_Y = 0.03f;
        const float CELL_WIDTH_SCALE = 0.75f;
        const float CELL_HEIGHT_SCALE = 0.8f;
        const float COLUMN_SPACING = 1.05f;
        const float DIALOG_BUTTONS_FROM_BOTTOM = 54f / 1200f;
        const float DIALOG_BUTTON_GAP = 25f / 1600f;
        // The SELECT CONTROL box: message_background_blue.dds (1343 x 321, padding 25 down) with the caption 0.019 into
        // it, a separator 0.072 from its top, the text 0.013 above its centre, then the action's name, the chord,
        // a separator and the Esc line 0.015, 0.04, 0.075 and 0.1 below the centre.
        const float SELECT_WIDTH_OPTIMAL = 1343f;
        const float SELECT_HEIGHT_OPTIMAL = 321f;
        const float SELECT_PADDING_Y_OPTIMAL = 25f;
        const float SELECT_CAPTION_Y = 0.019f;
        const float SELECT_SEPARATOR_Y = 0.072f;
        const float SELECT_SEPARATOR_WIDTH = 0.691f;
        const float SELECT_TEXT_Y = -0.013f;
        const float SELECT_NAME_Y = 0.015f;
        const float SELECT_KEYS_Y = 0.04f;
        const float SELECT_BOTTOM_SEPARATOR_Y = 0.075f;
        const float SELECT_ESCAPE_Y = 0.1f;
        const float SELECT_NAME_SCALE = 0.9f;
        const float TEXT_SCALE = 0.8f;
        const float SMALL_TEXT_SCALE = 0.7f;
        // MyToolTips: text at 0.7, padded (0.005, 0.002). Its TOOL_TIP_RELATIVE_DEFAULT_POSITION from the pointer,
        // (0.025, 0.03), is ConfigView's ToolTip offsets at 1080p: attached properties take no resource.
        const float TIP_TEXT_SCALE = 0.7f;
        const float TIP_PADDING_X = 0.005f;
        const float TIP_PADDING_Y = 0.002f;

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
        float _scale = -1f;
        float _columnWidth;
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
                Platform = HostedWindowPlatform.Instance,
                Styles = LoadStyles()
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

        static StyleSheet LoadStyles()
        {
            try
            {
                return StyleSheet.LoadFromSource(STYLE_SOURCE, new ResourceDictionary());
            }
            catch (Exception e)
            {
                LogHelper.Log(MyLogSeverity.Error, "BuildersToolkit: could not load " + STYLE_SOURCE + ": " + e.Message);
                return StyleSheet.Empty;
            }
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

        // Buttons take no right click from a mod, so the slot comes from the tree: the deepest element under the
        // pointer, inside a row (its template root is the outermost element with the row as DataContext), whose
        // centre falls in one of the three cell columns at the row's right.
        bool TryFindHoveredSlot(out KeybindRowViewModel row, out int slot)
        {
            row = null;
            slot = -1;
            if (_root == null || _columnWidth <= 0f)
                return false;
            VisualElement element = _root;
            VisualElement rowRoot = null;
            while (true)
            {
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
                    break;
                element = next;
                if (rowRoot == null && element.DataContext is KeybindRowViewModel)
                    rowRoot = element;
            }
            row = element.DataContext as KeybindRowViewModel;
            if (row == null || rowRoot == null || element == rowRoot || element.Bounds.Width > _columnWidth)
                return false;
            float cellsLeft = rowRoot.Bounds.Right - 3f * _columnWidth;
            slot = (int)Math.Floor((element.Bounds.Center.X - cellsLeft) / _columnWidth);
            return slot >= 0 && slot < Keybinds.SLOT_COUNT;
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

        // The game's screen size at 1080p, scaled with the screen and shrunk only when the screen cannot hold it.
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
            var bounds = new RectangleF(offset, size);

            float screenScale = Math.Max(0.01f, bounds.Height / GUI_Y_PIXELS);
            float fit = Math.Min(1f, Math.Min(
                Math.Max(320f, bounds.Width - 32f) / (SCREEN_WIDTH * GUI_X_PIXELS * screenScale),
                Math.Max(320f, bounds.Height - 32f) / (SCREEN_HEIGHT * GUI_Y_PIXELS * screenScale)));
            float s = screenScale * Math.Max(0.01f, fit);
            float gx = GUI_X_PIXELS * s;
            float gy = GUI_Y_PIXELS * s;
            float px = OPTIMAL_TO_PIXELS * s;
            float width = SCREEN_WIDTH * gx;
            float height = SCREEN_HEIGHT * gy;

            _root.Width = width;
            _root.Height = height;
            _root.Padding = Vector4.Zero;
            _root.LayoutElement.Height = height;

            // Centred on CAPTION_Y: the caption's slot runs from the top to twice that.
            _root.CaptionElement.VerticalAlignment = VerticalAlignment.Center;
            _root.CaptionElement.Margin = new Vector4(0f, 0f, 0f, height - 2f * CAPTION_Y * gy);
            // The close button's right-top corner sits on the screen's, moved by CloseButtonOffset.
            _root.CloseElement.Width = CLOSE_WIDTH_OPTIMAL * px;
            _root.CloseElement.Height = CLOSE_HEIGHT_OPTIMAL * px;
            _root.CloseElement.Margin = new Vector4(0f, CLOSE_OFFSET_Y * gy, CLOSE_OFFSET_X * gx, 0f);

            float separatorLeft = width * (1f - SEPARATOR_WIDTH) / 2f;
            float separatorWidth = width * SEPARATOR_WIDTH;
            float bottomSeparator = height - BOTTOM_SEPARATOR_FROM_BOTTOM * gy;
            Place(_root.TopSeparatorElement, separatorLeft, TOP_SEPARATOR_Y * gy, separatorWidth, float.NaN);
            Place(_root.MiddleSeparatorElement, separatorLeft, MIDDLE_SEPARATOR_Y * gy, separatorWidth, float.NaN);
            Place(_root.BottomSeparatorElement, separatorLeft, bottomSeparator, separatorWidth, float.NaN);

            // Defaults ends at 0.845 of the width from the centre; the combo box is centred left of it.
            float defaultsWidth = BUTTON_WIDTH_OPTIMAL * DEFAULTS_SCALE * px;
            float defaultsHeight = BUTTON_HEIGHT_OPTIMAL * DEFAULTS_SCALE * px;
            float defaultsRight = width / 2f + SCREEN_WIDTH * DEFAULTS_RIGHT * gx;
            Place(_root.DefaultsElement, defaultsRight - defaultsWidth, DEFAULTS_Y * gy - defaultsHeight / 2f,
                defaultsWidth, defaultsHeight);
            float categoryWidth = SCREEN_WIDTH * CATEGORY_WIDTH * gx;
            float categoryHeight = CATEGORY_HEIGHT_OPTIMAL * px;
            float categoryCenter = width / 2f - defaultsWidth / 2f - CATEGORY_GAP * gx;
            Place(_root.CategoryElement, categoryCenter - categoryWidth / 2f, CATEGORY_Y * gy - categoryHeight / 2f,
                categoryWidth, categoryHeight);

            // The labels start at the left controls origin; the three columns are num3 wide, the first centred
            // num3 / 2 - 0.265 right of the right origin moved in by 0.146.
            float cellWidth = BUTTON_WIDTH_OPTIMAL * CELL_WIDTH_SCALE * px;
            float cellHeight = BUTTON_HEIGHT_OPTIMAL * CELL_HEIGHT_SCALE * px;
            float column = COLUMN_SPACING * BUTTON_WIDTH_OPTIMAL * CELL_WIDTH_SCALE / 1600f * gx;
            float labelsLeft = CONTROLS_MARGIN_X * gx;
            float rightOrigin = width - (CONTROLS_MARGIN_X + CONTROLS_RIGHT_SHIFT_X) * gx;
            float columnsLeft = rightOrigin - COLUMN_SHIFT * gx;
            float tableWidth = columnsLeft + 3f * column - labelsLeft;
            float controlsTop = (CONTROLS_TOP - CONTROLS_RIGHT_SHIFT_Y) * gy;
            Place(_root.ColumnsElement, labelsLeft, controlsTop + (CONTROLS_DELTA - BUTTON_SHIFT_Y) * gy, tableWidth,
                float.NaN);
            float rowHeight = ROW_STEP * CONTROLS_DELTA * gy;
            float firstRowCenter = controlsTop + (2f * CONTROLS_DELTA - BUTTON_SHIFT_Y) * gy;
            float rowsTop = firstRowCenter - rowHeight / 2f;
            Place(_root.ScrollerElement, labelsLeft, rowsTop, tableWidth, bottomSeparator - rowsTop);
            _columnWidth = column;
            _root.ScrollerElement.WheelStep = rowHeight;

            // OK and Cancel stand 25 px either side of the centre, their bottoms 54 px over the screen's.
            float dialogWidth = BUTTON_WIDTH_OPTIMAL * px;
            float dialogHeight = BUTTON_HEIGHT_OPTIMAL * px;
            float dialogTop = height - DIALOG_BUTTONS_FROM_BOTTOM * gy - dialogHeight;
            float dialogGap = DIALOG_BUTTON_GAP * gx;
            Place(_root.OkElement, width / 2f - dialogGap - dialogWidth, dialogTop, dialogWidth, dialogHeight);
            Place(_root.CancelElement, width / 2f + dialogGap, dialogTop, dialogWidth, dialogHeight);

            // The fade covers the whole screen, past the window.
            float outsideX = Math.Max(0f, (bounds.Width - width) / 2f);
            float outsideY = Math.Max(0f, (bounds.Height - height) / 2f);
            _root.SelectOverlayElement.Margin = new Vector4(-outsideX, -outsideY, -outsideX, -outsideY);
            float boxWidth = SELECT_WIDTH_OPTIMAL * px;
            float boxHeight = SELECT_HEIGHT_OPTIMAL * px;
            float boxCenter = boxHeight / 2f;
            float selectSeparator = SELECT_SEPARATOR_WIDTH * boxWidth;
            _root.SelectBoxElement.Width = boxWidth;
            _root.SelectBoxElement.Height = boxHeight;
            _root.SelectCaptionElement.Margin =
                new Vector4(0f, SELECT_PADDING_Y_OPTIMAL * px + SELECT_CAPTION_Y * gy, 0f, 0f);
            _root.SelectTopSeparatorElement.Width = selectSeparator;
            _root.SelectTopSeparatorElement.Margin = new Vector4(0f, SELECT_SEPARATOR_Y * gy, 0f, 0f);
            _root.SelectBottomSeparatorElement.Width = selectSeparator;
            _root.SelectBottomSeparatorElement.Margin =
                new Vector4(0f, boxCenter + SELECT_BOTTOM_SEPARATOR_Y * gy, 0f, 0f);
            CenterAt(_root.SelectMessageElement, boxCenter + SELECT_TEXT_Y * gy, boxHeight);
            CenterAt(_root.SelectNameElement, boxCenter + SELECT_NAME_Y * gy, boxHeight);
            CenterAt(_root.SelectKeysElement, boxCenter + SELECT_KEYS_Y * gy, boxHeight);
            CenterAt(_root.SelectEscapeElement, boxCenter + SELECT_ESCAPE_Y * gy, boxHeight);

            if (s != _scale)
            {
                _scale = s;
                // Labels hang off the left origin, the buttons off the right one, which is CONTROLS_RIGHT_SHIFT_Y
                // higher: the label's centre ends 0.005 above the buttons'.
                float labelLift = 2f * (LABEL_SHIFT_Y - BUTTON_SHIFT_Y - CONTROLS_RIGHT_SHIFT_Y) * gy;
                float cellGap = (column - cellWidth) / 2f;
                var resources = _root.Resources;
                resources.Add("configText", TEXT_SCALE * s);
                resources.Add("configSmallText", SMALL_TEXT_SCALE * s);
                resources.Add("selectNameText", SELECT_NAME_SCALE * s);
                resources.Add("configColumnWidth", column);
                resources.Add("configRowHeight", rowHeight);
                resources.Add("configLabelMargin", new Vector4(0f, 0f, 0f, labelLift));
                resources.Add("configCellWidth", cellWidth);
                resources.Add("configCellHeight", cellHeight);
                resources.Add("configCellMargin", new Vector4(cellGap, 0f, cellGap, 0f));
                resources.Add("tipTextScale", TIP_TEXT_SCALE * s);
                resources.Add("tipPadding", new Vector4(TIP_PADDING_X * gx, TIP_PADDING_Y * gy,
                    TIP_PADDING_X * gx, TIP_PADDING_Y * gy));
                resources.Add("tipMaxWidth", gx);
            }
            _root.Arrange(bounds);
        }

        // Top-left aligned parts are placed by their margin; NaN keeps the size the style gives.
        static void Place(Control element, float left, float top, float width, float height)
        {
            element.Margin = new Vector4(left, top, 0f, 0f);
            if (!float.IsNaN(width))
                element.Width = width;
            if (!float.IsNaN(height))
                element.Height = height;
        }

        // Centres the element's slot on y, from the top of a parent of the given height.
        static void CenterAt(FrameworkElement element, float y, float parentHeight)
        {
            element.VerticalAlignment = VerticalAlignment.Center;
            float spare = parentHeight - 2f * y;
            element.Margin = spare >= 0f ? new Vector4(0f, 0f, 0f, spare) : new Vector4(0f, -spare, 0f, 0f);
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
