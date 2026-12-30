using System;
using System.Collections.Generic;
using BuildersToolkit.Client.Editing;
using BuildersToolkit.Client.Tools;
using BuildersToolkit.Common.Grids;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>
    /// The editor's selection on its context grid, kept across tools until cleared or the editor closes. As Axiom's: the
    /// confirmed cells, built up box by box, and the box a selection tool is making, which joins them by the
    /// <see cref="Mode"/> when confirmed. The confirmed blocks are highlighted yellow; the box is a white frame over its
    /// blocks highlighted as the in-game selection.
    /// </summary>
    sealed class EditorSelection : IDisposable, IGizmoTarget
    {
        const int NODE_FIRST = 0;
        const int NODE_SECOND = 1;
        const int NODE_CENTER = 2;

        // As the in-game selection's frame (SelectionContext).
        const double INFLATE = 0.02;

        static readonly TimeSpan PaintShownFor = TimeSpan.FromSeconds(4);

        static readonly Color ConfirmedColor = new Color(255, 210, 40);

        readonly IMyCubeGrid _grid;
        readonly BlockHighlight _boxHighlight = new BlockHighlight(Color.White, true);
        readonly BlockHighlight _confirmedHighlight = new BlockHighlight(ConfirmedColor);
        readonly CellSet _confirmed = new CellSet();
        readonly List<IMySlimBlock> _found = new List<IMySlimBlock>();
        readonly List<IMySlimBlock> _inBox = new List<IMySlimBlock>();
        readonly HashSet<IMySlimBlock> _boxBlocks = new HashSet<IMySlimBlock>();
        readonly BoundingBoxI[] _boxRegion = new BoundingBoxI[1];
        SelectionMode _mode = SelectionMode.Add;
        Vector3I _dragFirst;
        Vector3I _dragSecond;
        bool _canUnconfirm;
        bool _dirty;
        DateTime _hiddenUntil;
        int _describedVersion = -1;
        string _status;
        bool _disposed;

        public EditorSelection(IMyCubeGrid grid)
        {
            _grid = grid;
            _grid.OnBlockAdded += OnBlocksChanged;
            _grid.OnBlockRemoved += OnBlocksChanged;
        }

        /// <summary>Whether a box is being made, not confirmed yet.</summary>
        public bool HasBox { get; private set; }

        /// <summary>Whether nothing is selected: no confirmed cells and no box.</summary>
        public bool IsEmpty => !HasBox && _confirmed.IsEmpty;

        /// <summary>Whether any cells are confirmed.</summary>
        public bool HasConfirmed => !_confirmed.IsEmpty;

        /// <summary>The confirmed cells, as boxes that do not overlap (min and max inclusive).</summary>
        public IList<BoundingBoxI> ConfirmedRegions => _confirmed.Boxes;

        /// <summary>Goes up with each confirm, so a dismissed options window comes back with the next.</summary>
        public int ConfirmCount { get; private set; }

        /// <summary>The box's lowest cell, inclusive.</summary>
        public Vector3I Min { get; private set; }

        /// <summary>The box's highest cell, inclusive.</summary>
        public Vector3I Max { get; private set; }

        public Vector3I Size => Max - Min + Vector3I.One;

        /// <summary>The cell the box was started from: one end of its diagonal.</summary>
        public Vector3I First { get; private set; }

        /// <summary>The cell the box was ended on, across the box from <see cref="First"/>.</summary>
        public Vector3I Second { get; private set; }

        public SelectionMode Mode
        {
            get { return _mode; }
            set
            {
                if (_mode == value)
                    return;
                _mode = value;
                Version++;
            }
        }

        /// <summary>
        /// Whether the last confirm can be taken back into a box: the box was the first confirmed and nothing changed
        /// since, as Axiom offers it.
        /// </summary>
        public bool CanUnconfirm => _canUnconfirm && !HasBox;

        /// <summary>How many blocks the box takes in, whole or in part; counted when the box or the grid changes.</summary>
        public int BoxBlockCount { get; private set; }

        /// <summary>How many blocks the confirmed cells take in, whole or in part.</summary>
        public int ConfirmedBlockCount { get; private set; }

        /// <summary>Goes up with every change to the selection or its blocks, for views to notice.</summary>
        public int Version { get; private set; }

        /// <summary>What is selected, for the footer.</summary>
        public string Status
        {
            get
            {
                if (Version != _describedVersion)
                {
                    _describedVersion = Version;
                    _status = Describe();
                }
                return _status;
            }
        }

        string Describe()
        {
            if (IsEmpty)
                return "No selection";
            string text = ConfirmedBlockCount > 0 || !HasBox ? "Selected: " + Blocks(ConfirmedBlockCount) : null;
            if (!HasBox)
                return text;
            string box = "Box: " + Size.X + " x " + Size.Y + " x " + Size.Z + ", " + Blocks(BoxBlockCount);
            return text == null ? box : text + "; " + box;
        }

        static string Blocks(int count)
        {
            return count + (count == 1 ? " block" : " blocks");
        }

        /// <summary>The box spanning two corners, each given as the cells of a block.</summary>
        public void Set(Vector3I firstMin, Vector3I firstMax, Vector3I secondMin, Vector3I secondMax)
        {
            Vector3I first, second;
            Corner(firstMin.X, firstMax.X, secondMin.X, secondMax.X, out first.X, out second.X);
            Corner(firstMin.Y, firstMax.Y, secondMin.Y, secondMax.Y, out first.Y, out second.Y);
            Corner(firstMin.Z, firstMax.Z, secondMin.Z, secondMax.Z, out first.Z, out second.Z);
            SetCorners(first, second);
        }

        /// <summary>The box between two cells, its diagonal's ends.</summary>
        public void SetCorners(Vector3I first, Vector3I second)
        {
            if (HasBox && first == First && second == Second)
                return;
            HasBox = true;
            First = first;
            Second = second;
            Min = Vector3I.Min(first, second);
            Max = Vector3I.Max(first, second);
            Changed();
        }

        // Each end takes the far side of its own block along the axis, so the box holds both blocks whole.
        static void Corner(int firstMin, int firstMax, int secondMin, int secondMax, out int first, out int second)
        {
            if (firstMin <= secondMin)
            {
                first = Math.Min(firstMin, secondMin);
                second = Math.Max(firstMax, secondMax);
            }
            else
            {
                first = Math.Max(firstMax, secondMax);
                second = Math.Min(firstMin, secondMin);
            }
        }

        /// <summary>
        /// Gives the box new bounds, each end keeping its side along each axis (where they share a cell, the first takes
        /// the low side).
        /// </summary>
        public void SetBounds(Vector3I min, Vector3I max)
        {
            max = Vector3I.Max(min, max);
            Vector3I first = HasBox ? First : min;
            Vector3I second = HasBox ? Second : max;
            Vector3I newFirst = Vector3I.Zero;
            Vector3I newSecond = Vector3I.Zero;
            for (int axis = 0; axis < 3; axis++)
            {
                bool firstLow = first[axis] <= second[axis];
                newFirst[axis] = firstLow ? min[axis] : max[axis];
                newSecond[axis] = firstLow ? max[axis] : min[axis];
            }
            SetCorners(newFirst, newSecond);
        }

        /// <summary>
        /// Axiom's Shrink: the box loses its outer layers that hold no blocks, down to the cells its blocks take.
        /// </summary>
        /// <returns>False when the box holds no block at all: it is left as it was.</returns>
        public bool Shrink()
        {
            if (!HasBox)
                return false;
            var box = new BoundingBoxI(Min, Max);
            _boxRegion[0] = box;
            _found.Clear();
            GridBlocks.GetIntersecting(_grid, _boxRegion, _found);
            if (_found.Count == 0)
                return false;
            Vector3I min = Max;
            Vector3I max = Min;
            foreach (IMySlimBlock block in _found)
            {
                min = Vector3I.Min(min, Vector3I.Max(block.Min, box.Min));
                max = Vector3I.Max(max, Vector3I.Min(block.Max, box.Max));
            }
            _found.Clear();
            SetBounds(min, max);
            return true;
        }

        /// <summary>Drops the box being made; the confirmed cells stay.</summary>
        public void ClearBox()
        {
            if (!HasBox)
                return;
            HasBox = false;
            _canUnconfirm = false;
            Changed();
        }

        /// <summary>Joins the box to the confirmed cells by the <see cref="Mode"/>.</summary>
        public void Confirm()
        {
            if (!HasBox)
                return;
            _canUnconfirm = _confirmed.IsEmpty;
            _confirmed.Apply(_mode, new BoundingBoxI(Min, Max));
            HasBox = false;
            ConfirmCount++;
            Changed();
        }

        /// <summary>Joins <paramref name="region"/> to the confirmed cells by the <see cref="Mode"/>, as Magic Select does.</summary>
        public void Apply(CellSet region)
        {
            _canUnconfirm = false;
            _confirmed.Apply(_mode, region);
            ConfirmCount++;
            Changed();
        }

        /// <summary>Takes the first confirmed box back to be made again.</summary>
        public void Unconfirm()
        {
            if (!CanUnconfirm)
                return;
            _canUnconfirm = false;
            _confirmed.Clear();
            HasBox = true;
            Changed();
        }

        public void Clear()
        {
            if (IsEmpty)
                return;
            HasBox = false;
            _canUnconfirm = false;
            _confirmed.Clear();
            Changed();
        }

        bool IGizmoTarget.HasNodes => HasBox;

        int IGizmoTarget.NodeCount => 3;

        // Where Axiom leaves its gizmo after a drag: on the box's second end.
        int IGizmoTarget.DefaultNode => NODE_SECOND;

        // An end's node is on the box's outer corner at that end; where both ends share a cell along an axis, the
        // first takes the low side and the second the high one.
        Vector3D IGizmoTarget.NodeLocal(int node)
        {
            double size = _grid.GridSize;
            switch (node)
            {
                case NODE_FIRST:
                    return new Vector3D(Side(First.X, Second.X, true), Side(First.Y, Second.Y, true),
                        Side(First.Z, Second.Z, true)) * size;
                case NODE_SECOND:
                    return new Vector3D(Side(Second.X, First.X, false), Side(Second.Y, First.Y, false),
                        Side(Second.Z, First.Z, false)) * size;
                default:
                    return ((Vector3D)Min + (Vector3D)Max) * 0.5 * size;
            }
        }

        static double Side(int cell, int other, bool lowOnTie)
        {
            bool low = lowOnTie ? cell <= other : cell < other;
            return cell + (low ? -0.5 : 0.5);
        }

        void IGizmoTarget.BeginDrag()
        {
            _dragFirst = First;
            _dragSecond = Second;
        }

        // An end's handles move that end, so the box resizes; the centre's move the whole box.
        bool IGizmoTarget.CanRotate => false;

        void IGizmoTarget.Rotate(GridRotation turn)
        {
        }

        bool IGizmoTarget.Resizes(int node) => node != NODE_CENTER;

        void IGizmoTarget.Drag(int node, Vector3I offset, GizmoModifiers modifiers, Vector3I facing)
        {
            Vector3I kept, dragged;
            switch (node)
            {
                case NODE_FIRST:
                    BoxDrag.Resize(_dragSecond, _dragFirst, offset, modifiers, out kept, out dragged);
                    SetCorners(dragged, kept);
                    break;
                case NODE_SECOND:
                    BoxDrag.Resize(_dragFirst, _dragSecond, offset, modifiers, out kept, out dragged);
                    SetCorners(kept, dragged);
                    break;
                default:
                    if ((modifiers & GizmoModifiers.Centre) == 0)
                    {
                        SetCorners(_dragFirst + offset, _dragSecond + offset);
                        break;
                    }
                    // Each end keeps the side it was on along each axis.
                    Vector3I min = Vector3I.Min(_dragFirst, _dragSecond), max = Vector3I.Max(_dragFirst, _dragSecond);
                    BoxDrag.MoveFaces(min, max, offset, facing, out kept, out dragged);
                    Vector3I low = Vector3I.Min(kept, dragged), high = Vector3I.Max(kept, dragged);
                    var first = new Vector3I(_dragFirst.X <= _dragSecond.X ? low.X : high.X,
                        _dragFirst.Y <= _dragSecond.Y ? low.Y : high.Y, _dragFirst.Z <= _dragSecond.Z ? low.Z : high.Z);
                    SetCorners(first, low + high - first);
                    break;
            }
        }

        /// <summary>Each frame with the world's billboards.</summary>
        public void Draw()
        {
            if (_disposed)
                return;
            if (_dirty)
                Recount();
            bool isHidden = DateTime.UtcNow < _hiddenUntil;
            _boxHighlight.IsHidden = isHidden;
            _confirmedHighlight.IsHidden = isHidden;
            _boxHighlight.Update();
            _confirmedHighlight.Update();
            if (HasBox)
                SelectionContext.DrawRegion(_grid, Min, Max, Color.White, 0f, INFLATE);
        }

        /// <summary>Hides the highlight for a few seconds, or until the selection changes: its blocks were painted.</summary>
        public void ShowPaint()
        {
            _hiddenUntil = DateTime.UtcNow + PaintShownFor;
        }

        // A block in both keeps the box's highlight alone: two highlights on one block blend.
        void Recount()
        {
            _dirty = false;
            _inBox.Clear();
            _boxBlocks.Clear();
            if (HasBox)
            {
                _boxRegion[0] = new BoundingBoxI(Min, Max);
                GridBlocks.GetIntersecting(_grid, _boxRegion, _inBox);
                _boxBlocks.UnionWith(_inBox);
            }
            BoxBlockCount = _inBox.Count;
            _boxHighlight.Show(_grid, _inBox);

            _found.Clear();
            if (!_confirmed.IsEmpty)
                GridBlocks.GetIntersecting(_grid, _confirmed.Boxes, _found);
            ConfirmedBlockCount = _found.Count;
            _found.RemoveAll(_boxBlocks.Contains);
            _confirmedHighlight.Show(_grid, _found);
            _found.Clear();
            _inBox.Clear();
            _boxBlocks.Clear();
            Version++;
        }

        void Changed()
        {
            _hiddenUntil = DateTime.MinValue;
            _dirty = true;
            Version++;
        }

        // An edit or an undo on the grid changes what the selection holds.
        void OnBlocksChanged(IMySlimBlock block)
        {
            if (IsEmpty)
                return;
            _dirty = true;
            Version++;
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            _grid.OnBlockAdded -= OnBlocksChanged;
            _grid.OnBlockRemoved -= OnBlocksChanged;
            _boxHighlight.Dispose();
            _confirmedHighlight.Dispose();
        }
    }
}
