using Sandbox.Game;
using BuildersToolkit.Client.Keybinding;
using BuildersToolkit.Client.Building;
using System;
using System.Collections.Generic;
using Acrux.Core;
using Acrux.ScreenSpace;
using BuildersToolkit.Client.Networking;
using BuildersToolkit.Client.Tools;
using BuildersToolkit.Client.View;
using BuildersToolkit.Client.ViewModel;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRageMath;
using GuiHost = Acrux.Gui;

namespace BuildersToolkit.Client.Hud
{
    /// <summary>
    /// The toolkit's screen-space HUD, shown only while the player is creative: its toolbar slot left of vanilla slot
    /// "1", the tool picker, the option buttons and the active tool's hints. Create only once Acrux is connected.
    /// </summary>
    public sealed class HudOverlay : IDisposable
    {
        // Gap between our slot's right edge and vanilla slot "1" at 1080p; scales with the screen height like the GUI.
        const float SLOT_GAP_PX = 46f;
        const float PICKER_GAP_PX = 8f;
        const float PICKER_SPACING_PX = 2f;

        const float PICKED_NAME_GAP_PX = 8f;
        const float REFERENCE_HEIGHT = 1080f;

        const int SIMPLE_ROWS = 8;
        const float SIMPLE_TOP_PX = 70f;
        const float HINT_ICON_PX = 27f;
        const float HINT_SPACING_PX = 2f;

        // The tool panel, as vanilla's context help (MyGuiScreenHudSpace places it, MyGuiControlContextHelp lays it
        // out): right-aligned at 99% of the screen width, its top at 28% of the height. Its normalized sizes are in
        // pixels at 1080p x * 1440 and y * 1080, the GUI's 4:3 safe area.
        const float PANEL_RIGHT = 0.01f;
        const float PANEL_TOP = 0.28f;
        const float GUI_WIDTH_PX = 1440f;
        const float PANEL_WIDTH = 0.225f;
        const float PANEL_HEIGHT = 0.32f;
        // The icon at (0.005, 0.005), 0.066 tall and 0.75 of that wide in normalized units: square on screen.
        const float PANEL_ICON_OFFSET = 0.005f;
        const float PANEL_ICON_SIZE = 0.066f;
        // The title band under the icon ends 0.003 lower; the name starts 0.06 in, centred 0.022 under the icon's top.
        const float PANEL_HEADER_EXTRA = 0.003f;
        const float PANEL_TITLE_LEFT = 0.06f;
        const float PANEL_TITLE_CENTER = 0.022f;
        // The help text 0.01 inside and under the title band; vanilla text scales and opacity.
        const float PANEL_TEXT_INSET = 0.01f;
        const float PANEL_TITLE_SCALE = 0.81f;
        const float PANEL_TEXT_SCALE = 0.68f;
        const float PANEL_BACKGROUND_ALPHA = 0.9f;
        const string PANEL_FONT = "Blue";

        const float OPTIONS_HEIGHT_PX = 24f;
        const float OPTIONS_GAP_PX = 4f;
        const float OPTIONS_BUTTON_GAP_PX = 4f;
        const float OPTIONS_TEXT_SCALE = 0.55f;
        const float MODES_BUTTON_PX = 32f;
        const float MODES_ICON_INSET_PX = 4f;
        // MyToolTips: text at 0.7, padded (0.005, 0.002) of the 1440 x 1080 GUI.
        const float TIP_TEXT_SCALE = 0.7f;
        const float TIP_PADDING_X_PX = 7.2f;
        const float TIP_PADDING_Y_PX = 2.16f;
        const float TIP_MAX_WIDTH_PX = 400f;
        const string CURSOR_OWNER = "BuildersToolkit.HudOverlay";

