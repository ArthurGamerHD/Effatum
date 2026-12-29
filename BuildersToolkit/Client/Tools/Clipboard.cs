using BuildersToolkit.Client.Keybinding;
using System;
using System.Collections.Generic;
using BuildersToolkit.Client.Editing;
using BuildersToolkit.Client.Networking;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Common.Networking;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.Input;
using VRageMath;

namespace BuildersToolkit.Client.Tools
{
    /// <summary>
    /// Ctrl+C, Ctrl+V and Delete on the selection, whatever the tool. Ctrl+C has the server keep the blocks lying
    /// entirely inside the selection (and keeps a copy here for the preview); Ctrl+V shows them at the aimed face,
    /// on any grid of their size, placed like the Clone tool's copies (middle-click moves them to the aim, the wheel
    /// nudges, Ctrl+R / Ctrl+F turn and flip, right-click pastes, left-click stops); Delete erases the selection.
    /// The vanilla clipboard's keys are switched off through the server while the slot is selected.
    /// </summary>
    public sealed class Clipboard : IDisposable
    {
        const int WHEEL_NOTCH = 120;
        const float FRAME_WALL_ALPHA = 0.15f;

        readonly BlockPreview _preview = new BlockPreview();
        readonly MirrorPreview _mirrored = new MirrorPreview();
        ClipboardContent _content;
        bool _copying;
        bool _deleting;
        bool _blocking;

        // Counts the tool activations, so an answer arriving for an earlier selection is not applied to this one.
        int _activation;

        bool _pasting;
        bool _awaitingPaste;
        IMyCubeGrid _grid;
        Vector3I _anchor;
        GridRotation _rotation = GridRotation.Identity;
        int _wheel;
        bool _previewValid;
        IMyCubeGrid _shownGrid;
        GridRotation _shownRotation;
        Vector3I _shownAnchor;
        bool _shownOverride;
        Vector3I _markedAnchor;
        bool _marksValid;

        public bool IsPasting => _pasting;

        /// <summary>The last copy the server holds; null before any.</summary>
        public ClipboardContent Content => _content;

        /// <summary>The copied grid's rotation in the camera's frame when <see cref="Content"/> was copied.</summary>
        public MatrixD ContentSeen { get; private set; }

        /// <summary>
        /// A copy was taken: the server holds it, and these are its blocks, with their grid's rotation in the camera's
        /// frame when the player copied them and the server's message about it. Its message is not notified: the
        /// handler shows it.
        /// </summary>
        public event Action<ClipboardContent, MatrixD, string> Copied;

        /// <summary>The slot was selected or deselected: the vanilla clipboard keys follow.</summary>
        public void SetSlotActive(bool active)
        {
            _activation++;
            if (!active)
                StopPasting();
            if (active == _blocking)
                return;
            _blocking = active;
            JobClient.Notify(new ClipboardInputPacket { Block = active });
        }

        /// <returns>True when it took the frame's input: the tool and the selection get none.</returns>
        public bool HandleInput(SelectionContext selection)
        {
            var input = MyAPIGateway.Input;
            if (input == null)
                return false;
            if (_pasting)
            {
                HandlePasting(selection, input);
                return true;
            }

            if (Keybinds.Clipboard.Copy.IsNewPressed())
            {
                Copy(selection);
                return true;
            }
            if (Keybinds.Clipboard.Paste.IsNewPressed())
            {
                StartPasting(selection);
                return true;
            }
            if (Keybinds.Clipboard.EraseSelection.IsNewPressed() && selection.IsComplete)
            {
                Delete(selection);
                return true;
            }
            return false;
        }

        public void Draw()
        {
            if (!_pasting)
                return;
            if (_grid == null || _grid.MarkedForClose)
            {
                StopPasting();
                return;
            }
            _preview.Update();
            _mirrored.Update();
            BoundingBoxI box = Placement.Transform(_content.Box.Min, _content.Box.Max);
            SelectionContext.DrawRegion(_grid, box.Min, box.Max, FRAME_WALL_ALPHA);
        }

        /// <param name="showDelete">
        /// Delete works in every tool, but is shown only where erasing is the point (the Erase tool).
        /// </param>
        public void GetHints(SelectionContext selection, bool showDelete, List<ToolHint> hints)
        {
            if (_pasting)
            {
                Keybinds.Paste.Cancel.AddHint(hints, "Cancel");
                Keybinds.Paste.Confirm.AddHint(hints, "Paste");
                Keybinds.Paste.MoveTo.AddHint(hints, "Move To");
                Keybinds.Paste.Nudge.AddHint(hints, "Nudge");
                Keybinds.Paste.Rotate.AddHint(hints, "Rotate");
                Keybinds.Paste.Flip.AddHint(hints, "Flip");
                Keybinds.Paste.KeepExisting.AddHint(hints,
                    "Keep Existing: " + PlacementOptions.YesNo(PlacementOptions.KeepExisting));
                return;
            }

            if (selection.IsComplete)
            {
                Keybinds.Clipboard.Copy.AddHint(hints, "Copy");
                if (showDelete)
                    Keybinds.Clipboard.EraseSelection.AddHint(hints, "Erase Selection");
            }
            if (_content != null)
                Keybinds.Clipboard.Paste.AddHint(hints, "Paste");
        }

