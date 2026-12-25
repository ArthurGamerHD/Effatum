using BuildersToolkit.Client.Helpers;
using Sandbox.Game;
using BuildersToolkit.Client.Keybinding;
using BuildersToolkit.Client.Building;
using BuildersToolkit.Client.Editor;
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
        const int SIMPLE_ROWS = 8;
        const string CURSOR_OWNER = "BuildersToolkit.HudOverlay";

        readonly GuiHost _gui = GuiHost.PrepareRender(new ScreenSpaceRenderer(MyScreenSpaceLayer.BelowHud));
        readonly ToolRegistry _tools;
        readonly ToolbarReplaceDrag _replaceDrag = new ToolbarReplaceDrag();
        readonly ColorPickerPaintDrag _paintDrag = new ColorPickerPaintDrag();
        readonly ToolbarSlotSelection _selection;
        readonly List<ToolPickerItemViewModel> _items = new List<ToolPickerItemViewModel>();
        readonly ToolbarSlotViewModel _model;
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
            _hud = new HudViewModel(_model, _hintsModel, FailureToast.Model);
            _optionsModel = _hud.Options;
            _modesModel = _hud.Modes;
            _view = new HudView { DataContext = _hud };
            _tree = _gui.CreateVisualTree(_view);
            _toast = new CopyToast(_hud.Toast, _view);
            _tools.Clipboard.Copied += _toast.Show;
        }

        public void HandleInput()
        {
            if (_disposed)
                return;
            if (!ConfigScreen.IsShown && MyAPIGateway.Gui.ActiveGamePlayScreen == null &&
                !MyAPIGateway.Gui.IsCursorVisible && !MyAPIGateway.Gui.ChatEntryVisible)
                EditorScreen.HandleGameplayInput();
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
            if (_selection.IsPickerOpen)
                SpectatorSpeedHold.Hold();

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
            AudioHelper.Play(AudioHelper.HudClick);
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
            float scale = ScreenSpaceScale.For(viewport.Size);
            bool shown = CreativeState.IsCreative && IsToolbarVisible() && viewport.Width > 0f && viewport.Height > 0f &&
                         _view.Place(viewport, scale);
            _toast.Update(shown);
            FailureToast.Update();
            if (!shown)
            {
                _hintsModel.HasSimple = false;
                _hintsModel.IsPanelShown = false;
                _optionsModel.IsShown = false;
                _modesModel.IsShown = false;
                return;
            }

            UpdateSlot();
            UpdatePicker();
            UpdateHints();
            UpdateOptions();
            _tree.ArrangeViewport(viewport, scale);
            _toast.DrawModel();
            _tree.Draw(1f);
        }

        // Vanilla: a selected or blinking slot is highlighted; the blink fades its background. While the picker is
        // open the slot keeps the tool it had, highlighted only while the picker's highlight is on it.
        void UpdateSlot()
        {
            bool highlighted = _selection.IsToolPickerOpen
                ? _selection.PickerIndex == _selection.PickerSlotIndex
                : _selection.IsSelected || _selection.IsBlinking;
            var current = _selection.IsToolPickerOpen ? _tools.Tools[_selection.PickerSlotIndex] : _tools.Current;
            _model.ToolIcon = current != null ? current.Icon : null;
            _model.IsHighlighted = highlighted;
            _view.SlotBlink = _selection.BlinkAlpha;
        }

        // The rows hold every tool but the slot's, in order, at fixed places; the slot's tool is named beside it. The
        // wheel moves only the highlight (rows or slot).
        void UpdatePicker()
        {
            _model.IsPickerOpen = _selection.IsToolPickerOpen;
            if (!_selection.IsToolPickerOpen)
                return;

            int row = 0;
            var tools = _tools.Tools;
            for (int i = 0; i < tools.Count && row < _items.Count; i++)
            {
                if (i == _selection.PickerSlotIndex)
                    continue;
                var item = _items[row++];
                item.Name = tools[i].Name;
                item.Icon = tools[i].Icon;
                item.IsHighlighted = i == _selection.PickerIndex;
            }
            _model.PickedName = tools[_selection.PickerSlotIndex].Name;
        }

        // Only while Alt is held (the picker open, with the cursor to click them): they would cover vanilla's rotating
        // wheel and our waiting indicator, which sit in the same place.
        void UpdateOptions()
        {
            bool shown = _selection.IsPickerOpen;
            _optionsModel.IsShown = shown;
            _modesModel.IsShown = shown;
            if (!shown)
                return;
            _optionsModel.Refresh();
            _modesModel.Refresh();
        }

        void UpdateHints()
        {
            var active = _tools.Active;
            _tools.GetHints(_hints);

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
                        Fill(_simpleRows[simple++], hint);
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
            _hintsModel.IsPanelShown = active != null;
            if (active == null)
                return;
            _hintsModel.Title = active.Name.ToUpperInvariant();
            _hintsModel.Icon = active.Icon;
            _hintsModel.HelpText = _helpText.ToString().TrimEnd('\n');
        }

        static void Fill(HintItemViewModel row, ToolHint hint)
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
        }

        static bool IsToolbarVisible()
        {
            var session = MyAPIGateway.Session;
            if (session == null || session.Config == null || session.Config.HudState == 0 || EditorScreen.IsShown)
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
