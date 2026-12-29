using System;
using System.Collections.Generic;
using BuildersToolkit.Client.Editing;
using BuildersToolkit.Client.Networking;
using BuildersToolkit.Client.Tools;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Common.Networking;
using VRage.Game;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>
    /// Axiom's placement: the clipboard's blocks floating on the context grid, moved and turned by a gizmo on their
    /// centre, until pasted or dropped. Cut, Duplicate and Paste start one. The paste is the server's, of the copy it
    /// holds for the player (in the clipboard, or for Duplicate its own slot), which is the one shown.
    /// </summary>
    sealed class EditorPlacement : IEditorPlacement, IGizmoTarget
    {
        const float FRAME_WALL_ALPHA = 0.15f;

        readonly IMyCubeGrid _grid;
        readonly BlockPreview _preview = new BlockPreview();
        readonly MirrorPreview _mirrored = new MirrorPreview();
        readonly CellGizmo _gizmo;
        ClipboardContent _content;
        bool _fromDuplicate;
        Vector3I _anchor;
        GridRotation _rotation = GridRotation.Identity;
        Vector3I _dragAnchor;
        GridRotation _dragRotation;
        BoundingBoxI _dragBox;
        bool _awaitingPaste;
        bool _previewValid;
        Vector3I _shownAnchor;
        GridRotation _shownRotation;
        bool _marksValid;
        Vector3I _markedAnchor;
        bool _markedKeepExisting;

        public EditorPlacement(IMyCubeGrid grid)
        {
            _grid = grid;
            _gizmo = new CellGizmo(grid, this);
        }

        public bool IsActive => _content != null;

        public bool IsLoading => IsActive && (_preview.IsLoading || _mirrored.IsLoading);

        /// <summary>The blocks float with their box's lowest cell at <paramref name="anchor"/>.</summary>
        /// <param name="fromDuplicate">The server holds them in its duplicate slot, not the clipboard.</param>
        public void Begin(ClipboardContent content, Vector3I anchor, bool fromDuplicate)
        {
            _content = content;
            _fromDuplicate = fromDuplicate;
            _anchor = anchor;
            _rotation = GridRotation.Identity;
            _awaitingPaste = false;
            _previewValid = false;
            _marksValid = false;
            _gizmo.Reset();
        }

        public void End()
        {
            _content = null;
            _awaitingPaste = false;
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
            EditorConfirm.AskForLarge(_content.Blocks.Count * (_mirrored.Mirrors.Count + 1), () => Send(keepPlacing));
        }

        void Send(bool keepPlacing)
        {
            if (!IsActive || _awaitingPaste)
                return;
            _awaitingPaste = true;
            ClipboardContent pasted = _content;
            JobClient.Send(new PasteJobPacket
            {
                GridId = _grid.EntityId,
                Anchor = _anchor,
                RotationX = _rotation.X,
                RotationY = _rotation.Y,
                RotationZ = _rotation.Z,
                KeepExisting = PlacementOptions.KeepExisting,
                AllowPartial = PlacementOptions.AllowPartial,
                FromDuplicate = _fromDuplicate,
                UseSymmetry = LocalSymmetry.IsOn
            }, result =>
            {
                if (_content != pasted)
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
            RefreshPreview();
            _preview.Update();
            _mirrored.Update();
            BoundingBoxI box = Box;
            foreach (BoundingBoxI region in GridSymmetry.Regions(box, _mirrored.Mirrors))
                SelectionContext.DrawRegion(_grid, region.Min, region.Max, FRAME_WALL_ALPHA);
            _gizmo.Draw();
        }

        BoundingBoxI Box => Placement.Transform(_content.Box.Min, _content.Box.Max);

        CellTransform Placement => _content.Placement(_rotation, _anchor);

        // Impostors are built once per turn and slide with the anchor; the blocks a paste would replace (Keep Existing: No,
        // copied air) are marked again whenever the box moves.
        void RefreshPreview()
        {
            if (_mirrored.Sync(_grid))
                _previewValid = false;
            if (!_previewValid || !SameRotation(_shownRotation, _rotation))
            {
                CellTransform placement = Placement;
                var impostors = new List<MyObjectBuilder_CubeBlock>(_content.Blocks.Count);
                foreach (var block in _content.Blocks)
                    impostors.Add(BlockTransform.Apply(block, placement, true));
                _preview.Show(_grid, impostors, null);
                _mirrored.ShowPaste(_grid, impostors);
                _shownAnchor = _anchor;
                _shownRotation = _rotation;
                _previewValid = true;
                _marksValid = false;
            }
            _preview.Offset = _anchor - _shownAnchor;
            _mirrored.SetOffset(_anchor - _shownAnchor);

            bool keepExisting = PlacementOptions.KeepExisting;
            if (_marksValid && _markedAnchor == _anchor && _markedKeepExisting == keepExisting)
                return;
            _marksValid = true;
            _markedAnchor = _anchor;
            _markedKeepExisting = keepExisting;
            var replaced = new HashSet<IMySlimBlock>();
            var marked = new List<CellTransform> { Placement };
            foreach (CellTransform mirror in _mirrored.Mirrors)
                marked.Add(Placement.Then(mirror));
            if (!keepExisting)
            {
                foreach (var block in _content.Blocks)
                {
                    BoundingBoxI cells = Placement.Transform(block.Min, block.Max);
                    GridBlocks.GetObstacles(_grid, cells.Min, cells.Max, null, replaced);
                }
                _mirrored.GetPasteObstacles(_grid, _anchor - _shownAnchor, replaced);
            }
            foreach (CellTransform copy in marked)
                _content.GetClearedByAir(_grid, copy, replaced);
            _preview.ShowReplaced(replaced);
        }

        static bool SameRotation(GridRotation a, GridRotation b)
        {
            return a.X == b.X && a.Y == b.Y && a.Z == b.Z;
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
            _dragAnchor = _anchor;
            _dragRotation = _rotation;
            _dragBox = Box;
        }

        bool IGizmoTarget.Resizes(int node) => false;

        void IGizmoTarget.Drag(int node, Vector3I offset, GizmoModifiers modifiers, Vector3I facing)
        {
            _anchor = _dragAnchor + offset;
        }

        bool IGizmoTarget.CanRotate => true;

        // About the box's centre: where the turned box's sides differ in parity from the old ones, the half cell goes
        // to the low side. Each turn is from the drag's start, so turning back puts the box back.
        void IGizmoTarget.Rotate(GridRotation turn)
        {
            _rotation = _dragRotation.Then(turn);
            BoundingBoxI turned = _content.Placement(_rotation, Vector3I.Zero)
                .Transform(_content.Box.Min, _content.Box.Max);
            Vector3I twice = _dragBox.Min + _dragBox.Max - turned.Max;
            _anchor = new Vector3I(twice.X >> 1, twice.Y >> 1, twice.Z >> 1);
        }

        public void Dispose()
        {
            End();
            _preview.Dispose();
            _mirrored.Dispose();
        }
    }
}