        readonly GuiHost _gui = GuiHost.PrepareRender(new ScreenSpaceRenderer(MyScreenSpaceLayer.BelowHud));
        readonly ToolRegistry _tools;
        readonly ToolbarReplaceDrag _replaceDrag = new ToolbarReplaceDrag();
        readonly ColorPickerPaintDrag _paintDrag = new ColorPickerPaintDrag();
        readonly ToolbarSlotSelection _selection;
        readonly List<ToolPickerItemViewModel> _items = new List<ToolPickerItemViewModel>();
        readonly ToolbarSlotViewModel _model;
        // The tree's root, arranged over the whole viewport whatever its own size and alignment.
        readonly HudView _view;
        readonly HudViewModel _hud;
        readonly ToolOptionsViewModel _optionsModel;
        readonly BuildModesViewModel _modesModel;
        readonly BuilderAssist _builderAssist = new BuilderAssist();
        readonly CopyToast _toast;
        readonly ScreenSpaceInputSource _input = new ScreenSpaceInputSource(MyAPIGateway.Input);
        bool _cursorHeld;
        readonly ToolHintsViewModel _hintsModel;
        readonly List<HintItemViewModel> _simpleRows = new List<HintItemViewModel>();
        readonly System.Text.StringBuilder _helpText = new System.Text.StringBuilder();
        readonly List<ToolHint> _hints = new List<ToolHint>();
        readonly VisualTree _tree;
        float _tipScale = -1f;
        bool _disposed;

        /// <param name="tools">The slot's tools; register them all before creating the overlay.</param>
        public HudOverlay(ToolRegistry tools)
        {
            _tools = tools;
            _selection = new ToolbarSlotSelection(tools);
            RegisterToolKeybinds();
            for (int i = 1; i < tools.Tools.Count; i++)
                _items.Add(new ToolPickerItemViewModel());
            _model = new ToolbarSlotViewModel(_items);

            for (int i = 0; i < SIMPLE_ROWS; i++)
                _simpleRows.Add(new HintItemViewModel());
            _hintsModel = new ToolHintsViewModel(_simpleRows);
            _hud = new HudViewModel(_model, _hintsModel);
            _optionsModel = _hud.Options;
            _modesModel = _hud.Modes;
            _toast = new CopyToast(_hud.Toast);
            _tools.Clipboard.Copied += _toast.Show;
            _view = new HudView { DataContext = _hud };
            _tree = _gui.CreateVisualTree(_view);
        }

        public void HandleInput()
        {
            if (_disposed)
                return;
            if (ConfigScreen.IsShown)
            {
                _selection.CancelPicker();
                UpdateCursor();
                return;
            }
            if (!CreativeState.IsCreative)
                _selection.Clear();
            else if (IsToolbarVisible() && !MyAPIGateway.Gui.ChatEntryVisible)
                _selection.HandleInput();
            else
                _selection.CancelPicker();

            _tools.SetSlotSelected(_selection.IsSelected);
            if (MyAPIGateway.Gui.ActiveGamePlayScreen == null && !MyAPIGateway.Gui.ChatEntryVisible)
            {
                ToolbarPages.HandleInput();
                BlockPicker.HandleInput();
            }
            UpdateCursor();
            _replaceDrag.HandleInput(_cursorHeld, _cursorHeld && _view.IsPointerOver);
            _paintDrag.HandleInput(CreativeState.IsCreative && !MyAPIGateway.Gui.ChatEntryVisible);
            _builderAssist.HandleInput(_cursorHeld);
            if (CreativeState.IsCreative && IsToolbarVisible() && !MyAPIGateway.Gui.ChatEntryVisible &&
                MyAPIGateway.Gui.ActiveGamePlayScreen == null && !MyAPIGateway.Gui.IsCursorVisible)
                KeybindActions.HandleInput();
            HandleSymmetrySwitch();
            if (HandleUndo())
                return;
            if (IsToolbarVisible() && !MyAPIGateway.Gui.ChatEntryVisible && !MyAPIGateway.Gui.IsCursorVisible &&
                !_selection.IsPickerOpen)
                _tools.HandleInput();
        }

        // A "Switch to Tool" keybind per registered tool: selects the toolkit's slot with that tool, as its key does.
        void RegisterToolKeybinds()
        {
            for (int i = 0; i < _tools.Tools.Count; i++)
            {
                int index = i;
                string name = _tools.Tools[i].Name;
                KeybindActions.Register("Tools", "SwitchTo" + name.Replace(" ", ""), "Switch to Tool \"" + name + "\"",
                    () =>
                    {
                        _tools.Select(index);
                        _selection.Select();
                        _tools.SetSlotSelected(true);
                    });
            }
        }

