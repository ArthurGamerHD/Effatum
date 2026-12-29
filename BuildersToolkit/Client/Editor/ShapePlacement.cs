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
using ParallelTasks;
using Sandbox.Definitions;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ObjectBuilders;
using VRage.Utils;
using VRageMath;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>
    /// A shape floating on the context grid as impostors of its real blocks, moved and turned by a gizmo on its centre
    /// until pasted or dropped, as a clipboard's placement. The Shape tool starts one; its settings change the shape
    /// live while it floats. The server builds the shape from its spec, not from the blocks shown.
    /// </summary>
    sealed class ShapePlacement : IEditorPlacement, IGizmoTarget
    {
        const float FRAME_WALL_ALPHA = 0.15f;
        const float TOO_BIG_WALL_ALPHA = 0.3f;
        const int NODE_MIN = 0;
        const int NODE_MAX = 1;
        const int NODE_CENTRE = 2;

        readonly IMyCubeGrid _grid;
        readonly Func<EditorFill> _fill;
        readonly BlockPreview _preview = new BlockPreview();
        readonly MirrorPreview _mirrored = new MirrorPreview();
        readonly CellGizmo _gizmo;
        readonly List<ShapeBlock> _blocks = new List<ShapeBlock>();
        // The fill block's armor family, found again when the block changes.
        MyDefinitionId _familyOf;
        Dictionary<MyCubeTopology, MyCubeBlockDefinition> _family;
        ShapeSettings _settings;
        ShapeSpec _spec;
        Vector3I _dragAnchor;
        Vector3I _dragFace;
        bool _dragSwap;
        // A quarter turn about the face's axis swaps the shape's width and depth on the grid, which the settings keep
        // as they were.
        bool _swapAcross;
        BoundingBoxI _dragBox;
        bool _awaitingPaste;
        // The impostors are built for a spec, its block, skin and colour, and slide with the anchor.
        bool _previewValid;
        ShapeSpec _shownSpec;
        MyDefinitionId _shownBlock;
        MyStringHash _shownSkin;
        Vector3 _shownColor;
        // A shape is worked out on a worker thread, the impostors shown meanwhile being the last ones.
        Task _solving;
        bool _isSolving;
        List<ShapeBlock> _solved;
        List<MyObjectBuilder_CubeBlock> _solvedImpostors;
        List<List<MyObjectBuilder_CubeBlock>> _solvedCopies;
        List<CellTransform> _solvingMirrors;
        // The copies shown are for other mirrors than the grid has now.
        bool _mirrorsStale;
        ShapeCancel _solvingCancel;
        ShapeSpec _solvingSpec;
        MyCubeBlockDefinition _solvingBlock;
        Dictionary<MyCubeTopology, MyCubeBlockDefinition> _solvingFamily;
        MyStringHash _solvingSkin;
        Vector3 _solvingColor;
        bool _marksValid;
        Vector3I _markedAnchor;
        bool _markedKeepExisting;

        /// <param name="fill">The Fill window's choices: the shape's block, skin and colour.</param>
        public ShapePlacement(IMyCubeGrid grid, Func<EditorFill> fill)
        {
            _grid = grid;
            _fill = fill;
            _gizmo = new CellGizmo(grid, this);
        }

        public bool IsActive => _settings != null;

        /// <summary>The cells the shape covers where it floats now, with its copies in the symmetry mirrors.</summary>
        public int Count { get; private set; }

        // At most: the copies may share cells with the shape.
        int Most => _blocks.Count * (_mirrored.Mirrors.Count + 1);

        /// <summary>The shape stands on the cell <paramref name="anchor"/>, growing along <paramref name="face"/>.</summary>
        public void Begin(ShapeSettings settings, Vector3I anchor, Vector3I face)
        {
            _settings = settings;
            _spec = new ShapeSpec { Anchor = anchor, Face = face };
            _swapAcross = false;
            ReadSettings();
            _awaitingPaste = false;
            _previewValid = false;
            _marksValid = false;
            _gizmo.Reset();
        }

        public void End()
        {
            _settings = null;
            _awaitingPaste = false;
            _blocks.Clear();
            Count = 0;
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
            ReadSettings();
            EditorFill fill = _fill();
            MyCubeBlockDefinition block = fill?.Block;
            if (block == null)
            {
                FailureToast.Show("No one-cell block of this grid size to build with");
                return;
            }
            if (Most > EditLimits.MAX_BLOCKS)
            {
                FailureToast.Show("The shape has " + Most + " blocks: at most " + EditLimits.MAX_BLOCKS +
                                  " at once");
                return;
            }
            EditorConfirm.AskForLarge(Count, () => Send(keepPlacing));
        }

        void Send(bool keepPlacing)
        {
            if (!IsActive || _awaitingPaste)
                return;
            EditorFill fill = _fill();
            MyCubeBlockDefinition block = fill?.Block;
            if (block == null)
                return;
            _awaitingPaste = true;
            ShapeSettings pasted = _settings;
            JobClient.Send(new ShapeJobPacket
            {
                GridId = _grid.EntityId,
                Kind = (int)_spec.Kind,
                Anchor = _spec.Anchor,
                Face = _spec.Face,
                Size = _spec.Size,
                Hollow = _spec.Hollow,
                Thickness = _spec.Thickness,
                Parameter = _spec.Parameter,
                Parameter2 = _spec.Parameter2,
                SeparateHv = _spec.SeparateHv,
                Smooth = _spec.Smooth,
                TypeId = block.Id.TypeId.ToString(),
                SubtypeId = block.Id.SubtypeName,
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
            BoundingBoxI box = ShapeCells.Bounds(_spec);
            if (Most > EditLimits.MAX_BLOCKS)
                SelectionContext.DrawRegion(_grid, box.Min, box.Max, Color.Red, TOO_BIG_WALL_ALPHA, 0.02);
            else
                foreach (BoundingBoxI region in GridSymmetry.Regions(box, _mirrored.Mirrors))
                    SelectionContext.DrawRegion(_grid, region.Min, region.Max, FRAME_WALL_ALPHA);
            _gizmo.Draw();
        }

        // All but where it stands, which the gizmo moves. A turn may have swapped the sizes across the face.
        void ReadSettings()
        {
            ShapeSpec set = _settings.Spec(_spec.Anchor, _spec.Face);
            if (_swapAcross)
                set.Size = new Vector3I(set.Size.Z, set.Size.Y, set.Size.X);
            _spec = set;
        }

        // Impostors are built again when the shape, its block, skin or colour changes, and slide with the anchor; the blocks
        // a build would replace (Keep Existing: No) are marked again whenever the shape moves.
        void RefreshPreview()
        {
            EditorFill fill = _fill();
            if (fill == null)
                return;
            MyCubeBlockDefinition block = fill.Block;
            MyStringHash skin = fill.Skin;
            Vector3 color = fill.ColorMaskHsv;
            MyDefinitionId blockId = block != null ? block.Id : default(MyDefinitionId);
            bool mirrorsChanged = _mirrored.Sync(_grid);
            _mirrorsStale |= mirrorsChanged;
            // A change while the shape is worked out stops that work: its answer is out of date.
            if (_isSolving && !_solvingCancel.IsCancelled &&
                (mirrorsChanged || !SameShape(_solvingSpec, _spec) || blockId != (_solvingBlock != null ? _solvingBlock.Id : default(MyDefinitionId)) ||
                 skin != _solvingSkin || color != _solvingColor))
            {
                _solvingCancel.Cancel();
                _preview.CancelLoading();
                _mirrored.CancelLoading();
            }
            if (_isSolving && _solving.IsComplete)
            {
                if (_solvingCancel.IsCancelled)
                    _isSolving = false;
                else
                    ShowSolved();
            }
            if (!_isSolving && (!_previewValid || _mirrorsStale || !SameShape(_shownSpec, _spec) || blockId != _shownBlock ||
                                skin != _shownSkin || color != _shownColor))
            {
                _preview.CancelLoading();
                _mirrored.CancelLoading();
                var cancel = new ShapeCancel();
                _solvingCancel = cancel;
                _solvingSpec = _spec;
                _solvingBlock = block;
                _solvingFamily = FamilyOf(block);
                ulong player = MyAPIGateway.Multiplayer.MyId;
                MyCubeBlockDefinition column =
                    ArmorFamily.Column(block, piece => MyAPIGateway.DLC.HasDefinitionDLC(piece, player));
                ShapeExtras extras = ArmorFamily.Extras(_solvingFamily);
                if (column == null)
                    extras &= ~ShapeExtras.Columns;
                _solvingSkin = skin;
                _solvingColor = color;
                var solved = new List<ShapeBlock>();
                var impostors = new List<MyObjectBuilder_CubeBlock>();
                _solved = solved;
                _solvedImpostors = impostors;
                var copies = new List<List<MyObjectBuilder_CubeBlock>>();
                _solvedCopies = copies;
                var mirrors = new List<CellTransform>(_mirrored.Mirrors);
                _solvingMirrors = mirrors;
                ShapeSpec spec = _spec;
                Dictionary<MyCubeTopology, MyCubeBlockDefinition> family = _solvingFamily;
                List<ArmorPiece> pieces = ArmorShapes.Pieces(family.Keys);
                // A shape too large to place shows only its red bounds.
                _solving = MyAPIGateway.Parallel.Start(() =>
                {
                    ShapeCells.GetBlocks(spec, pieces, solved, cancel, null, extras);
                    if (cancel.IsCancelled || solved.Count * (mirrors.Count + 1) > EditLimits.MAX_BLOCKS)
                        return;
                    Impostors(solved, block, family, column, color, skin, impostors);
                    copies.AddRange(MirrorPreview.Copies(impostors, mirrors));
                });
                _isSolving = true;
            }
            if (!_previewValid)
                return;
            _preview.Offset = _spec.Anchor - _shownSpec.Anchor;
            _mirrored.SetOffset(_spec.Anchor - _shownSpec.Anchor);
            MarkReplaced();
        }

        /// <summary>Whether the shape or its preview is still being worked out: the editor shows a loading wheel.</summary>
        public bool IsLoading => IsActive && (_isSolving || _preview.IsLoading);

        // On the solving thread: the preview's blocks, built from the shape's cells.
        static void Impostors(List<ShapeBlock> blocks, MyCubeBlockDefinition block,
            Dictionary<MyCubeTopology, MyCubeBlockDefinition> family, MyCubeBlockDefinition column, Vector3 color,
            MyStringHash skin, List<MyObjectBuilder_CubeBlock> impostors)
        {
            if (block == null)
                return;
            foreach (ShapeBlock shaped in blocks)
            {
                MyCubeBlockDefinition piece;
                if (shaped.Column)
                    piece = column;
                else if (!family.TryGetValue(shaped.Topology, out piece))
                    piece = block;
                var builder = MyObjectBuilderSerializer.CreateNewObject(piece.Id) as MyObjectBuilder_CubeBlock;
                if (builder == null)
                    return;
                builder.Min = shaped.Cell;
                builder.BlockOrientation = shaped.Orientation;
                builder.ColorMaskHSV = color;
                builder.SkinSubtypeId = skin.String;
                impostors.Add(builder);
            }
        }

        void ShowSolved()
        {
            _isSolving = false;
            if (_solving.Exceptions != null && _solving.Exceptions.Length > 0)
            {
                MyLog.Default.WriteLine("Effatum: the shape failed: " + _solving.Exceptions[0]);
                return;
            }
            _blocks.Clear();
            _blocks.AddRange(_solved);
            MyCubeBlockDefinition block = _solvingBlock;
            Vector3 color = _solvingColor;
            MyStringHash skin = _solvingSkin;
            _preview.Show(_grid, _solvedImpostors, null);
            _mirrored.Show(_grid, _solvingMirrors, _solvedCopies);
            _shownSpec = _solvingSpec;
            _shownBlock = block != null ? block.Id : default(MyDefinitionId);
            _shownSkin = skin;
            _shownColor = color;
            _previewValid = true;
            _mirrorsStale = false;
            _marksValid = false;
        }

        void MarkReplaced()
        {
            bool keepExisting = PlacementOptions.KeepExisting;
            if (_marksValid && _markedAnchor == _spec.Anchor && _markedKeepExisting == keepExisting)
                return;
            _marksValid = true;
            _markedAnchor = _spec.Anchor;
            _markedKeepExisting = keepExisting;
            var cells = new HashSet<Vector3I>(Vector3I.Comparer);
            bool mirrors = _mirrored.Mirrors.Count > 0 && Most <= EditLimits.MAX_BLOCKS;
            var replaced = new HashSet<IMySlimBlock>();
            Vector3I offset = _spec.Anchor - _shownSpec.Anchor;
            if (!keepExisting || mirrors)
                foreach (ShapeBlock shaped in _blocks)
                {
                    Vector3I cell = shaped.Cell + offset;
                    Mark(cell, keepExisting, replaced);
                    if (!mirrors)
                        continue;
                    cells.Add(cell);
                    foreach (CellTransform mirror in _mirrored.Mirrors)
                    {
                        Vector3I image = mirror.Transform(cell);
                        if (cells.Add(image))
                            Mark(image, keepExisting, replaced);
                    }
                }
            Count = mirrors ? cells.Count : Most;
            _preview.ShowReplaced(replaced);
        }

        void Mark(Vector3I cell, bool keepExisting, HashSet<IMySlimBlock> replaced)
        {
            IMySlimBlock existing = keepExisting ? null : _grid.GetCubeBlock(cell);
            if (existing != null)
                replaced.Add(existing);
        }

        // As the server finds it, the DLCs being the local player's: a smoothed shape's edges use its pieces. Only the
        // block itself while it is not armor.
        Dictionary<MyCubeTopology, MyCubeBlockDefinition> FamilyOf(MyCubeBlockDefinition block)
        {
            if (block == null)
                return new Dictionary<MyCubeTopology, MyCubeBlockDefinition>();
            if (_family != null && _familyOf == block.Id)
                return _family;
            ulong player = MyAPIGateway.Multiplayer.MyId;
            _family = ArmorFamily.Of(block, piece => MyAPIGateway.DLC.HasDefinitionDLC(piece, player));
            if (_family.Count == 0)
                _family[MyCubeTopology.Box] = block;
            _familyOf = block.Id;
            return _family;
        }

        // All but the anchor, which the impostors follow by their offset.
        static bool SameShape(ShapeSpec a, ShapeSpec b)
        {
            return a.Kind == b.Kind && a.Face == b.Face && a.Size == b.Size && a.Hollow == b.Hollow &&
                   a.Smooth == b.Smooth &&
                   a.Thickness == b.Thickness && a.Parameter == b.Parameter && a.Parameter2 == b.Parameter2 &&
                   a.SeparateHv == b.SeparateHv;
        }

        bool IGizmoTarget.HasNodes => IsActive;

        int IGizmoTarget.NodeCount => 3;

        int IGizmoTarget.DefaultNode => NODE_CENTRE;

        // As the selection's box: a node on each of the box's outer corners, which resize it, and one on its centre,
        // which moves it.
        Vector3D IGizmoTarget.NodeLocal(int node)
        {
            BoundingBoxI box = ShapeCells.Bounds(_spec);
            double size = _grid.GridSize;
            switch (node)
            {
                case NODE_MIN:
                    return ((Vector3D)box.Min - 0.5) * size;
                case NODE_MAX:
                    return ((Vector3D)box.Max + 0.5) * size;
                default:
                    return ((Vector3D)box.Min + (Vector3D)box.Max) * 0.5 * size;
            }
        }

        void IGizmoTarget.BeginDrag()
        {
            _dragAnchor = _spec.Anchor;
            _dragFace = _spec.Face;
            _dragSwap = _swapAcross;
            _dragBox = ShapeCells.Bounds(_spec);
            _settings.BeginDrag();
        }

        bool IGizmoTarget.Resizes(int node) => node != NODE_CENTRE;

        void IGizmoTarget.Drag(int node, Vector3I offset, GizmoModifiers modifiers, Vector3I facing)
        {
            Vector3I kept, dragged;
            switch (node)
            {
                case NODE_MIN:
                    BoxDrag.Resize(_dragBox.Max, _dragBox.Min, offset, modifiers, out kept, out dragged);
                    Resize(kept, dragged);
                    break;
                case NODE_MAX:
                    BoxDrag.Resize(_dragBox.Min, _dragBox.Max, offset, modifiers, out kept, out dragged);
                    Resize(kept, dragged);
                    break;
                default:
                    if ((modifiers & GizmoModifiers.Centre) != 0)
                    {
                        BoxDrag.MoveFaces(_dragBox.Min, _dragBox.Max, offset, facing, out kept, out dragged);
                        Resize(kept, dragged);
                    }
                    else
                        _spec.Anchor = _dragAnchor + offset;
                    break;
            }
        }

        // The box from the corner that stays to the dragged one, in the shape's frame: X and Z across the face, Y out
        // along it. Without Separate XYZ the largest way sizes it every way; a flat shape and a torus keep their own
        // height. Its base stays on the side it grows from, and the new sizes go to the settings.
        void Resize(Vector3I kept, Vector3I dragged)
        {
            Vector3I delta = dragged - kept;
            Vector3I extent = Vector3I.Abs(delta) + Vector3I.One;
            Vector3I u, v;
            ShapeCells.Across(_spec.Face, out u, out v);
            Vector3I axis = Vector3I.Abs(_spec.Face);
            var size = new Vector3I(Component(extent, u), Component(extent, axis), Component(extent, v));
            if (!_settings.SeparateXyz)
            {
                bool keepsHeight = ShapeCells.IsFlat(_spec.Kind) || _spec.Kind == ShapeKind.Torus;
                int largest = keepsHeight ? Math.Max(size.X, size.Z) : Math.Max(size.X, Math.Max(size.Y, size.Z));
                size = new Vector3I(largest);
            }
            size = Vector3I.Clamp(size, Vector3I.One, new Vector3I(ShapeCells.MAX_EXTENT));
            _spec.Size = size;

            Vector3I box = _spec.Box;
            Vector3I gridSize = u * box.X + axis * box.Y + v * box.Z;
            var corner = new Vector3I(
                kept.X + (delta.X < 0 ? -1 : 1) * (gridSize.X - 1),
                kept.Y + (delta.Y < 0 ? -1 : 1) * (gridSize.Y - 1),
                kept.Z + (delta.Z < 0 ? -1 : 1) * (gridSize.Z - 1));
            Vector3I min = Vector3I.Min(kept, corner), max = Vector3I.Max(kept, corner);
            Vector3I baseCell = Component(_spec.Face, axis) > 0 ? min : max;
            _spec.Anchor = axis * Component(baseCell, axis) + u * (Component(min, u) + (box.X - 1) / 2) +
                           v * (Component(min, v) + (box.Z - 1) / 2);
            _settings.SetSize(_swapAcross ? new Vector3I(size.Z, size.Y, size.X) : size);
        }

        static int Component(Vector3I v, Vector3I axis)
        {
            return v.X * axis.X + v.Y * axis.Y + v.Z * axis.Z;
        }



        bool IGizmoTarget.CanRotate => true;

        // A turn points the shape another way, about the box's centre as a clipboard's placement turns. The shape's
        // frame follows its face; where the turn takes the old width onto the new depth, the two swap.
        void IGizmoTarget.Rotate(GridRotation turn)
        {
            Vector3I oldU, oldV, newU, newV;
            ShapeCells.Across(_dragFace, out oldU, out oldV);
            _spec.Face = turn.Transform(_dragFace);
            ShapeCells.Across(_spec.Face, out newU, out newV);
            _swapAcross = _dragSwap != (Vector3I.Abs(turn.Transform(oldU)) == newV);
            ReadSettings();
            _spec.Anchor = Vector3I.Zero;
            BoundingBoxI turned = ShapeCells.Bounds(_spec);
            Vector3I twice = _dragBox.Min + _dragBox.Max - turned.Min - turned.Max;
            _spec.Anchor = new Vector3I(twice.X >> 1, twice.Y >> 1, twice.Z >> 1);
        }

        public void Dispose()
        {
            End();
            _preview.Dispose();
            _mirrored.Dispose();
        }
    }
}
