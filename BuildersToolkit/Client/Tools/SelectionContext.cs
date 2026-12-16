using BuildersToolkit.Client.Keybinding;
using BuildersToolkit.Client.Building;
using BuildersToolkit.Common.Grids;
using System;
using System.Collections.Generic;
using BuildersToolkit.Client.Editing;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;
using VRageRender;

namespace BuildersToolkit.Client.Tools
{
    /// <summary>
    /// The block selection every tool works on: the box of cells spanning two picked corner blocks. Created when a tool
    /// becomes active and disposed when it stops, so a selection never outlives its tool. Until both corners are set,
    /// the box previews what the missing corner would select at the aimed block.
    /// </summary>
    public sealed class SelectionContext : IDisposable
    {
        const double REACH = 100.0;

        // Look: a thin white frame over translucent white walls, a hair outside the blocks so it does not z-fight.
        const float LINE_WIDTH = 0.008f;
        const float WALL_ALPHA = 0.2f;
        const double INFLATE = 0.02;

        static readonly Color FirstColor = SelectionColors.First;
        static readonly Color SecondColor = SelectionColors.Second;
        const float CORNER_WALL_ALPHA = 0.25f;
        const double CORNER_INFLATE = 0.05;

        readonly BlockHighlight _firstHighlight = new BlockHighlight(SelectionColors.First);
        readonly BlockHighlight _secondHighlight = new BlockHighlight(SelectionColors.Second);
        readonly BlockHighlight _contentHighlight = new BlockHighlight(Color.White, true);
        readonly List<IMySlimBlock> _found = new List<IMySlimBlock>();
        IMyCubeGrid _watchedGrid;
        bool _highlightsDirty = true;
        bool _previewCarried;

        static readonly MyStringId Material = MyStringId.GetOrCompute("Square");

        IMyCubeGrid _grid;
        Corner _first;
        Corner _second;
        bool _disposed;

        IMyCubeGrid _aimGrid;
        Corner _aim;
        Vector3I _aimCell;
        readonly BlockPreview _preview = new BlockPreview();
        Vector3I _aimFace;

        struct Corner
        {
            public bool IsSet;
            public Vector3I Min;
            public Vector3I Max;

            public Corner(Vector3I min, Vector3I max)
            {
                IsSet = true;
                Min = min;
                Max = max;
            }
        }

        public event Action<SelectionContext> Changed;

        public bool IsComplete => _first.IsSet && _second.IsSet;

        public bool IsPicking => _first.IsSet != _second.IsSet;

        public IMyCubeGrid Grid => _grid;

        /// <summary>Inclusive; valid when <see cref="IsComplete"/>.</summary>
        public Vector3I Min => Vector3I.Min(_first.Min, _second.Min);

        /// <summary>Inclusive; valid when <see cref="IsComplete"/>.</summary>
        public Vector3I Max => Vector3I.Max(_first.Max, _second.Max);

        /// <summary>
        /// Where the selection is drawn, if not over its blocks: a tool previewing an edit (e.g. Move) sets it so the
        /// box and its corners follow the action (moved, rotated, mirrored). Reset by <see cref="Clear"/>.
        /// </summary>
        public CellTransform? DrawTransform { get; set; }

        /// <summary>
        /// Client-only impostors of the blocks the tool is manipulating (30% opacity), optionally hiding the originals.
        /// Cleared with the selection and when the tool stops being active.
        /// </summary>
        public BlockPreview Preview => _preview;

        /// <summary>
        /// Set by a tool that uses the mouse buttons itself (e.g. Move while moving): clicks no longer pick corners.
        /// The aim is still tracked.
        /// </summary>
        public bool IsLocked { get; set; }

        public IMyCubeGrid AimGrid => _aimGrid;

        public Vector3I AimCell => _aimCell;

        /// <summary>The aimed face's outward normal, as a grid axis: <see cref="AimCell"/> + this is the cell in front.</summary>
        public Vector3I AimFace => _aimFace;

        public Vector3I Size => Max - Min + Vector3I.One;