        public void Dispose()
        {
            SetSlotActive(false);
            _preview.Dispose();
            _mirrored.Dispose();
            _content = null;
        }

        void Copy(SelectionContext selection)
        {
            if (selection.IsComplete)
                Copy(selection.Grid, new[] { new BoundingBoxI(selection.Min, selection.Max) });
        }

        /// <summary>
        /// Has the server keep the blocks lying entirely inside <paramref name="regions"/> of <paramref name="grid"/>,
        /// and with Copy Empty, the regions' empty cells.
        /// </summary>
        /// <param name="regions">Boxes of cells that may touch but not overlap, as the editor's selection.</param>
        /// <param name="cut">The copied blocks are removed too, in the same job.</param>
        /// <param name="done">Called with the copy once the server holds it.</param>
        /// <param name="toDuplicate">
        /// Into the server's duplicate slot (the editor's Duplicate): the clipboard keeps its copy, here and there.
        /// </param>
        public void Copy(IMyCubeGrid grid, IList<BoundingBoxI> regions, bool cut = false,
            Action<ClipboardContent> done = null, bool toDuplicate = false)
        {
            if (_copying || grid == null || regions.Count == 0)
                return;
            bool copyEmpty = PlacementOptions.CopyEmpty;
            ClipboardContent copied = ClipboardContent.Capture(grid, regions, copyEmpty);
            if (copied.Blocks.Count == 0 && !copyEmpty)
            {
                Notify("Nothing to copy: no block lies entirely inside the selection", MyFontEnum.Red);
                return;
            }

            MatrixD seen = grid.WorldMatrix.GetOrientation() *
                           MatrixD.Transpose(MyAPIGateway.Session.Camera.WorldMatrix.GetOrientation());
            BoundingBoxI bounds = ClipboardContent.Bounds(regions);
            var job = new CopyJobPacket
            {
                GridId = grid.EntityId, Min = bounds.Min, Max = bounds.Max, CopyEmpty = copyEmpty, Cut = cut,
                ToDuplicate = toDuplicate, UseSymmetry = LocalSymmetry.IsOn
            };
            if (regions.Count > 1)
            {
                foreach (BoundingBoxI region in regions)
                {
                    job.RegionMins.Add(region.Min);
                    job.RegionMaxes.Add(region.Max);
                }
            }
            _copying = true;
            JobClient.Send(job, result =>
            {
                _copying = false;
                if (!result.Success)
                    return;
                if (!toDuplicate)
                {
                    _content = copied;
                    ContentSeen = seen;
                    Copied?.Invoke(copied, seen, result.Message);
                }
                done?.Invoke(copied);
            }, Copied != null && !toDuplicate);
        }

        void Delete(SelectionContext selection)
        {
            if (_deleting)
                return;
            _deleting = true;
            int activation = _activation;
            JobClient.Send(new EraseJobPacket
            {
                GridId = selection.Grid.EntityId,
                Min = selection.Min,
                Max = selection.Max,
                UseSymmetry = LocalSymmetry.IsOn
            }, result =>
            {
                _deleting = false;
                if (result.Success && activation == _activation)
                    selection.Clear();
            });
        }

        void StartPasting(SelectionContext selection)
        {
            if (_content == null)
            {
                Notify("The clipboard is empty: Ctrl+C a selection first", MyFontEnum.Red);
                return;
            }

            _rotation = GridRotation.Identity;
            _wheel = 0;
            if (!MoveToAim(selection))
                return;
            selection.Clear();
            _pasting = true;
            _previewValid = false;
            RefreshPreview();
        }

        void StopPasting()
        {
            _pasting = false;
            _awaitingPaste = false;
            _grid = null;
            _shownGrid = null;
            _previewValid = false;
            _preview.Clear();
            _mirrored.Clear();
        }

        void HandlePasting(SelectionContext selection, VRage.ModAPI.IMyInput input)
        {
            if (_grid == null || _grid.MarkedForClose || Keybinds.Paste.Cancel.IsNewPressed())
            {
                StopPasting();
                return;
            }

            if (Keybinds.Paste.Confirm.IsNewPressed())
            {
                Paste();
                return;
            }

            if (Keybinds.Paste.MoveTo.IsNewPressed())
                MoveToAim(selection);
            if (Keybinds.Paste.KeepExisting.IsNewPressed())
                PlacementOptions.KeepExisting = !PlacementOptions.KeepExisting;
            if (Keybinds.Paste.Rotate.IsNewPressed())
                _rotation = _rotation.Then(GridRotation.QuarterTurn(CameraAxis()));
            else if (Keybinds.Paste.Flip.IsNewPressed())
                _rotation = _rotation.Then(GridRotation.Mirror(CameraAxis()));

            // Notches can arrive split across frames: keep the remainder.
            if (Keybinds.Paste.Nudge.Wheel() != 0)
                SpectatorSpeedHold.Hold();
            _wheel += WheelInput.Delta(input);
            int notches = _wheel / WHEEL_NOTCH;
            if (notches != 0)
            {
                _wheel -= notches * WHEEL_NOTCH;
                if (Keybinds.Paste.Nudge.IsWheelHeld())
                    _anchor += CameraAxis() * notches;
            }

            RefreshPreview();
        }