        // The game's USE_SYMMETRY control (N), which MyCubeBuilder.HandleCurrentGridInput only reads with the block
        // placer out over a grid: with our slot selected it toggles the same setting (IMyCubeBuilder.UseSymmetry, saved
        // to the game's config), which the tools mirror their edits by. Not from a seat, as in the game.
        void HandleSymmetrySwitch()
        {
            var input = MyAPIGateway.Input;
            if (input == null || !_selection.IsSelected || MyAPIGateway.CubeBuilder == null ||
                MyAPIGateway.CubeBuilder.IsActivated || !CreativeState.IsCreative || MyAPIGateway.Gui.ChatEntryVisible ||
                MyAPIGateway.Gui.ActiveGamePlayScreen != null || MyAPIGateway.Gui.IsCursorVisible)
                return;
            if (!input.IsNewGameControlPressed(MyControlsSpace.USE_SYMMETRY) ||
                input.IsGameControlPressed(MyControlsSpace.SYMMETRY_SWITCH_MODE) ||
                MyAPIGateway.Session?.ControlledObject is Sandbox.ModAPI.Ingame.IMyShipController)
                return;
            HudSounds.Click();
            MyAPIGateway.CubeBuilder.UseSymmetry = !MyAPIGateway.CubeBuilder.UseSymmetry;
        }

        // Undo takes back this player's last edit, whatever made it: the slot's tools, the drag replace or the build
        // modes, which work with the vanilla placer out. Without a tool out, only when there is something to undo or
        // redo.
        bool HandleUndo()
        {
            // The colour picker is the one screen that still undoes: a paint dragged from it is undone where it was made.
            bool screenFree = VanillaColorPickerLayout.IsOpen ||
                              MyAPIGateway.Gui.ActiveGamePlayScreen == null && !MyAPIGateway.Gui.IsCursorVisible;
            if (!CreativeState.IsCreative || !screenFree || MyAPIGateway.Gui.ChatEntryVisible)
                return false;
            if (Keybinds.Global.Redo.IsNewPressed())
            {
                if (_tools.Active == null && JobClient.RedoCount == 0)
                    return false;
                JobClient.Redo();
                return true;
            }
            if (!Keybinds.Global.Undo.IsNewPressed() || (_tools.Active == null && JobClient.UndoCount == 0))
                return false;
            JobClient.Undo();
            return true;
        }

        // Alt with the slot selected (the picker open) shows the overlay cursor: the mouse stops turning the camera and
        // clicks the option buttons. The tree gets pointer input only then.
        void UpdateCursor()
        {
            bool wanted = _selection.IsPickerOpen && CreativeState.IsCreative && IsToolbarVisible() &&
                          !MyAPIGateway.Gui.IsCursorVisible && !MyAPIGateway.Gui.ChatEntryVisible;
            if (wanted)
            {
                if (!_cursorHeld)
                    OverlayCursor.Acquire(CURSOR_OWNER);
                _cursorHeld = true;
                _tree.HandleInput(_input, false);
            }
            else if (_cursorHeld)
            {
                _cursorHeld = false;
                OverlayCursor.Release(CURSOR_OWNER);
                _tree.ResetInput();
            }
        }