        public void HandleInput()
        {
            if (_disposed)
                return;
            DropIfGridGone();
            UpdateAim();

            var input = MyAPIGateway.Input;
            if (input == null || !_aim.IsSet || IsLocked)
                return;
            if (Keybinds.Selection.FirstCorner.IsNewPressed())
                SetCorner(ref _first, ref _second);
            else if (Keybinds.Selection.SecondCorner.IsNewPressed())
                SetCorner(ref _second, ref _first);
        }

        /// <summary>
        /// For a tool that picks corners itself (with <see cref="IsLocked"/>): sets the first or the second corner at the
        /// aimed block, as the default clicks do. False when nothing is aimed at.
        /// </summary>
        public bool PickCorner(bool second)
        {
            if (_disposed || !_aim.IsSet)
                return false;
            if (second)
                SetCorner(ref _second, ref _first);
            else
                SetCorner(ref _first, ref _second);
            return true;
        }

        /// <summary>
        /// Grows the selection to take in the aimed block: the box from its corners to the aim, corners moved to the
        /// grown box's ends. With nothing set, or the aim on another grid, starts over at the aim. False when nothing
        /// is aimed at.
        /// </summary>
        public bool ExpandToAim()
        {
            if (_disposed || !_aim.IsSet)
                return false;
            if (_aimGrid != _grid || !_first.IsSet && !_second.IsSet)
                return PickCorner(false);

            Vector3I min = _aim.Min, max = _aim.Max;
            if (_first.IsSet)
            {
                min = Vector3I.Min(min, _first.Min);
                max = Vector3I.Max(max, _first.Max);
            }

            if (_second.IsSet)
            {
                min = Vector3I.Min(min, _second.Min);
                max = Vector3I.Max(max, _second.Max);
            }

            _first = new Corner(min, min);
            _second = new Corner(max, max);
            RaiseChanged();
            return true;
        }

        /// <summary>
        /// Moves the box's face on the <paramref name="axis"/> side (a unit grid axis) out by <paramref name="cells"/>,
        /// or back in when negative, never thinner than one cell. The corners move to the box's ends. False when the
        /// selection is not complete or the box did not change.
        /// </summary>
        public bool Resize(Vector3I axis, int cells)
        {
            if (_disposed || !IsComplete || cells == 0)
                return false;
            Vector3I min = Min, max = Max;
            Vector3I size = max - min;
            if (axis.X + axis.Y + axis.Z > 0)
                max += axis * Math.Max(cells, -Vector3I.Dot(size, axis));
            else
                min += axis * Math.Max(cells, Vector3I.Dot(size, axis));
            if (min == Min && max == Max)
                return false;

            _first = new Corner(min, min);
            _second = new Corner(max, max);
            RaiseChanged();
            return true;
        }

        /// <summary>
        /// Moves every face of the box out by <paramref name="cells"/>, or back in when negative. Shrinking stops once
        /// the thinnest axis is down to one or two cells, so the box keeps its proportions and stays centred. False
        /// when the selection is not complete or the box did not change.
        /// </summary>
        public bool Inflate(int cells)
        {
            if (_disposed || !IsComplete || cells == 0)
                return false;
            Vector3I min = Min, max = Max;
            Vector3I size = max - min;
            int step = Math.Max(cells, -Math.Min(size.X, Math.Min(size.Y, size.Z)) / 2);
            if (step == 0)
                return false;

            _first = new Corner(min - step * Vector3I.One, min - step * Vector3I.One);
            _second = new Corner(max + step * Vector3I.One, max + step * Vector3I.One);
            RaiseChanged();
            return true;
        }

        public void Offset(Vector3I cells)
        {
            if (!_first.IsSet && !_second.IsSet)
                return;
            _first = Shift(_first, cells);
            _second = Shift(_second, cells);
            RaiseChanged();
        }

        static Corner Shift(Corner corner, Vector3I cells)
        {
            return corner.IsSet ? new Corner(corner.Min + cells, corner.Max + cells) : corner;
        }

        public void Clear()
        {
            _preview.Clear();
            DrawTransform = null;
            bool had = _first.IsSet || _second.IsSet;
            _grid = null;
            _first = default(Corner);
            _second = default(Corner);
            if (had)
                RaiseChanged();
        }