        // The box sits against the aimed face, its lowest corner on the face's cell, reaching away from the face.
        bool MoveToAim(SelectionContext selection)
        {
            IMyCubeGrid grid = selection.AimGrid;
            if (grid == null)
            {
                Notify("Aim at a grid to paste on", MyFontEnum.Red);
                return false;
            }
            if (grid.GridSizeEnum != _content.GridSize)
            {
                Notify("The clipboard holds " + (_content.GridSize == MyCubeSize.Large ? "large" : "small") +
                       " grid blocks", MyFontEnum.Red);
                return false;
            }

            BoundingBoxI turned = _content.Placement(_rotation, Vector3I.Zero)
                .Transform(_content.Box.Min, _content.Box.Max);
            Vector3I size = turned.Max - turned.Min + Vector3I.One;
            Vector3I face = selection.AimFace;
            Vector3I anchor = selection.AimCell + face;
            if (face.X < 0) anchor.X -= size.X - 1;
            if (face.Y < 0) anchor.Y -= size.Y - 1;
            if (face.Z < 0) anchor.Z -= size.Z - 1;
            _grid = grid;
            _anchor = anchor;
            return true;
        }

        CellTransform Placement => _content.Placement(_rotation, _anchor);

        // Impostors are built once per grid and turn, and slide with the anchor; the blocks a paste would replace
        // (Keep Existing: No) are marked again whenever the box moves.
        void RefreshPreview()
        {
            if (_mirrored.Sync(_grid))
                _previewValid = false;
            bool rebuild = !_previewValid || _shownGrid != _grid || !SameRotation(_shownRotation, _rotation);
            if (rebuild)
            {
                CellTransform placement = Placement;
                var impostors = new List<MyObjectBuilder_CubeBlock>(_content.Blocks.Count);
                foreach (var block in _content.Blocks)
                    impostors.Add(BlockTransform.Apply(block, placement, true));
                _preview.Show(_grid, impostors, null);
                _mirrored.ShowPaste(_grid, impostors);
                _shownGrid = _grid;
                _shownRotation = _rotation;
                _shownAnchor = _anchor;
                _previewValid = true;
            }

            _preview.Offset = _anchor - _shownAnchor;
            _mirrored.SetOffset(_anchor - _shownAnchor);
            bool overrides = !PlacementOptions.KeepExisting;
            if (!rebuild && _marksValid && overrides == _shownOverride && _markedAnchor == _anchor)
                return;
            _marksValid = true;
            _shownOverride = overrides;
            _markedAnchor = _anchor;
            var replaced = new HashSet<IMySlimBlock>();
            var marked = new List<CellTransform> { Placement };
            foreach (CellTransform mirror in _mirrored.Mirrors)
                marked.Add(Placement.Then(mirror));
            if (overrides)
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

        void Paste()
        {
            if (_awaitingPaste)
                return;
            _awaitingPaste = true;
            int activation = _activation;
            JobClient.Send(new PasteJobPacket
            {
                GridId = _grid.EntityId,
                Anchor = _anchor,
                RotationX = _rotation.X,
                RotationY = _rotation.Y,
                RotationZ = _rotation.Z,
                KeepExisting = PlacementOptions.KeepExisting,
                AllowPartial = PlacementOptions.AllowPartial,
                UseSymmetry = LocalSymmetry.IsOn
            }, result =>
            {
                if (activation != _activation)
                    return;
                _awaitingPaste = false;
                // The grid now holds the pasted blocks: mark what the next paste at this spot would replace.
                if (result.Success && _pasting)
                    _marksValid = false;
            });
        }

        Vector3I CameraAxis()
        {
            var camera = MyAPIGateway.Session.Camera;
            Vector3D local = Vector3D.TransformNormal(camera.WorldMatrix.Forward, MatrixD.Transpose(_grid.WorldMatrix));
            Vector3D abs = Vector3D.Abs(local);
            if (abs.X >= abs.Y && abs.X >= abs.Z)
                return new Vector3I(Math.Sign(local.X), 0, 0);
            if (abs.Y >= abs.Z)
                return new Vector3I(0, Math.Sign(local.Y), 0);
            return new Vector3I(0, 0, Math.Sign(local.Z));
        }

        static bool SameRotation(GridRotation a, GridRotation b)
        {
            return a.X == b.X && a.Y == b.Y && a.Z == b.Z;
        }

        static void Notify(string text, string font)
        {
            MyAPIGateway.Utilities.ShowNotification(text, 2000, font);
        }
    }
}