        public void Draw()
        {
            if (_disposed)
                return;
            JobClient.Update();
            _tools.Draw();
            _replaceDrag.Draw();
            _paintDrag.Draw();
            _builderAssist.Draw();
            if (JobClient.IsWaiting && IsToolbarVisible())
                WaitingIndicator.Draw();

            RectangleF viewport = GetViewport();
            bool hudShown = CreativeState.IsCreative && IsToolbarVisible();
            if (viewport.Width > 0f && viewport.Height > 0f)
            {
                float toastScale = viewport.Height / REFERENCE_HEIGHT;
                _toast.Draw(viewport, toastScale, (float)Math.Floor(PANEL_WIDTH * GUI_WIDTH_PX * toastScale),
                    (float)Math.Floor(viewport.Width * PANEL_RIGHT), hudShown);
                _hud.ToastMargin = _toast.Margin;
            }
            if (!hudShown)
            {
                _hintsModel.HasSimple = false;
                _hintsModel.IsPanelShown = false;
                _optionsModel.IsShown = false;
                _modesModel.IsShown = false;
                return;
            }

            RectangleF firstSlot;
            ToolbarSlotStyle slotStyle;
            if (!VanillaToolbarLayout.TryGetFirstSlot(out firstSlot, out slotStyle))
                return;

            if (viewport.Width <= 0f || viewport.Height <= 0f)
                return;

            // Vanilla GUI text and spacing scale with the screen height (1 at 1080p); pixel sprites and text do not.
            float screenScale = viewport.Height / REFERENCE_HEIGHT;
            UpdateSlot(slotStyle, screenScale);
            UpdatePicker(slotStyle, firstSlot.Height, screenScale);
            UpdateHints(slotStyle, screenScale);
            UpdateOptions(viewport, screenScale);

            float gap = (float)Math.Floor(SLOT_GAP_PX * screenScale);
            float slotLeft = firstSlot.X - gap - firstSlot.Width - viewport.X;
            float slotTop = firstSlot.Y - viewport.Y;
            _model.SlotWidth = firstSlot.Width;
            _model.SlotHeight = firstSlot.Height;
            _hud.SlotMargin = new Vector4(slotLeft, slotTop, 0f, 0f);
            _hud.PickerMargin = new Vector4(0f, 0f,
                viewport.Width - (slotLeft + firstSlot.Width),
                viewport.Height - slotTop + (float)Math.Floor(PICKER_GAP_PX * screenScale));
            _hud.SimpleHintsMargin = new Vector4(0f,
                viewport.Height * 0.5f + (float)Math.Floor(SIMPLE_TOP_PX * screenScale), 0f, 0f);
            _hud.PanelMargin = new Vector4(0f, (float)Math.Floor(viewport.Height * PANEL_TOP),
                (float)Math.Floor(viewport.Width * PANEL_RIGHT), 0f);
            _hud.PickedNameMargin = new Vector4(0f, slotTop, viewport.Width - slotLeft +
                                                             (float)Math.Floor(PICKED_NAME_GAP_PX * screenScale), 0f);
            _view.Arrange(viewport);
            _tree.Draw(1f);
        }

        // Vanilla: a selected or blinking slot draws the highlight texture and font; the blink fades its background.
        // While the picker is open the slot keeps the tool it had, highlighted only while the picker's highlight is on it.
        void UpdateSlot(ToolbarSlotStyle style, float screenScale)
        {
            bool highlighted = _selection.IsToolPickerOpen
                ? _selection.PickerIndex == _selection.PickerSlotIndex
                : _selection.IsSelected || _selection.IsBlinking;
            var current = _selection.IsToolPickerOpen ? _tools.Tools[_selection.PickerSlotIndex] : _tools.Current;
            _model.ToolIcon = current != null ? current.Icon : null;
            _model.SlotTexture = highlighted ? style.HighlightTexture : style.Texture;
            _model.SlotOpacity = _selection.BlinkAlpha;
            _model.KeyFont = highlighted ? style.HighlightFont : style.Font;
            _model.KeyTextScale = style.TextScale * screenScale;
        }

        // The rows hold every tool but the slot's, in order, at fixed places; the slot's tool is named beside it. The
        // wheel moves only the highlight (rows or slot), drawn like a selected vanilla slot. Names use the selected
        // item label's scale.
        void UpdatePicker(ToolbarSlotStyle style, float slotSize, float screenScale)
        {
            _model.IsPickerOpen = _selection.IsToolPickerOpen;
            if (!_selection.IsToolPickerOpen)
                return;
            _model.PickerSpacing = Math.Max(1f, (float)Math.Floor(PICKER_SPACING_PX * screenScale));
            float textScale = style.LabelTextScale * screenScale;

            int row = 0;
            var tools = _tools.Tools;
            for (int i = 0; i < tools.Count && row < _items.Count; i++)
            {
                if (i == _selection.PickerSlotIndex)
                    continue;
                bool highlighted = i == _selection.PickerIndex;
                var item = _items[row++];
                item.Name = tools[i].Name;
                item.Icon = tools[i].Icon;
                item.SlotTexture = highlighted ? style.HighlightTexture : style.Texture;
                item.Font = highlighted ? style.HighlightFont : style.Font;
                item.TextScale = textScale;
                item.SlotSize = slotSize;
            }

            _model.PickedName = tools[_selection.PickerSlotIndex].Name;
            _model.PickedFont = _selection.PickerIndex == _selection.PickerSlotIndex ? style.HighlightFont : style.Font;
            _model.PickedTextScale = textScale;
            _model.PickedRowHeight = slotSize;
        }