        public void Draw()
        {
            if (_disposed)
                return;
            DropIfGridGone();
            _preview.Update();

            UpdateHighlights();

            if (_first.IsSet || _second.IsSet)
            {
                if (IsComplete)
                {
                    BoundingBoxI box = Transformed(Min, Max);
                    DrawRegion(_grid, box.Min, box.Max, Color.White, 0f, INFLATE);
                }
                else if (_aim.IsSet && _aimGrid == _grid)
                {
                    Corner set = _first.IsSet ? _first : _second;
                    DrawRegion(_grid, Vector3I.Min(set.Min, _aim.Min), Vector3I.Max(set.Max, _aim.Max), CycleColor(),
                        WALL_ALPHA, INFLATE);
                }

                DrawCorner(_first, FirstColor, _firstHighlight.IsShown);
                DrawCorner(_second, SecondColor, _secondHighlight.IsShown);
            }
            else if (_aim.IsSet)
                DrawRegion(_aimGrid, _aim.Min, _aim.Max, WALL_ALPHA);
        }

        void UpdateHighlights()
        {
            WatchGrid(_grid);

            // Drawn elsewhere, the selection's blocks are there as the preview's impostors, highlighted already.
            bool previewCarries = DrawTransform.HasValue && _preview.IsShown;
            if (previewCarries != _previewCarried)
            {
                _previewCarried = previewCarries;
                _highlightsDirty = true;
            }

            if (_highlightsDirty)
            {
                _highlightsDirty = false;
                ShowCorner(_firstHighlight, _first);
                ShowCorner(_secondHighlight, _second);
                _found.Clear();
                if (IsComplete && !previewCarries)
                    GridBlocks.GetIntersecting(_grid, new[] { new BoundingBoxI(Min, Max) }, _found);
                // The corner blocks keep their own blue and red: two highlights on one block blend.
                RemoveCorner(_first);
                RemoveCorner(_second);
                _contentHighlight.Show(_grid, _found);
                _found.Clear();
            }

            _firstHighlight.Transform = DrawTransform;
            _secondHighlight.Transform = DrawTransform;
            _contentHighlight.Transform = DrawTransform;
            _firstHighlight.Update();
            _secondHighlight.Update();
            _contentHighlight.Update();
        }

        void RemoveCorner(Corner corner)
        {
            IMySlimBlock block = corner.IsSet && _grid != null ? _grid.GetCubeBlock(corner.Min) : null;
            if (block != null)
                _found.Remove(block);
        }

        void ShowCorner(BlockHighlight highlight, Corner corner)
        {
            IMySlimBlock block = corner.IsSet && _grid != null ? _grid.GetCubeBlock(corner.Min) : null;
            if (block == null)
            {
                highlight.Clear();
                return;
            }

            highlight.Show(_grid, new[] { block });
        }

        void ClearHighlights()
        {
            _firstHighlight.Clear();
            _secondHighlight.Clear();
            _contentHighlight.Clear();
        }

        // Blocks added or removed on the selection's grid (an edit, an undo) change what is highlighted.
        void WatchGrid(IMyCubeGrid grid)
        {
            if (grid == _watchedGrid)
                return;
            if (_watchedGrid != null)
            {
                _watchedGrid.OnBlockAdded -= OnGridBlocksChanged;
                _watchedGrid.OnBlockRemoved -= OnGridBlocksChanged;
            }

            _watchedGrid = grid;
            if (grid != null)
            {
                grid.OnBlockAdded += OnGridBlocksChanged;
                grid.OnBlockRemoved += OnGridBlocksChanged;
            }

            _highlightsDirty = true;
        }

        void OnGridBlocksChanged(IMySlimBlock block)
        {
            _highlightsDirty = true;
        }

        // Post-processing billboards come after the highlight pass (MyRender11: MyHighlight.Run, then RenderPostPP),
        // so the content's highlight cannot cover a corner, whichever order the game draws highlights in. A
        // highlighted corner gets a frame in its colour; one on an empty cell its tinted box.
        void DrawCorner(Corner corner, Color color, bool highlighted)
        {
            if (!corner.IsSet)
                return;
            BoundingBoxI box = Transformed(corner.Min, corner.Max);
            if (highlighted)
                DrawRegion(_grid, box.Min, box.Max, color, 0f, CORNER_INFLATE, true, color,
                    MyBillboard.BlendTypeEnum.PostPP);
            else
                DrawRegion(_grid, box.Min, box.Max, color, CORNER_WALL_ALPHA, CORNER_INFLATE, false, null,
                    MyBillboard.BlendTypeEnum.PostPP);
        }

