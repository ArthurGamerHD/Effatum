using System;
using System.Collections.Generic;
using BuildersToolkit.Client.Editing;
using BuildersToolkit.Client.Editor.ToolSettings;
using BuildersToolkit.Client.Hud;
using BuildersToolkit.Client.Networking;
using BuildersToolkit.Client.Tools;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Common.Networking;
using Sandbox.Definitions;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ObjectBuilders;
using VRage.Utils;
using VRageMath;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>
    /// A text floating on the context grid as impostors of its symbol blocks, moved and turned by a gizmo on its centre
    /// until pasted or dropped. The Text tool starts one; its settings change the text live while it floats. The server
    /// builds the text from its spec, not from the blocks shown.
    /// </summary>
    sealed class TextPlacement : IEditorPlacement, IGizmoTarget
    {
        const float FRAME_WALL_ALPHA = 0.15f;
        const float UNSUPPORTED_WALL_ALPHA = 0.3f;
        // The grid may change under a text that stays put.
        const int SUPPORT_FRAMES = 30;

        readonly IMyCubeGrid _grid;
        readonly Func<EditorFill> _fill;
        readonly BlockPreview _preview = new BlockPreview();
        readonly MirrorPreview _mirrored = new MirrorPreview();
        readonly CellGizmo _gizmo;
        // The characters of _spec, which moves with its anchor.
        readonly List<TextCell> _cells = new List<TextCell>();
        // The text's copy in each symmetry mirror (an empty one where it is left out), and every character of them all.
        List<List<TextCell>> _copies = new List<List<TextCell>>();
        readonly List<TextCell> _all = new List<TextCell>();
        int _shownCopies;
        readonly List<Vector3I> _unsupported = new List<Vector3I>();
        int _supportFrames;
        TextSettings _settings;
        TextSpec _spec;
        TextSpec _dragSpec;
        BoundingBoxI _dragBox;
        bool _awaitingPaste;
        // The impostors are built for a spec, skin and colour, and slide with the anchor.
        bool _previewValid;
        TextSpec _shownSpec;
        MyStringHash _shownSkin;
        Vector3 _shownColor;
        bool _marksValid;
        Vector3I _markedAnchor;
        bool _markedKeepExisting;

        /// <param name="fill">The Fill window's choices: the text's skin and colour.</param>
        public TextPlacement(IMyCubeGrid grid, Func<EditorFill> fill)
        {
            _grid = grid;
            _fill = fill;
            _gizmo = new CellGizmo(grid, this);
        }

        public bool IsActive => _settings != null;

        /// <summary>The blocks the floating text has, its copies in the symmetry mirrors included.</summary>
        public int Count => _all.Count;

        /// <summary>The floating text's characters with no block to hold on to, left out if pasted.</summary>
        public int UnsupportedCount => _unsupported.Count;

        public bool IsLoading => IsActive && (_preview.IsLoading || _mirrored.IsLoading);

        /// <summary>The text starts at the cell <paramref name="anchor"/> (<see cref="TextSpec.Anchor"/>).</summary>
        public void Begin(TextSettings settings, Vector3I anchor, Vector3I right, Vector3I up)
        {
            _settings = settings;
            _mirrored.Sync(_grid);
            SetSpec(settings.Spec(anchor, right, up));
            _awaitingPaste = false;
            _previewValid = false;
            _marksValid = false;
            _gizmo.Reset();
        }

        public void End()
        {
            _settings = null;
            _awaitingPaste = false;
            _cells.Clear();
            _copies.Clear();
            _all.Clear();
            _unsupported.Clear();
            _gizmo.Cancel();
            _preview.Clear();
            _mirrored.Clear();
        }

        public bool HandleInput(EditorAim aim, bool free)
        {
            return IsActive && _gizmo.HandleInput(aim, free);
        }

        public void Paste(bool keepPlacing)
        {
            if (!IsActive || _awaitingPaste)
                return;
            EditorFill fill = _fill();
            if (fill == null)
                return;
            ReadSettings();
            if (_cells.Count == 0)
            {
                FailureToast.Show("Type a text in the tool's settings first");
                return;
            }
            _awaitingPaste = true;
            TextSettings pasted = _settings;
            JobClient.Send(new TextJobPacket
            {
                GridId = _grid.EntityId,
                Text = _spec.Text,
                Anchor = _spec.Anchor,
                Right = _spec.Right,
                Up = _spec.Up,
                Align = (int)_spec.Align,
                LetterSpacing = _spec.LetterSpacing,
                LineSpacing = _spec.LineSpacing,
                ColorMaskHsv = fill.ColorMaskHsv,
                SkinSubtypeId = fill.Skin.String,
                KeepExisting = PlacementOptions.KeepExisting,
                UseSymmetry = LocalSymmetry.IsOn
            }, result =>
            {
                if (_settings != pasted)
                    return;
                _awaitingPaste = false;
                if (!result.Success)
                    return;
                if (keepPlacing)
                    _marksValid = false;
                else
                    End();
            });
        }

        public void Draw()
        {
            if (!IsActive)
                return;
            if (_grid.MarkedForClose)
            {
                End();
                return;
            }
            ReadSettings();
            RefreshPreview();
            _preview.Update();
            _mirrored.Update();
            BoundingBoxI box = Box;
            SelectionContext.DrawRegion(_grid, box.Min, box.Max, FRAME_WALL_ALPHA);
            for (int i = 0; i < _copies.Count; i++)
            {
                if (_copies[i].Count == 0)
                    continue;
                BoundingBoxI copy = _mirrored.Mirrors[i].Transform(box.Min, box.Max);
                SelectionContext.DrawRegion(_grid, copy.Min, copy.Max, FRAME_WALL_ALPHA);
            }
            foreach (Vector3I cell in _unsupported)
                SelectionContext.DrawRegion(_grid, cell, cell, Color.Red, UNSUPPORTED_WALL_ALPHA, 0.02);
            _gizmo.Draw();
        }

        BoundingBoxI Box => TextCells.Bounds(_spec, _cells);

        // All but where it stands, which the gizmo moves.
        void ReadSettings()
        {
            TextSpec set = _settings.Spec(_spec.Anchor, _spec.Right, _spec.Up);
            if (!SameText(set, _spec))
                SetSpec(set);
        }

        void SetSpec(TextSpec spec)
        {
            _spec = spec;
            TextCells.GetCells(_spec, _cells);
            _copies = TextCells.GetCopies(_spec, _cells, _mirrored.Mirrors);
            _all.Clear();
            _all.AddRange(_cells);
            foreach (List<TextCell> copy in _copies)
                _all.AddRange(copy);
        }

        // Which copies stand, a bit each: moving the text may bring one in or leave it out.
        int StandingCopies()
        {
            int standing = 0;
            for (int i = 0; i < _copies.Count; i++)
                if (_copies[i].Count > 0)
                    standing |= 1 << i;
            return standing;
        }

        void RefreshPreview()
        {
            EditorFill fill = _fill();
            if (fill == null)
                return;
            if (_mirrored.Sync(_grid))
            {
                SetSpec(_spec);
                _previewValid = false;
            }
            int standing = StandingCopies();
            if (!_previewValid || standing != _shownCopies || !SameText(_shownSpec, _spec) || _shownSkin != fill.Skin ||
                _shownColor != fill.ColorMaskHsv)
            {
                _shownSpec = _spec;
                _shownSkin = fill.Skin;
                _shownColor = fill.ColorMaskHsv;
                _previewValid = true;
                _marksValid = false;
                _shownCopies = standing;
                _preview.Show(_grid, Impostors(_cells), null);
                var copies = new List<List<MyObjectBuilder_CubeBlock>>(_copies.Count);
                foreach (List<TextCell> copy in _copies)
                    copies.Add(Impostors(copy));
                _mirrored.Show(_grid, _mirrored.Mirrors, copies);
            }
            _preview.Offset = _spec.Anchor - _shownSpec.Anchor;
            _mirrored.SetOffset(_spec.Anchor - _shownSpec.Anchor);
            MarkReplaced();
        }

        List<MyObjectBuilder_CubeBlock> Impostors(List<TextCell> cells)
        {
            var impostors = new List<MyObjectBuilder_CubeBlock>(cells.Count);
            foreach (TextCell cell in cells)
            {
                MyDefinitionId id = TextCells.BlockId(cell.Character, _grid.GridSizeEnum);
                MyCubeBlockDefinition definition;
                if (!MyDefinitionManager.Static.TryGetCubeBlockDefinition(id, out definition))
                    continue;
                var builder = MyObjectBuilderSerializer.CreateNewObject(id) as MyObjectBuilder_CubeBlock;
                if (builder == null)
                    continue;
                builder.Min = cell.Cell;
                builder.BlockOrientation = cell.Orientation;
                builder.ColorMaskHSV = _shownColor;
                builder.SkinSubtypeId = _shownSkin.String;
                impostors.Add(builder);
            }
            return impostors;
        }

        void MarkReplaced()
        {
            bool keepExisting = PlacementOptions.KeepExisting;
            if (_marksValid && _markedAnchor == _spec.Anchor && _markedKeepExisting == keepExisting)
            {
                if (++_supportFrames >= SUPPORT_FRAMES)
                    FindUnsupported();
                return;
            }
            FindUnsupported();
            _marksValid = true;
            _markedAnchor = _spec.Anchor;
            _markedKeepExisting = keepExisting;
            var replaced = new HashSet<IMySlimBlock>();
            if (!keepExisting)
            {
                foreach (TextCell cell in _all)
                {
                    IMySlimBlock existing = _grid.GetCubeBlock(cell.Cell);
                    if (existing != null)
                        replaced.Add(existing);
                }
            }
            _preview.ShowReplaced(replaced);
        }

        // As the server finds them: a character left out for a taken cell (Keep Existing) needs nothing.
        void FindUnsupported()
        {
            _supportFrames = 0;
            _unsupported.Clear();
            var support = new SurfaceSupport();
            var replaced = new HashSet<IMySlimBlock>();
            foreach (TextCell cell in _all)
            {
                MyCubeBlockDefinition definition;
                IMySlimBlock existing = _grid.GetCubeBlock(cell.Cell);
                if (PlacementOptions.KeepExisting && existing != null ||
                    !MyDefinitionManager.Static.TryGetCubeBlockDefinition(
                        TextCells.BlockId(cell.Character, _grid.GridSizeEnum), out definition))
                    continue;
                support.Add(definition, cell.Cell, cell.Orientation);
                if (existing != null)
                    replaced.Add(existing);
            }
            support.Begin(_grid, replaced);
            for (int i = 0; i < support.Count; i++)
            {
                Vector3I min;
                if (!support.IsSupported(i, out min))
                    _unsupported.Add(min);
            }
        }

        // All but the anchor, which the impostors follow by their offset.
        static bool SameText(TextSpec a, TextSpec b)
        {
            return a.Text == b.Text && a.Right == b.Right && a.Up == b.Up && a.Align == b.Align &&
                   a.LetterSpacing == b.LetterSpacing && a.LineSpacing == b.LineSpacing;
        }

        bool IGizmoTarget.HasNodes => IsActive;

        int IGizmoTarget.NodeCount => 1;

        int IGizmoTarget.DefaultNode => 0;

        Vector3D IGizmoTarget.NodeLocal(int node)
        {
            BoundingBoxI box = Box;
            return ((Vector3D)box.Min + (Vector3D)box.Max) * 0.5 * _grid.GridSize;
        }

        void IGizmoTarget.BeginDrag()
        {
            _dragSpec = _spec;
            _dragBox = Box;
        }

        bool IGizmoTarget.Resizes(int node) => false;

        void IGizmoTarget.Drag(int node, Vector3I offset, GizmoModifiers modifiers, Vector3I facing)
        {
            TextSpec moved = _spec;
            moved.Anchor = _dragSpec.Anchor + offset;
            SetSpec(moved);
        }

        bool IGizmoTarget.CanRotate => true;

        // About the box's centre, from where the drag began, as a clipboard's placement turns.
        void IGizmoTarget.Rotate(GridRotation turn)
        {
            TextSpec turned = _spec;
            turned.Right = turn.Transform(_dragSpec.Right);
            turned.Up = turn.Transform(_dragSpec.Up);
            turned.Anchor = Vector3I.Zero;
            SetSpec(turned);
            BoundingBoxI box = Box;
            Vector3I twice = _dragBox.Min + _dragBox.Max - box.Min - box.Max;
            turned.Anchor = new Vector3I(twice.X >> 1, twice.Y >> 1, twice.Z >> 1);
            SetSpec(turned);
        }

        public void Dispose()
        {
            End();
            _preview.Dispose();
            _mirrored.Dispose();
        }
    }
}