        void UpdateOptions(RectangleF viewport, float screenScale)
        {
            RectangleF plate, bar;
            // Only while Alt is held (the picker open, with the cursor to click them): they would cover vanilla's
            // rotating wheel and our waiting indicator, which sit in the same place.
            bool shown = VanillaToolbarLayout.TryGetCenterPlate(viewport, out plate, out bar) && _selection.IsPickerOpen;
            _optionsModel.IsShown = shown;
            _modesModel.IsShown = shown;
            if (!shown)
                return;
            _optionsModel.Refresh();
            _modesModel.Refresh();
            float height = (float)Math.Floor(OPTIONS_HEIGHT_PX * screenScale);
            float gap = (float)Math.Floor(OPTIONS_GAP_PX * screenScale);
            float buttonGap = Math.Max(1f, (float)Math.Floor(OPTIONS_BUTTON_GAP_PX * screenScale));
            float barWidth = (float)Math.Floor(bar.Width);
            _optionsModel.RowWidth = barWidth;
            _optionsModel.RowHeight = height;
            _optionsModel.ButtonGap = new Vector4(0f, 0f, buttonGap, 0f);
            _optionsModel.TextScale = OPTIONS_TEXT_SCALE * screenScale;

            float border = Math.Max(1f, (float)Math.Floor(screenScale));
            _modesModel.ButtonSize = (float)Math.Floor(MODES_BUTTON_PX * screenScale);
            _modesModel.ButtonSpacing = buttonGap;
            _modesModel.IconMargin = new Vector4((float)Math.Floor(MODES_ICON_INSET_PX * screenScale));
            _modesModel.BorderThickness = new Vector4(border);

            // Both rows stack up from just above the plate, as wide as the inventory bar.
            _hud.ToolbarRowsWidth = barWidth;
            _hud.ToolbarRowsSpacing = gap;
            _hud.ToolbarRowsMargin = new Vector4((float)Math.Floor(bar.X), 0f, 0f,
                viewport.Height - ((float)Math.Floor(plate.Y) - gap));
            UpdateTipResources(screenScale);
        }

        // Every tooltip reads these from the HUD view through its control. Setting a resource re-styles whatever
        // uses it, so only on a change of scale.
        void UpdateTipResources(float screenScale)
        {
            if (screenScale == _tipScale)
                return;
            _tipScale = screenScale;
            float padX = TIP_PADDING_X_PX * screenScale;
            float padY = TIP_PADDING_Y_PX * screenScale;
            _view.Resources.Add("tipTextScale", TIP_TEXT_SCALE * screenScale);
            _view.Resources.Add("tipPadding", new Vector4(padX, padY, padX, padY));
            _view.Resources.Add("tipMaxWidth", (float)Math.Floor(TIP_MAX_WIDTH_PX * screenScale));
        }