        BoundingBoxI Transformed(Vector3I min, Vector3I max)
        {
            return DrawTransform.HasValue ? DrawTransform.Value.Transform(min, max) : new BoundingBoxI(min, max);
        }

        static Color CycleColor()
        {
            return SelectionColors.Cycle();
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            _preview.Dispose();
            WatchGrid(null);
            _firstHighlight.Dispose();
            _secondHighlight.Dispose();
            _contentHighlight.Dispose();
            _grid = null;
            _aimGrid = null;
            _first = default(Corner);
            _second = default(Corner);
            _aim = default(Corner);
            IsLocked = false;
            Changed = null;
        }

        // Sets a corner at the aimed block. A corner on another grid starts over there: the other corner is dropped.
        void SetCorner(ref Corner corner, ref Corner other)
        {
            if (_aimGrid != _grid)
            {
                _grid = _aimGrid;
                other = default(Corner);
            }

            corner = _aim;
            RaiseChanged();
        }

        void UpdateAim()
        {
            _aim = default(Corner);
            _aimGrid = null;
            var camera = MyAPIGateway.Session != null ? MyAPIGateway.Session.Camera : null;
            if (camera == null || MyAPIGateway.Physics == null)
                return;

            MatrixD view = camera.WorldMatrix;
            IHitInfo hit;
            if (!MyAPIGateway.Physics.CastRay(view.Translation, view.Translation + view.Forward * REACH, out hit) ||
                hit == null)
                return;
            Vector3I cell;
            IMySlimBlock block = AimHit.GetBlock(hit, out cell);
            if (block == null)
                return;

            IMyCubeGrid grid = block.CubeGrid;
            _aimGrid = grid;
            _aim = new Corner(block.Min, block.Max);
            _aimCell = cell;
            _aimFace = Vector3I.Round(Vector3D.TransformNormal((Vector3D)hit.Normal, MatrixD.Transpose(grid.WorldMatrix)));
        }

        void DropIfGridGone()
        {
            if (_grid != null && (_grid.MarkedForClose || _grid.Closed))
                Clear();
        }

        public static void DrawRegion(IMyCubeGrid grid, Vector3I min, Vector3I max, float wallAlpha)
        {
            DrawRegion(grid, min, max, Color.White, wallAlpha, INFLATE);
        }

        /// <summary>
        /// Draws cells <paramref name="min"/>..<paramref name="max"/> as a thin white frame over walls tinted
        /// <paramref name="color"/> at <paramref name="wallAlpha"/>, <paramref name="inflate"/> metres outside the cells.
        /// <paramref name="drawFrame"/> false leaves the frame out: the walls alone.
        /// </summary>
        public static void DrawRegion(IMyCubeGrid grid, Vector3I min, Vector3I max, Color color, float wallAlpha,
            double inflate, bool drawFrame = true, Color? frameColor = null,
            MyBillboard.BlendTypeEnum blend = MyBillboard.BlendTypeEnum.Standard)
        {
            if (grid == null)
                return;
            double half = grid.GridSize * 0.5;
            var box = new BoundingBoxD((Vector3D)min * grid.GridSize - half, (Vector3D)max * grid.GridSize + half)
                .Inflate(inflate);
            MatrixD matrix = grid.WorldMatrix;
            Color wall = color * wallAlpha;
            Color line = frameColor ?? Color.White;
            if (wallAlpha > 0f)
                MySimpleObjectDraw.DrawTransparentBox(ref matrix, ref box, ref wall, MySimpleObjectRasterizer.Solid, 1,
                    LINE_WIDTH, Material, null, false, -1, blend);
            if (drawFrame)
                MySimpleObjectDraw.DrawTransparentBox(ref matrix, ref box, ref line,
                    MySimpleObjectRasterizer.Wireframe, 1, LINE_WIDTH, null, Material, false, -1, blend);
        }

        void RaiseChanged()
        {
            _highlightsDirty = true;
            var changed = Changed;
            if (changed != null)
                changed(this);
        }
    }
}
