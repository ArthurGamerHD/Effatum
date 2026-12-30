using System.Collections.Generic;
using System;
using Acrux.Controls;
using MessageBoxResult = Acrux.Controls.MessageBoxResult;
using Acrux.Core.Invalidation;
using Acrux.Core;
using Acrux.Extensions.SpaceEngineers;
using Acrux.ScreenSpace;
using BuildersToolkit.Client.Building;
using BuildersToolkit.Client.Editing;
using BuildersToolkit.Client.Editor.Operations;
using BuildersToolkit.Client.Editor.ToolSettings;
using BuildersToolkit.Client.Helpers;
using BuildersToolkit.Client.Hud;
using BuildersToolkit.Client.Keybinding;
using BuildersToolkit.Client.Networking;
using BuildersToolkit.Client.Tools;
using BuildersToolkit.Client.View.Editor;
using BuildersToolkit.Client.ViewModel.Editor.Clipboard;
using BuildersToolkit.Client.ViewModel.Editor.ContextGrid;
using BuildersToolkit.Client.ViewModel.Editor.Environment;
using BuildersToolkit.Client.ViewModel.Editor.Fill;
using BuildersToolkit.Client.ViewModel.Editor.Footer;
using BuildersToolkit.Client.ViewModel.Editor.Operations;
using BuildersToolkit.Client.ViewModel.Editor.PlacementOptions;
using BuildersToolkit.Client.ViewModel.Editor.SelectionOptions;
using BuildersToolkit.Client.ViewModel.Editor.ToolSettings;
using BuildersToolkit.Client.ViewModel.Editor.Tools;
using BuildersToolkit.Client.ViewModel.Editor;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Common.Networking;
using Sandbox.Game;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRage.Game;
using VRage.ModAPI;
using VRage.Utils;
using VRage;
using VRage.Input;
using VRageMath;
using GuiHost = Acrux.Gui;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>
    /// The full-screen editor: a screen on the game's stack, so it alone gets the mouse and keyboard while it has
    /// focus, over the world seen from a free camera. Opened by its toggle key while the player is creative and on
    /// foot, and closed by it again. The character stays where it was. Leaving creative or the character (death, a
    /// respawn, a seat), another camera taking over, or the context grid going closes it.
    /// <para>
    /// Where Axiom's editor works on the whole dimension, this one works on one grid, its context: the grid aimed at
    /// when it opens. The camera moves with that grid.
    /// </para>
    /// <para>
    /// Its view (<see cref="EditorView"/>) takes the mouse where it has panels; elsewhere the mouse drives the camera
    /// and the current tool.
    /// </para>
    /// </summary>
    public sealed class EditorScreen : MyModScreen
    {
        // As the tools' aim (SelectionContext).
        const double REACH = 100.0;
        // How long a closed context grid's comeback is waited for: the server makes it a frame or more after.
        const int AWAIT_COMEBACK_FRAMES = 120;
        // How far ahead of the camera a paste floats with no block aimed at.
        const double PASTE_DISTANCE = 15.0;

        static readonly List<IHitInfo> Hits = new List<IHitInfo>();
        static EditorScreen _shown;

        readonly EditorCamera _camera = new EditorCamera();
        readonly GuiHost _gui = GuiHost.PrepareRender(new ScreenSpaceRenderer());
        readonly List<IEditorTool> _tools = new List<IEditorTool>();
        readonly List<ToolItemViewModel> _toolItems = new List<ToolItemViewModel>();
        readonly EditorAim _aim = new EditorAim();
        readonly List<HintViewModel> _hints = new List<HintViewModel>();
        // What Shift, Alt and Ctrl do to a gizmo drag, shown while a gizmo has the mouse.
        readonly List<HintViewModel> _gizmoHints = new List<HintViewModel>();
        const int GIZMO_HINT_FRAMES = 15;
        const int LOADING_WHEEL_FRAMES = 15;
        int _loadingFrames;
        int _gizmoHintFrames;
        VisualTree _tree;
        EditorView _view;
        EditorViewModel _model;
        EditorLayout _layout;
        ToolSettingsViewModel _settings;
        readonly List<SettingRowViewModel> _settingsRows = new List<SettingRowViewModel>();
        IReadOnlyList<IToolSettings> _shownSettings;
        EditorClipboard _clipboard;
        EditorEnvironment _environment;
        EditorFill _fill;
        EditorOperations _operations;
        EditorSelection _selection;
        EditorPlacement _placement;
        ShapePlacement _shapePlacement;
        TextPlacement _textPlacement;
        int _currentTool;
        // The confirmation and placement the option windows last opened for: a new one opens them again.
        int _optionsOpenedFor = -1;
        bool _placementOptionsOpened;
        ScreenSpaceInputSource _input;
        float _shownSpeedPosition = -1f;
        string _shownGridName;
        bool _shownGridStatic;
        IMyCharacter _character;
        IMyCubeGrid _grid;
        // The grid the context grid was merged into (Move Pivot rebuilds it so): the editor moves over to it.
        IMyCubeGrid _mergedInto;
        // The grid Move Pivot swapped with the context grid. Its undo and redo swap them back, the server closing one
        // and making the other again with its own id: when the context grid closes, the editor waits a moment for that
        // one; and, until another grid is picked, for the closed grid itself, which an undo of erasing it makes again.
        long _swappedId;
        long _awaitedId;
        long _awaitedLostId;
        int _awaitFrames;
        List<string> _weatherIds;
        int _cameraHolds;
        bool _wasFirstPerson;
        bool _menuHasKeys;
        bool _restoreCamera;

        EditorScreen()
            : base("BuildersToolkit Editor")
        {
            CloseOnEscape = false;
            EnabledBackgroundFade = false;
            SkipTransition = true;
            PausesGameInSinglePlayer = false;
        }

        public static bool IsShown => _shown != null && _shown.IsOpen;

        /// <summary>The grid the open editor works on; null while it is closed or has none.</summary>
        public static IMyCubeGrid Grid => IsShown ? _shown._grid : null;

        /// <summary>From gameplay input: the toggle key opens the editor when it may open.</summary>
        public static void HandleGameplayInput()
        {
            if (IsShown || !Keybinds.Editor.Toggle.IsNewPressed())
                return;
            var session = MyAPIGateway.Session;
            var character = session?.ControlledObject?.Entity as IMyCharacter;
            if (!CreativeState.IsCreative || character == null || character.IsDead || session.Camera == null ||
                session.CameraController == null)
                return;
            // With no grid aimed at, the editor opens with no context grid: tools that need one ask for a click on it.
            IMyCubeGrid grid = AimedGrid(session.Camera.WorldMatrix);
            _shown = new EditorScreen { _character = character, _grid = grid };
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
            var session = MyAPIGateway.Session;
            _wasFirstPerson = session.CameraController.IsInFirstPersonView;
            _restoreCamera = true;
            MatrixD start = session.Camera.WorldMatrix;
            session.SetCameraController(MyCameraControllerEnum.SpectatorFixed, null, start.Translation);
            _camera.Begin(_grid, start);
            // The game's block placer and hand tools would go on aiming and acting from the parked character.
            ToolbarSlotSelection.Holster();
            AcruxAppSession.Tools?.SetSuspended(true);
            UseContext(_grid);
            _currentTool = 0;
            CreateView();
            JobClient.Notify(new EditorParkPacket { Park = true });
            // The vanilla HUD (crosshair, toolbar, stats) draws over any screen that hides the cursor, as a drag does.
            MyVisualScriptLogicProvider.ShowHud(false, 0);
            AudioHelper.Play(AudioHelper.HudClick);
        }

        // In the same order each time: the tools window's items refer to them by index. Without a context grid, the
        // tools that work on one stand by for a click on a grid.
        void CreateTools()
        {
            SelectionSettings selectionSettings = _grid != null ? CreateSelectionSettings() : null;
            _tools.Add(new TargetTool(_grid, PickContext));
            _tools.Add(_grid != null
                ? (IEditorTool)new BoxSelectTool(_grid, _selection, selectionSettings, Shrink)
                : new ContextPickTool(BoxSelectTool.NAME, BoxSelectTool.ICON, BoxSelectTool.DESCRIPTION, PickContext));
            _tools.Add(_grid != null
                ? (IEditorTool)new MagicSelectTool(_grid, _selection, selectionSettings)
                : new ContextPickTool(MagicSelectTool.NAME, MagicSelectTool.ICON, MagicSelectTool.DESCRIPTION,
                    PickContext));
            _tools.Add(new GridMoveTool(HoldCamera, ReleaseCamera));
            _tools.Add(_grid != null
                ? (IEditorTool)new PivotTool(_grid)
                : new ContextPickTool(PivotTool.NAME, PivotTool.ICON, PivotTool.DESCRIPTION, PickContext));
            _tools.Add(new LinkTool(HoldCamera, ReleaseCamera));
            _tools.Add(_grid != null
                ? (IEditorTool)new ShapeTool(_grid, _shapePlacement)
                : new ContextPickTool(ShapeTool.NAME, ShapeTool.ICON, ShapeTool.DESCRIPTION, PickContext));
            _tools.Add(_grid != null
                ? (IEditorTool)new TextTool(_grid, _textPlacement)
                : new ContextPickTool(TextTool.NAME, TextTool.ICON, TextTool.DESCRIPTION, PickContext));
            _tools.Add(_grid != null
                ? (IEditorTool)new RulerTool(_grid)
                : new ContextPickTool(RulerTool.NAME, RulerTool.ICON, RulerTool.DESCRIPTION, PickContext));
        }

        SelectionSettings CreateSelectionSettings()
        {
            return new SelectionSettings(_selection, ConfirmSelection, Unconfirm, ClearSelection);
        }

        void UseContext(IMyCubeGrid grid)
        {
            _grid = grid;
            if (grid != null)
            {
                grid.OnGridMerge += OnGridMerge;
                _selection = new EditorSelection(grid);
                _placement = new EditorPlacement(grid);
                _shapePlacement = new ShapePlacement(grid, () => _fill);
                _textPlacement = new TextPlacement(grid, () => _fill);
            }
            CreateTools();
            _operations?.UseContext(grid, _selection);
        }

        // The context grid changes (null: none), the current tool staying the current one.
        void ChangeContext(IMyCubeGrid grid)
        {
            if (_grid != null)
                _grid.OnGridMerge -= OnGridMerge;
            foreach (IEditorTool tool in _tools)
                tool.Cancel();
            _tools.Clear();
            _placement?.Dispose();
            _placement = null;
            _shapePlacement?.Dispose();
            _shapePlacement = null;
            _textPlacement?.Dispose();
            _textPlacement = null;
            _selection?.Dispose();
            _selection = null;
            _aim.Clear();
            _cameraHolds = 0;
            _camera.Follow(grid);
            UseContext(grid);
            _shownGridName = null;
            _optionsOpenedFor = -1;
        }

        void PickContext(IMyCubeGrid grid)
        {
            if (grid == null || grid.MarkedForClose)
                return;
            _swappedId = 0;
            _awaitFrames = 0;
            _awaitedLostId = 0;
            ChangeContext(grid);
            AudioHelper.Play(AudioHelper.HudClick);
        }

        void HoldCamera()
        {
            _cameraHolds++;
            _camera.HoldInWorld();
        }

        // Answers can arrive after the editor closed or its grid changed.
        void ReleaseCamera()
        {
            if (_cameraHolds > 0)
                _cameraHolds--;
            if (_cameraHolds == 0 && _grid != null && !_grid.MarkedForClose)
                _camera.Follow(_grid);
        }

        void OnGridMerge(IMyCubeGrid kept, IMyCubeGrid merged)
        {
            if (merged != _grid || kept == null || kept == _grid)
                return;
            _mergedInto = kept;
            // Now, while the closing grid still has its place: by the next frame it may not.
            _camera.HoldInWorld();
        }

        // Before anything uses the grid this frame: the old one is closing.
        void MoveToMergedGrid()
        {
            IMyCubeGrid grid = _mergedInto;
            _mergedInto = null;
            if (grid == null || grid.MarkedForClose || _tools.Count == 0)
                return;
            _swappedId = _grid.EntityId;
            ChangeContext(grid);
        }

        void AwaitComeback()
        {
            if (_grid != null)
                return;
            IMyCubeGrid grid = _awaitFrames > 0 ? LiveGrid(_awaitedId) : null;
            if (grid != null)
            {
                _swappedId = _awaitedLostId;
                _awaitedLostId = 0;
                _awaitFrames = 0;
                ChangeContext(grid);
                return;
            }
            if (_awaitFrames > 0 && --_awaitFrames == 0)
                _swappedId = 0;
            grid = LiveGrid(_awaitedLostId);
            if (grid != null)
            {
                _awaitedLostId = 0;
                _awaitFrames = 0;
                ChangeContext(grid);
            }
        }

        static IMyCubeGrid LiveGrid(long id)
        {
            IMyEntity entity;
            var grid = id != 0 && MyAPIGateway.Entities.TryGetEntityById(id, out entity) ? entity as IMyCubeGrid : null;
            return grid != null && !grid.MarkedForClose ? grid : null;
        }

        void CreateView()
        {
            _toolItems.Clear();
            for (int i = 0; i < _tools.Count; i++)
            {
                int index = i;
                bool isGlyph = _tools[i].Icon.Length == 1;
                _toolItems.Add(new ToolItemViewModel(() => SelectTool(index))
                {
                    ToolTip = _tools[i].Name + "\n" + _tools[i].Description,
                    Icon = isGlyph ? null : _tools[i].Icon,
                    Glyph = isGlyph ? _tools[i].Icon : null
                });
            }

            _hints.Clear();
            AddHint(Keybinds.Editor.RotateCamera, "Turn");
            AddHint(Keybinds.Editor.ArcballCamera, "Orbit");
            AddHint(Keybinds.Editor.PanCamera, "Pan");
            AddHint(Keybinds.Editor.MoveCamera, "Forward");
            AddHint(Keybinds.Editor.AdjustSpeed, "Speed");
            AddHint(Keybinds.Editor.UseTool, "Use tool");
            AddHint(Keybinds.Editor.ConfirmSelection, "Confirm / clear selection");
            AddHint(Keybinds.Editor.Toggle, "Close");
            _gizmoHints.Clear();
            AddGizmoHint("Shift", "Keep proportions / one axis");
            AddGizmoHint("Alt", "From centre / move face");
            AddGizmoHint("Ctrl", "No snapping");

            var skinIds = new List<MyStringHash>();
            var skinNames = new List<string>();
            EditorFill.Skins(skinIds, skinNames);
            _weatherIds = new List<string>();
            var weatherNames = new List<string>();
            EditorEnvironment.Weathers(_weatherIds, weatherNames);
            var windows = new EditorWindows
            {
                Tools = new ToolsViewModel(_toolItems),
                ToolSettings = new ToolSettingsViewModel(),
                SelectionOptions = new SelectionOptionsViewModel(new SelectionOptionsCommands
                {
                    ClearSelection = ClearSelection,
                    ToggleCopyEmpty = ToggleCopyEmpty,
                    Copy = CopySelection,
                    Cut = () => Lift(true),
                    Duplicate = () => Lift(false)
                }),
                PlacementOptions = new PlacementOptionsViewModel(new PlacementOptionsCommands
                {
                    Cancel = CancelPlacement,
                    ToggleKeepExisting = ToggleKeepExisting,
                    Paste = () => Placing?.Paste(false),
                    PasteCopy = () => Placing?.Paste(true)
                }),
                Clipboard = new ClipboardViewModel(),
                ContextGrid = new ContextGridViewModel(ToggleSymmetry, ConvertGrid),
                Fill = new FillViewModel(skinNames.ConvertAll(name => new SkinOptionViewModel(name, EditorFill.SkinIcon(name)))),
                Environment = new EnvironmentViewModel(weatherNames, new EnvironmentCommands
                {
                    ToggleSunMoves = () => _environment?.ToggleSunMoves(),
                    SetWeather = () => _environment?.SetWeather(),
                    ClearWeather = () => _environment?.ClearWeather(),
                    ToggleWeatherFrozen = () => _environment?.ToggleWeatherFrozen()
                }),
                Operation = new OperationViewModel(() => _operations?.Apply()),
                Footer = new FooterViewModel(_hints),
                Failure = FailureToast.Model
            };
            var commands = new EditorCommands
            {
                Close = Close,
                Undo = JobClient.Undo,
                Redo = JobClient.Redo,
                Cut = () => Lift(true),
                Copy = CopySelection,
                Paste = PasteClipboard,
                Duplicate = () => Lift(false),
                ClearSelection = ClearSelection,
                ToggleSymmetry = ToggleSymmetry,
                Operate = StartOperation,
                Keybinds = ConfigScreen.Show
            };
            _layout = new EditorLayout(windows);
            commands.ResetLayout = _layout.Reset;
            _model = new EditorViewModel(windows, commands) { Dock = _layout.Factory };
            _settings = _model.ToolSettings;
            _shownSettings = null;
            _input = new ScreenSpaceInputSource(MyAPIGateway.Input);
            _view = new EditorView { DataContext = _model, Platform = HostedWindowPlatform.Instance };
            EditorView asking = _view;
            EditorConfirm.SetHost((title, text, onYes, onNo) =>
            {
                if (asking.ConfirmElement.IsOpen)
                {
                    onNo?.Invoke();
                    return;
                }
                asking.ConfirmElement.Show(title, text, "Yes", MessageBoxResult.Ok, "No", MessageBoxResult.Cancel,
                    result =>
                    {
                        if (result == MessageBoxResult.Ok)
                            onYes();
                        else
                            onNo?.Invoke();
                    });
            });
            SpaceEngineersWindow.SetCloseOnEscape(_view, false);
            ToolRegistry tools = AcruxAppSession.Tools;
            _clipboard = new EditorClipboard(_model.Clipboard, tools != null ? tools.Clipboard : null);
            _environment = new EditorEnvironment(_model.Environment, EnvironmentPlace, _weatherIds);
            _fill = new EditorFill(_model.Fill, skinIds);
            _fill.UseGridSize(_grid?.GridSizeEnum);
            _operations = new EditorOperations(_model.Operation, _fill, skinIds, skinNames.ConvertAll(EditorFill.SkinName));
            _operations.UseContext(_grid, _selection);
            _tree = _gui.CreateVisualTree(_view);
            _view.Show();
            _shownSpeedPosition = -1f;
            _shownGridName = null;
            Refresh();
            Layout();
        }

        Vector3D EnvironmentPlace()
        {
            if (_grid != null && !_grid.MarkedForClose)
                return _grid.WorldAABB.Center;
            var camera = MyAPIGateway.Session?.Camera;
            return camera != null ? camera.Position : Vector3D.Zero;
        }

        void AddGizmoHint(string key, string text)
        {
            var hint = new HintViewModel { Key = key, Text = text, IsShown = false };
            _gizmoHints.Add(hint);
            _hints.Add(hint);
        }

        // They stay a few frames after the mouse leaves the gizmo, so they do not flicker at its edge.
        void ShowGizmoHints()
        {
            _gizmoHintFrames = CellGizmo.TakeHadMouse() ? GIZMO_HINT_FRAMES : Math.Max(0, _gizmoHintFrames - 1);
            bool shown = _gizmoHintFrames > 0;
            foreach (HintViewModel hint in _gizmoHints)
                if (hint.IsShown != shown)
                    hint.IsShown = shown;
        }

        void AddHint(Keybind bind, string text)
        {
            if (bind.IsBound)
                _hints.Add(new HintViewModel { Key = bind.ToString(), Text = text });
        }

        void SelectTool(int index)
        {
            if (index == _currentTool || index < 0 || index >= _tools.Count)
                return;
            _tools[_currentTool].Cancel();
            _currentTool = index;
            AudioHelper.Play(AudioHelper.HudClick);
        }

        void ClearSelection()
        {
            _tools[_currentTool].Cancel();
            _selection?.Clear();
        }

        // Axiom's Enter: the current tool's, if it has a use for it; else the box joins the selection, and with no box,
        // the selection goes.
        void ConfirmSelection()
        {
            if (_tools[_currentTool].Confirm() || _selection == null)
                return;
            if (!_selection.HasBox)
            {
                ClearSelection();
                return;
            }
            _tools[_currentTool].Cancel();
            _selection.Confirm();
            AudioHelper.Play(AudioHelper.HudClick);
        }

        // As Axiom's Copy: the confirmed cells.
        void CopySelection()
        {
            Clipboard clipboard = AcruxAppSession.Tools?.Clipboard;
            if (clipboard == null || _selection == null || Placing != null || !_selection.HasConfirmed)
                return;
            clipboard.Copy(_grid, _selection.ConfirmedRegions);
            AudioHelper.Play(AudioHelper.HudClick);
        }

        // Axiom's Cut and Duplicate: the confirmed cells' blocks float where they are, to be moved and placed; Cut has
        // removed them first. A cut is the clipboard's; a duplicate leaves the clipboard alone.
        void Lift(bool cut)
        {
            Clipboard clipboard = AcruxAppSession.Tools?.Clipboard;
            if (clipboard == null || _selection == null || Placing != null || !_selection.HasConfirmed)
                return;
            var regions = new List<BoundingBoxI>(_selection.ConfirmedRegions);
            Vector3I origin = ClipboardContent.Bounds(regions).Min;
            EditorPlacement placement = _placement;
            clipboard.Copy(_grid, regions, cut, content =>
            {
                if (placement != _placement)
                    return;
                _tools[_currentTool].Cancel();
                _selection.Clear();
                _shapePlacement.End();
                _textPlacement.End();
                placement.Begin(content, origin, !cut);
            }, !cut);
            AudioHelper.Play(AudioHelper.HudClick);
        }

        void StartOperation(EditorOperation operation)
        {
            if (_selection != null && _selection.HasConfirmed && Placing == null)
                _operations?.Start(operation);
        }

        void PasteClipboard()
        {
            ClipboardContent content = AcruxAppSession.Tools?.Clipboard?.Content;
            if (content == null)
            {
                FailureToast.Show("The clipboard is empty: copy a selection first");
                return;
            }
            if (_grid == null)
            {
                FailureToast.Show("Click a grid with Target first: pastes go onto it");
                return;
            }
            if (content.GridSize != _grid.GridSizeEnum)
            {
                FailureToast.Show("The clipboard holds " +
                                  (content.GridSize == MyCubeSize.Large ? "large" : "small") + " grid blocks");
                return;
            }
            _tools[_currentTool].Cancel();
            _shapePlacement.End();
            _textPlacement.End();
            _placement.Begin(content, PasteAnchor(content), false);
            AudioHelper.Play(AudioHelper.HudClick);
        }

        // Against the aimed face, as the in-game paste: the box's lowest corner on the cell before the face, reaching
        // away from it. With no block aimed at, centred ahead of the camera.
        Vector3I PasteAnchor(ClipboardContent content)
        {
            Vector3I size = content.Box.Max + Vector3I.One;
            if (_aim.IsSet)
            {
                Vector3I cell, face;
                _aim.GetFace(_grid, out cell, out face);
                Vector3I anchor = cell + face;
                if (face.X < 0) anchor.X -= size.X - 1;
                if (face.Y < 0) anchor.Y -= size.Y - 1;
                if (face.Z < 0) anchor.Z -= size.Z - 1;
                return anchor;
            }
            var camera = MyAPIGateway.Session.Camera;
            Vector3I center = _grid.WorldToGridInteger(camera.Position + camera.WorldMatrix.Forward * PASTE_DISTANCE);
            return center - new Vector3I(size.X / 2, size.Y / 2, size.Z / 2);
        }

        void Shrink()
        {
            if (_selection == null || !_selection.HasBox)
                return;
            _tools[_currentTool].Cancel();
            if (_selection.Shrink())
                AudioHelper.Play(AudioHelper.HudClick);
            else
                FailureToast.Show("Nothing to shrink to: the box holds no blocks");
        }

        // At most one floats: starting one ends the other.
        IEditorPlacement Placing => _placement != null && _placement.IsActive ? _placement
            : _shapePlacement != null && _shapePlacement.IsActive ? (IEditorPlacement)_shapePlacement
            : _textPlacement != null && _textPlacement.IsActive ? _textPlacement : null;

        void CancelPlacement()
        {
            IEditorPlacement placing = Placing;
            if (placing == null)
                return;
            placing.End();
            AudioHelper.Play(AudioHelper.HudClick);
        }

        static void ToggleKeepExisting()
        {
            PlacementOptions.KeepExisting = !PlacementOptions.KeepExisting;
            AudioHelper.Play(AudioHelper.HudClick);
        }

        static void ToggleCopyEmpty()
        {
            PlacementOptions.CopyEmpty = !PlacementOptions.CopyEmpty;
            AudioHelper.Play(AudioHelper.HudClick);
        }

        void Unconfirm()
        {
            _tools[_currentTool].Cancel();
            _selection?.Unconfirm();
        }

        /// <summary>
        /// From the session's draw: the selection and the current tool, among the world's billboards.
        /// </summary>
        public static void DrawWorld()
        {
            if (!IsShown || _shown._tools.Count == 0)
                return;
            _shown.MoveToMergedGrid();
            _shown._selection?.Draw();
            IEditorPlacement placing = _shown.Placing;
            if (placing != null)
                placing.Draw();
            else
                _shown._tools[_shown._currentTool].Draw(_shown._aim);
            _shown.DrawLoading(placing != null && placing.IsLoading);
        }

        // The wheel shows only for a load the player can notice, as JobClient's does.
        void DrawLoading(bool loading)
        {
            if (!loading)
            {
                _loadingFrames = 0;
                return;
            }
            if (++_loadingFrames >= LOADING_WHEEL_FRAMES)
                WaitingIndicator.Draw("Loading preview");
        }

        static void ToggleSymmetry()
        {
            if (MyAPIGateway.CubeBuilder == null)
                return;
            MyAPIGateway.CubeBuilder.UseSymmetry = !MyAPIGateway.CubeBuilder.UseSymmetry;
            AudioHelper.Play(AudioHelper.HudClick);
        }

        void ConvertGrid()
        {
            if (_grid == null || _grid.MarkedForClose)
                return;
            AudioHelper.Play(AudioHelper.HudClick);
            long gridId = _grid.EntityId;
            bool toStatic = !_grid.IsStatic;
            Action convert = () => JobClient.Send(new GridConvertJobPacket { GridId = gridId, ToStatic = toStatic });
            if (toStatic || !GridTerrain.IsInside(_grid))
            {
                convert();
                return;
            }
            EditorConfirm.Ask("KLANG OPERATION",
                "This grid appears to be clipping with the terrain. Converting it to a ship can invoke the wrath of KLANG.\nAre you sure you want to continue it?", convert);
        }

        // The windows' models follow the game: the current tool, the selection, undo, symmetry, the grid's name, the
        // sun and weather and the camera's speed. Setters that do not change a value raise nothing.
        void Refresh()
        {
            FailureToast.Update();
            IEditorTool tool = _tools[_currentTool];
            for (int i = 0; i < _toolItems.Count; i++)
                _toolItems[i].IsSelected = i == _currentTool;
            _settings.ToolName = tool.Name.ToUpperInvariant();
            RefreshToolSettings(tool);
            _model.HasSelection = _selection != null && !_selection.IsEmpty;
            bool placing = Placing != null;
            bool confirmed = _selection != null && _selection.HasConfirmed;
            if (placing && !_placementOptionsOpened)
                _model.PlacementOptions.IsOpen = true;
            _placementOptionsOpened = placing;
            _model.PlacementOptions.IsAvailable = placing;
            _model.CanCopy = !placing && confirmed;
            _model.CanOperate = !placing && confirmed;
            ClipboardContent content = AcruxAppSession.Tools?.Clipboard?.Content;
            _model.CanPaste = !placing && content != null && _grid != null && content.GridSize == _grid.GridSizeEnum;
            if (confirmed && _optionsOpenedFor != _selection.ConfirmCount)
            {
                _optionsOpenedFor = _selection.ConfirmCount;
                _model.SelectionOptions.IsOpen = true;
            }
            _model.SelectionOptions.IsAvailable = !placing && confirmed;
            _model.PlacementOptions.KeepExistingText =
                "Keep Existing: " + PlacementOptions.YesNo(PlacementOptions.KeepExisting);
            _model.SelectionOptions.CopyEmptyText =
                "Copy Air: " + PlacementOptions.YesNo(PlacementOptions.CopyEmpty);
            _clipboard.Refresh();
            _environment.Refresh();
            _fill.UseGridSize(_grid?.GridSizeEnum);
            _fill.Refresh();
            _operations.Refresh(!placing && confirmed);
            _model.CanUndo = JobClient.UndoCount > 0;
            _model.CanRedo = JobClient.RedoCount > 0;

            bool symmetry = MyAPIGateway.CubeBuilder != null && MyAPIGateway.CubeBuilder.UseSymmetry;
            _model.ContextGrid.SymmetryText = symmetry ? "Symmetry: On" : "Symmetry: Off";

            string name = _grid != null ? _grid.CustomName ?? _grid.DisplayName : "";
            bool isStatic = _grid != null && _grid.IsStatic;
            if (name != _shownGridName || isStatic != _shownGridStatic)
            {
                _shownGridName = name;
                _shownGridStatic = isStatic;
                _model.ContextGrid.HasGrid = _grid != null;
                _model.ContextGrid.ConvertText = isStatic ? "Convert to Ship" : "Convert to Static";
                _model.ContextGrid.GridName = _grid != null ? name : "No grid";
                _model.ContextGrid.GridInfo = _grid == null ? "Click a grid with a tool that needs one"
                    : (_grid.GridSizeEnum == MyCubeSize.Large ? "Large grid" : "Small grid") +
                      (isStatic ? ", station" : ", ship");
            }

            // The slider moved since the last frame: it sets the speed; otherwise it shows the camera's (Alt+Wheel).
            FooterViewModel footer = _model.Footer;
            if (_shownSpeedPosition >= 0f && footer.SpeedPosition != _shownSpeedPosition)
                _camera.Speed = EditorCamera.PositionToSpeed(footer.SpeedPosition);
            float position = EditorCamera.SpeedToPosition(_camera.Speed);
            if (position != _shownSpeedPosition)
            {
                _shownSpeedPosition = position;
                footer.SpeedPosition = position;
                footer.SpeedText = _camera.Speed.ToString(_camera.Speed < 10f ? "0.0" : "0") + " m/s";
            }
            footer.Status = tool.Status ?? "";
            string job = JobClient.Progress;
            if (footer.HasJob != (job != null))
                footer.HasJob = job != null;
            if (job != null && footer.JobText != job)
                footer.JobText = job;
        }

        // The window shows the current tool's sections' rows, each section kept in step by its own refresh. The row
        // list is made again only for another tool, so the rows' views stay.
        void RefreshToolSettings(IEditorTool tool)
        {
            if (!ReferenceEquals(tool.Settings, _shownSettings))
            {
                _shownSettings = tool.Settings;
                var rows = new List<SettingRowViewModel>();
                foreach (IToolSettings section in tool.Settings)
                    rows.AddRange(section.Rows);
                _settings.Rows = rows;
            }
            foreach (IToolSettings section in tool.Settings)
                section.Refresh();
        }

        protected override void OnLayoutChanged()
        {
            Layout();
        }

        void Layout()
        {
            var camera = MyAPIGateway.Session?.Camera;
            if (_tree == null || camera == null || camera.ViewportSize.X <= 0f || camera.ViewportSize.Y <= 0f)
                return;
            var viewport = new RectangleF(camera.ViewportOffset, camera.ViewportSize);
            float scale = ScreenSpaceScale.For(camera.ViewportSize);
            _view.SetViewport(viewport, scale);
            _tree.ArrangeViewport(viewport, scale);
        }

        protected override void OnDraw(float transitionAlpha)
        {
            if (_view == null)
                return;
            Refresh();
            if ((_view.PendingInvalidation & (UiInvalidation.Measure | UiInvalidation.Arrange)) != 0)
                Layout();
            if (_view.ShowsClipboardModel)
                _clipboard.Draw(_view.ClipboardBounds, _view.ClipboardGhostBounds);
            else
                _clipboard.Hide();
            _tree.Draw(transitionAlpha);
        }

        protected override void OnUpdate(bool hasFocus)
        {
            MoveToMergedGrid();
            if (_grid != null && (_grid.MarkedForClose || _grid.Closed))
            {
                _awaitedLostId = _grid.EntityId;
                _awaitedId = _swappedId;
                _awaitFrames = AWAIT_COMEBACK_FRAMES;
                ChangeContext(null);
            }
            AwaitComeback();
            if (!CanStayOpen())
            {
                // Something else took the camera or the character: leave the camera with it.
                _restoreCamera = false;
                Close();
                return;
            }
            if (!hasFocus)
                EndDrag();
            _camera.Update();
            ShowGizmoHints();
        }

        protected override void OnHandleInput()
        {
            if (Keybinds.Editor.Toggle.IsNewPressed())
            {
                Close();
                return;
            }
            MoveToMergedGrid();
            // Typed characters come from the held keys once a frame: SE gives its own text only to its own text boxes.
            _input?.AdvanceFrame();
            Vector2 cursor;
            if (!MyScreenSpace.TryGetCursorPositionPixels(out cursor))
                cursor = MyScreenSpace.NormalizedToPixels(new Vector2(0.5f));
            // A question takes every input but closing the editor until it is answered; Escape is No.
            if (_view != null && _view.ConfirmElement.IsOpen)
            {
                if (MyAPIGateway.Input.IsNewKeyPressed(MyKeys.Escape))
                    _view.ConfirmElement.Close(MessageBoxResult.Cancel);
                else
                    _tree?.HandleInput(_input);
                return;
            }
            bool wasDragging = _camera.IsDragging;
            // A camera drag keeps the mouse until it ends, even across the panels.
            if (!wasDragging)
                _tree?.HandleInput(_input);
            // While a text field (a number box's too) takes the keys, they type into it: no shortcut, camera flight or
            // tool key acts on them. Any other focused control, such as a toolbar button just clicked, leaves them be.
            // The menus' access keys (Alt+S, then a letter) are flight and tool keys too: they stay the menu's until the
            // last one is let go.
            _menuHasKeys = _view != null && _view.IsMenuOpen || _menuHasKeys && MyAPIGateway.Input.IsAnyKeyPress();
            bool typing = _menuHasKeys || _tree != null && _tree.HasKeyboardFocus && _tree.FocusedElement is TextBox;
            // The HUD's Undo skips screens with a cursor (HudOverlay.HandleUndo): the editor takes the same keys itself.
            if (!typing && Keybinds.Global.Redo.IsNewPressed())
            {
                if (JobClient.RedoCount > 0)
                    JobClient.Redo();
            }
            else if (!typing && Keybinds.Global.Undo.IsNewPressed() && JobClient.UndoCount > 0)
                JobClient.Undo();
            var camera = MyAPIGateway.Session.Camera;
            Vector2 inViewport = camera != null ? cursor - camera.ViewportOffset : cursor;
            bool overUi = _view != null && _view.IsOverUi(inViewport);
            _camera.HandleInput(cursor, overUi, !typing);
            if (!typing)
                HandleToolInput(cursor, overUi);
            // The game's cursor cannot be held in place by a mod: it is hidden while the mouse turns or pans the
            // camera, and shows again wherever the motion left it.
            if (wasDragging != _camera.IsDragging)
                DrawMouseCursor = !_camera.IsDragging;
        }

        // After the camera's input, so the aim is from where the camera is now.
        void HandleToolInput(Vector2 cursor, bool overUi)
        {
            if (_tools.Count == 0)
                return;
            bool free = !overUi && !_camera.IsDragging;
            _aim.Update(_grid, cursor, free);
            if (_selection == null)
            {
                if (free && Keybinds.Editor.ConfirmSelection.IsNewPressed())
                    _tools[_currentTool].Confirm();
                else if (free && Keybinds.Clipboard.Paste.IsNewPressed())
                    PasteClipboard();
                else
                    _tools[_currentTool].HandleInput(_aim, free);
                return;
            }
            // A placement takes the mouse and the keys from the tool until it is pasted or dropped.
            IEditorPlacement placing = Placing;
            if (placing != null)
            {
                if (free && Keybinds.Editor.ConfirmSelection.IsNewPressed())
                    placing.Paste(false);
                else if (Keybinds.Editor.CancelPlacement.IsNewPressed())
                    CancelPlacement();
                else
                    placing.HandleInput(_aim, free);
                return;
            }
            if (free && Keybinds.Editor.ConfirmSelection.IsNewPressed())
            {
                ConfirmSelection();
                return;
            }
            if (free && Keybinds.Clipboard.Copy.IsNewPressed())
            {
                CopySelection();
                return;
            }
            if (free && Keybinds.Editor.Cut.IsNewPressed())
            {
                Lift(true);
                return;
            }
            if (free && Keybinds.Editor.Duplicate.IsNewPressed())
            {
                Lift(false);
                return;
            }
            if (free && Keybinds.Editor.Fill.IsNewPressed())
            {
                StartOperation(EditorOperation.Fill);
                return;
            }
            if (free && Keybinds.Editor.Replace.IsNewPressed())
            {
                StartOperation(EditorOperation.Replace);
                return;
            }
            if (free && Keybinds.Clipboard.Paste.IsNewPressed())
            {
                PasteClipboard();
                return;
            }
            _tools[_currentTool].HandleInput(_aim, free);
        }

        void EndDrag()
        {
            _camera.EndDrag();
            DrawMouseCursor = true;
        }

        protected override void OnClosed(bool isUnloading)
        {
            EditorConfirm.SetHost(null);
            var session = MyAPIGateway.Session;
            if (_restoreCamera && !isUnloading && session != null && _character != null && !_character.MarkedForClose)
            {
                session.SetCameraController(MyCameraControllerEnum.Entity, _character);
                if (session.CameraController != null)
                    session.CameraController.IsInFirstPersonView = _wasFirstPerson;
            }
            if (session != null && session.Config != null)
                MyVisualScriptLogicProvider.ShowHud(session.Config.HudState != 0, 0);
            if (!isUnloading)
            {
                JobClient.Notify(new EditorParkPacket { Park = false });
                AudioHelper.Play(AudioHelper.HudClick);
            }
            _tree?.ResetInput();
            AcruxAppSession.Tools?.SetSuspended(false);
            foreach (IEditorTool tool in _tools)
                tool.Cancel();
            _tools.Clear();
            _aim.Clear();
            if (_grid != null)
                _grid.OnGridMerge -= OnGridMerge;
            _mergedInto = null;
            _cameraHolds = 0;
            _weatherIds = null;
            _placement?.Dispose();
            _placement = null;
            _shapePlacement?.Dispose();
            _shapePlacement = null;
            _textPlacement?.Dispose();
            _textPlacement = null;
            _selection?.Dispose();
            _selection = null;
            _clipboard?.Dispose();
            _clipboard = null;
            _environment = null;
            _operations?.Dispose();
            _operations = null;
            _fill = null;
            _layout?.Save();
            _layout = null;
            _view?.Dispose();
            _tree = null;
            _view = null;
            _model = null;
            _settings = null;
            _shownSettings = null;
            _input = null;
            _toolItems.Clear();
            _gizmoHints.Clear();
            _hints.Clear();
            _character = null;
            _grid = null;
            if (_shown == this)
                _shown = null;
        }

        // The first block along the view; in third person the ray starts behind the character, which it passes.
        static IMyCubeGrid AimedGrid(MatrixD view)
        {
            Hits.Clear();
            MyAPIGateway.Physics.CastRay(view.Translation, view.Translation + view.Forward * REACH, Hits);
            foreach (IHitInfo hit in Hits)
            {
                if (hit.HitEntity is IMyCharacter)
                    continue;
                Vector3I cell;
                IMySlimBlock block = AimHit.GetBlock(hit, out cell);
                Hits.Clear();
                return block != null ? block.CubeGrid : null;
            }
            Hits.Clear();
            return null;
        }

        bool CanStayOpen()
        {
            var session = MyAPIGateway.Session;
            if (session == null || !CreativeState.IsCreative || _character == null || _character.IsDead ||
                _character.MarkedForClose)
                return false;
            IMyEntity controlled = session.ControlledObject?.Entity;
            return controlled == _character && (object)session.CameraController == MySpectator.Static &&
                   MySpectator.Static.SpectatorCameraMovement == MySpectatorCameraMovementEnum.None;
        }
    }
}