        void UpdateHints(ToolbarSlotStyle style, float screenScale)
        {
            var active = _tools.Active;
            _tools.GetHints(_hints);
            float textScale = style.LabelTextScale * screenScale;
            float iconSize = (float)Math.Floor(HINT_ICON_PX * screenScale);

            int simple = 0;
            _helpText.Clear();
            if (active != null && !string.IsNullOrEmpty(active.Description))
                _helpText.Append(active.Description).Append('\n');
            bool firstLine = true;
            foreach (var hint in _hints)
            {
                if (hint.IsSimple)
                {
                    if (simple < _simpleRows.Count)
                        Fill(_simpleRows[simple++], hint, style.HighlightFont, textScale, iconSize);
                    continue;
                }

                // Vanilla's context help names keys inline: "[LMB] to weld".
                if (firstLine && _helpText.Length > 0)
                    _helpText.Append('\n');
                firstLine = false;
                if (hint.Input == HintInput.Key)
                    _helpText.Append('[').Append(hint.Key).Append("] ");
                _helpText.Append(hint.Text).Append('\n');
            }

            for (int i = simple; i < _simpleRows.Count; i++)
                _simpleRows[i].IsShown = false;

            _hintsModel.HasSimple = simple > 0 && !_selection.IsPickerOpen;
            _hintsModel.Spacing = Math.Max(1f, (float)Math.Floor(HINT_SPACING_PX * screenScale));
            _hintsModel.IsPanelShown = active != null;
            if (active == null)
                return;
            _hintsModel.Title = active.Name.ToUpperInvariant();
            _hintsModel.Icon = active.Icon;
            _hintsModel.HelpText = _helpText.ToString().TrimEnd('\n');
            _hintsModel.Font = PANEL_FONT;
            _hintsModel.TitleScale = PANEL_TITLE_SCALE * screenScale;
            _hintsModel.TextScale = PANEL_TEXT_SCALE * screenScale;
            var config = MyAPIGateway.Session != null ? MyAPIGateway.Session.Config : null;
            _hintsModel.BackgroundOpacity = PANEL_BACKGROUND_ALPHA * (config != null ? config.HUDBkOpacity : 1f);

            // Normalized sizes to pixels: x by the 4:3 GUI width, y by the screen height.
            float unitX = GUI_WIDTH_PX * screenScale, unitY = REFERENCE_HEIGHT * screenScale;
            float headerHeight = (PANEL_ICON_OFFSET + PANEL_ICON_SIZE + PANEL_HEADER_EXTRA) * unitY;
            float titleCenter = (PANEL_ICON_OFFSET + PANEL_TITLE_CENTER) * unitY;
            float inset = PANEL_TEXT_INSET * unitX;
            _hintsModel.PanelWidth = (float)Math.Floor(PANEL_WIDTH * unitX);
            _hintsModel.PanelHeight = (float)Math.Floor(PANEL_HEIGHT * unitY);
            _hintsModel.HeaderHeight = (float)Math.Round(headerHeight);
            _hintsModel.IconSize = (float)Math.Round(PANEL_ICON_SIZE * unitY);
            _hintsModel.IconMargin = new Vector4((float)Math.Round(PANEL_ICON_OFFSET * unitX),
                (float)Math.Round(PANEL_ICON_OFFSET * unitY), 0f, 0f);
            _hintsModel.TitleBand = (float)Math.Round(2f * titleCenter);
            _hintsModel.TitleMargin = new Vector4((float)Math.Round(PANEL_TITLE_LEFT * unitX), 0f,
                (float)Math.Round(inset), 0f);
            _hintsModel.TextMargin = new Vector4((float)Math.Round(inset),
                (float)Math.Round(headerHeight + PANEL_TEXT_INSET * unitY), (float)Math.Round(inset), 0f);
        }

        static void Fill(HintItemViewModel row, ToolHint hint, string font, float textScale, float iconSize)
        {
            row.IsShown = true;
            row.Text = hint.Text;
            row.IsKey = hint.Input == HintInput.Key;
            row.KeyText = hint.Key;
            row.IsMouse = hint.Input == HintInput.LeftClick || hint.Input == HintInput.RightClick ||
                          hint.Input == HintInput.MiddleClick || hint.Input == HintInput.Scroll;
            row.IsLeft = hint.Input == HintInput.LeftClick;
            row.IsRight = hint.Input == HintInput.RightClick;
            row.IsMiddle = hint.Input == HintInput.MiddleClick;
            row.IsScroll = hint.Input == HintInput.Scroll;
            row.Font = font;
            row.TextScale = textScale;
            row.IconSize = iconSize;
        }

        static bool IsToolbarVisible()
        {
            var session = MyAPIGateway.Session;
            if (session == null || session.Config == null || session.Config.HudState == 0)
                return false;
            // As the vanilla HUD, which fades out under any screen opened over gameplay (menus, terminal, inventory,
            // toolbar config: they show the GUI cursor or a gameplay page); the chat line keeps it.
            var gui = MyAPIGateway.Gui;
            if (gui == null || gui.GetCurrentScreen != MyTerminalPageEnum.None || gui.IsCursorVisible ||
                !string.IsNullOrEmpty(gui.ActiveGamePlayScreen))
                return false;
            var controlled = session.ControlledObject != null ? session.ControlledObject.Entity : null;
            return controlled is IMyCharacter || controlled is Sandbox.ModAPI.Ingame.IMyShipController;
        }

        static RectangleF GetViewport()
        {
            var camera = MyAPIGateway.Session != null ? MyAPIGateway.Session.Camera : null;
            if (camera != null && camera.ViewportSize.X > 0f && camera.ViewportSize.Y > 0f)
                return new RectangleF(camera.ViewportOffset, camera.ViewportSize);
            return default(RectangleF);
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            if (_cursorHeld)
                OverlayCursor.Release(CURSOR_OWNER);
            _cursorHeld = false;
            _replaceDrag.Dispose();
            _paintDrag.Dispose();
            _builderAssist.Unload();
            _tools.Clipboard.Copied -= _toast.Show;
            _toast.Dispose();
            _tools.Shutdown();
            _view.Dispose();
        }
    }
}
