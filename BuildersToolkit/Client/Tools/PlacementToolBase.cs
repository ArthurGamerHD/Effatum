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
using VRage.Utils;
using VRageRender;
using VRageMath;

namespace BuildersToolkit.Client.Tools
{
    /// <summary>
    /// The tools that place the selection's blocks somewhere else in their grid (<see cref="PlacementKind"/>). The edit
    /// is a job the server runs (<see cref="PlacementPlan"/> on both sides); with the vanilla symmetry mode on, it also
    /// runs in each of the grid's mirrors, on the blocks that really are in the mirror image of the selection.
    /// </summary>
    public abstract class PlacementToolBase : InGameToolBase
    {
        protected abstract PlacementKind Kind { get; }

        protected string Label => Kind.ToString();

        PlacementSettings Settings =>
            new PlacementSettings
            {
                Kind = Kind,
                KeepExisting = PlacementOptions.KeepExisting,
                AllowPartial = PlacementOptions.AllowPartial,
                CopyEmpty = PlacementOptions.CopyEmpty
            };

        protected virtual bool DrawsEveryCopy => true;

        protected virtual Vector3D ArrowDirection(Vector3I axis)
        {
            return axis;
        }

        protected Vector3D CameraDirection()
        {
            var camera = MyAPIGateway.Session.Camera;
            return Vector3D.Normalize(Vector3D.TransformNormal(camera.WorldMatrix.Forward,
                MatrixD.Transpose(Selection.Grid.WorldMatrix)));
        }

        protected virtual void GetOffsets(List<Vector3I> offsets)
        {
            offsets.Add(_offset);
        }

        protected virtual bool HasEdit => _offset != Vector3I.Zero || !_rotation.IsIdentity;

        protected virtual void Scroll(Vector3I axis, int notches)
        {
            _offset += axis * notches;
        }

        protected virtual bool SelectionFollows => true;

        protected virtual bool CanTurnAndAim => true;

        protected virtual void AddPlacingHints(List<ToolHint> hints)
        {
            Keybinds.Placement.MoveTo.AddHint(hints, "Move To");
            Keybinds.Placement.Nudge.AddHint(hints, "Nudge");
        }

        protected virtual void ResetPlacing()
        {
        }

        protected virtual void OnConfirmed()
        {
        }

        protected BoundingBoxI PlacedBox(Vector3I offset)
        {
            return Placement(offset).Transform(Selection.Min, Selection.Max);
        }

        // One wheel notch.
        const int WHEEL_NOTCH = 120;

        const double ARROW_GAP = 0.25;
        const float ARROW_SHAFT_LENGTH = 1.2f;
        const float ARROW_SHAFT_THICKNESS = 0.06f;
        const float ARROW_HEAD_LENGTH = 0.5f;
        const float ARROW_HEAD_RADIUS = 0.25f;
        const int ARROW_HEAD_SIDES = 16;
        static readonly MyStringId ArrowMaterial = MyStringId.GetOrCompute("Square");

        const float MIRROR_WALL_ALPHA = 0.15f;

        readonly PlacementPlan _plan = new PlacementPlan();
        readonly List<CellTransform> _mirrors = new List<CellTransform>();
        readonly List<CellTransform> _actionMirrors = new List<CellTransform>();
        readonly List<Vector3I> _offsets = new List<Vector3I>();
        readonly List<Vector3I> _shownOffsets = new List<Vector3I>();
        bool _actionsValid;
        Vector3I _offset;
        GridRotation _rotation = GridRotation.Identity;
        bool _isPlacing;
        int _wheel;
        bool _awaitingServer;

        // Counts activations, so an answer arriving after the tool was switched away is ignored.
        int _activation;

        int _shownMirrors = -1;
        GridRotation _shownRotation;

        readonly List<Vector3I> _markedOffsets = new List<Vector3I>();
        GridRotation _markedRotation;
        bool _markedOverride;
        bool _markedCopyEmpty;
        bool _marksValid;

        protected override void OnActivated()
        {
            _offset = Vector3I.Zero;
            _rotation = GridRotation.Identity;
            _isPlacing = false;
            _wheel = 0;
            _shownMirrors = -1;
            _marksValid = false;
            ResetPlacing();
            _activation++;
            _awaitingServer = false;
            JobClient.Undone += OnUndone;
        }

        protected override void OnDeactivated()
        {
            _activation++;
            JobClient.Undone -= OnUndone;
            Selection.Preview.Clear();
            Selection.IsLocked = false;
            _isPlacing = false;
            _plan.Actions.Clear();
            _actionsValid = false;
        }

        // An undo may have put back or removed the blocks being placed: start over rather than use stale blocks.
        void OnUndone()
        {
            if (_isPlacing)
                Cancel();
        }

        public override void HandleInput()
        {
            var input = MyAPIGateway.Input;
            if (input == null)
                return;

            if (!_isPlacing)
            {
                // Start placing the frame after the selection completes, so the click that completed it is not
                // also read as cancel or confirm.
                if (Selection.IsComplete)
                {
                    _isPlacing = true;
                    _offset = Vector3I.Zero;
                    _rotation = GridRotation.Identity;
                    _wheel = 0;
                    _shownMirrors = -1;
            _marksValid = false;
                    ResetPlacing();
                    Selection.IsLocked = true;
                    RefreshPreview();
                }

                return;
            }

            if (!Selection.IsComplete)
            {
                Cancel();
                return;
            }

            if (Keybinds.Placement.Cancel.IsNewPressed())
            {
                Cancel();
                return;
            }

            if (Keybinds.Placement.Confirm.IsNewPressed())
            {
                Confirm();
                return;
            }

            if (Keybinds.Placement.KeepExisting.IsNewPressed())
            {
                PlacementOptions.KeepExisting = !PlacementOptions.KeepExisting;
                Notify(PlacementOptions.KeepExisting
                    ? "Keep Existing: Yes"
                    : "Keep Existing: No: blocks in the way are replaced", MyFontEnum.White);
            }

            if (CanTurnAndAim)
            {
                if (Keybinds.Placement.Rotate.IsNewPressed())
                    _rotation = _rotation.Then(GridRotation.QuarterTurn(CameraAxis()));
                else if (Keybinds.Placement.Flip.IsNewPressed())
                    _rotation = _rotation.Then(GridRotation.Mirror(CameraAxis()));
                if (Keybinds.Placement.MoveTo.IsNewPressed())
                    MoveToAim();
            }

            // Notches can arrive split across frames: keep the remainder.
            int wheel = WheelInput.Delta(input);
            if (wheel != 0 && (Keybinds.Placement.GrowSelection.IsWheelHeld() ||
                               Keybinds.Placement.ResizeSelection.IsWheelHeld() ||
                               Keybinds.Placement.MoveSelection.IsWheelHeld() ||
                               Keybinds.Placement.Nudge.IsWheelHeld()))
                SpectatorSpeedHold.Hold();
            _wheel += wheel;
            int notches = _wheel / WHEEL_NOTCH;
            if (notches != 0)
            {
                _wheel -= notches * WHEEL_NOTCH;
                if (Keybinds.Placement.GrowSelection.IsWheelHeld())
                    SelectionChanged(Selection.Inflate(notches));
                else if (Keybinds.Placement.ResizeSelection.IsWheelHeld())
                    SelectionChanged(Selection.Resize(CameraAxis(), notches));
                else if (Keybinds.Placement.MoveSelection.IsWheelHeld())
                {
                    Selection.Offset(CameraAxis() * notches);
                    SelectionChanged(true);
                }
                else if (Keybinds.Placement.Nudge.IsWheelHeld())
                    Scroll(CameraAxis(), notches);
            }

            RefreshPreview();
        }

        // The plan's blocks and the shown impostors come from the old box: rebuild both.
        void SelectionChanged(bool changed)
        {
            if (!changed)
                return;
            _actionsValid = false;
            _shownMirrors = -1;
        }

        BoundingBoxI Source => new BoundingBoxI(Selection.Min, Selection.Max);

        CellTransform Placement(Vector3I offset)
        {
            return CellTransform.About(_rotation, Source, offset);
        }

        bool BuildActions(bool force)
        {
            IMyCubeGrid grid = Selection.Grid;
            LocalSymmetry.GetMirrors(grid, _mirrors);
            bool rebuild = force || !_actionsValid || !SameMirrors(_mirrors, _actionMirrors);
            if (rebuild)
            {
                // Which blocks each run takes depends on the mirrors alone: look them up only when those change.
                _plan.Build(grid, Source, _mirrors);
                _actionMirrors.Clear();
                _actionMirrors.AddRange(_mirrors);
                _actionsValid = true;
            }

            _offsets.Clear();
            GetOffsets(_offsets);
            _plan.Place(_rotation, _offsets);
            return rebuild;
        }

        static bool SameMirrors(List<CellTransform> a, List<CellTransform> b)
        {
            if (a.Count != b.Count)
                return false;
            for (int i = 0; i < a.Count; i++)
                if (!SameRotation(a[i].Rotation, b[i].Rotation) || a[i].Translation != b[i].Translation)
                    return false;
            return true;
        }

        // Keeps the preview on the current placement. A lone copy without mirrors builds its impostors once per
        // rotation and slides them with the offset; otherwise the copies move differently, so they are rebuilt.
        void RefreshPreview()
        {
            bool newBlocks = BuildActions(_shownMirrors < 0);
            Selection.DrawTransform = SelectionFollows && _offsets.Count > 0
                ? Placement(_offsets[0])
                : (CellTransform?)null;

            int mirrors = _plan.Actions.Count - 1;
            bool sliding = mirrors == 0 && _offsets.Count == 1;
            bool rebuildAll = newBlocks || mirrors != _shownMirrors;
            bool rebuildImpostors = rebuildAll || !SameRotation(_rotation, _shownRotation) ||
                                    (sliding ? _shownOffsets.Count != 1 : !SameOffsets(_offsets, _shownOffsets));

            if (rebuildImpostors)
            {
                var impostors = new List<MyObjectBuilder_CubeBlock>();
                var hidden = new List<IMySlimBlock>();
                _plan.ClearClaims();
                if (Settings.MergesCopies)
                    _plan.ClaimSources();
                foreach (var action in _plan.Actions)
                {
                    foreach (var block in action.Blocks)
                        hidden.Add(block);
                    if (sliding)
                    {
                        CellTransform atSource = Placement(Vector3I.Zero);
                        foreach (var block in action.Blocks)
                            impostors.Add(BlockTransform.Apply(block, atSource));
                        continue;
                    }

                    foreach (var placement in action.Placements)
                    {
                        foreach (var block in action.Blocks)
                        {
                            // Overlapping copies: one impostor per cell, none over the originals.
                            if (Settings.MergesCopies)
                            {
                                BoundingBoxI cells = placement.Transform(block.Min, block.Max);
                                if (_plan.IsClaimed(cells))
                                    continue;
                                _plan.Claim(cells);
                            }

                            impostors.Add(BlockTransform.Apply(block, placement));
                        }
                    }
                }

                _plan.ClearClaims();

                if (rebuildAll)
                    Selection.Preview.Show(Selection.Grid, impostors, Settings.KeepsOriginals ? null : hidden);
                else
                    Selection.Preview.ReplaceImpostors(impostors);
                _shownMirrors = mirrors;
                _shownRotation = _rotation;
                _shownOffsets.Clear();
                if (sliding)
                    _shownOffsets.Add(Vector3I.Zero);
                else
                    _shownOffsets.AddRange(_offsets);
            }

            Selection.Preview.Offset = sliding ? _offsets[0] : Vector3I.Zero;
            RefreshReplacedMarks(rebuildAll);
        }

        void RefreshReplacedMarks(bool force)
        {
            PlacementSettings settings = Settings;
            bool overrides = settings.Overrides;
            bool copyEmpty = settings.CopyEmpty;
            bool changed = force || !_marksValid || _markedOverride != overrides || _markedCopyEmpty != copyEmpty ||
                           !SameRotation(_rotation, _markedRotation) || !SameOffsets(_offsets, _markedOffsets);
            if (!changed)
                return;
            _marksValid = true;
            _markedOverride = overrides;
            _markedCopyEmpty = copyEmpty;
            _markedRotation = _rotation;
            _markedOffsets.Clear();
            _markedOffsets.AddRange(_offsets);

            var overridden = new HashSet<IMySlimBlock>();
            if ((overrides || copyEmpty) && _offsets.Count > 0)
            {
                var accepted = new List<PlacementJob>();
                int jobs, skipped;
                if (_plan.Simulate(Selection.Grid, settings, accepted, overridden, out jobs, out skipped))
                    overridden.Clear();
            }

            Selection.Preview.ShowReplaced(overridden);
        }

        static bool SameOffsets(List<Vector3I> a, List<Vector3I> b)
        {
            if (a.Count != b.Count)
                return false;
            for (int i = 0; i < a.Count; i++)
                if (a[i] != b[i])
                    return false;
            return true;
        }

        static bool SameRotation(GridRotation a, GridRotation b)
        {
            return a.X == b.X && a.Y == b.Y && a.Z == b.Z;
        }

        void DrawCopies()
        {
            for (int i = 0; i < _plan.Actions.Count; i++)
            {
                for (int copy = 0; copy < _plan.Actions[i].Placements.Count; copy++)
                {
                    if (i == 0 && copy == 0 && SelectionFollows)
                        continue;
                    if (!DrawsEveryCopy && copy != _plan.Actions[i].Placements.Count - 1)
                        continue;
                    BoundingBoxI destination = _plan.Actions[i].Destination(copy);
                    SelectionContext.DrawRegion(Selection.Grid, destination.Min, destination.Max, MIRROR_WALL_ALPHA);
                }
            }
        }

        public override void Draw()
        {
            if (!_isPlacing || !Selection.IsComplete || Selection.Grid == null)
                return;

            IMyCubeGrid grid = Selection.Grid;
            double size = grid.GridSize;
            Vector3I axis = CameraAxis();
            // The arrow comes out of the last copy (Stack: where the next one goes), or the selection if none.
            BoundingBoxI placed = _offsets.Count > 0 ? PlacedBox(_offsets[_offsets.Count - 1]) : Source;
            DrawCopies();
            Vector3I min = placed.Min;
            Vector3I max = placed.Max;

            Vector3D center = ((Vector3D)min + (Vector3D)max) * 0.5 * size;
            Vector3D halfExtent = (Vector3D)(max - min + Vector3I.One) * 0.5 * size;
            Vector3D face = (Vector3D)axis;
            Vector3D direction = Vector3D.Normalize(ArrowDirection(axis));
            Vector3D local = center + face * (Vector3D.Dot(halfExtent, Vector3D.Abs(face)) + ARROW_GAP * size);

            MatrixD world = grid.WorldMatrix;
            Vector3D start = Vector3D.Transform(local, world);
            Vector3D worldDirection = Vector3D.TransformNormal(direction, world);
            float shaft = (float)(ARROW_SHAFT_LENGTH * size);
            float head = (float)(ARROW_HEAD_LENGTH * size);

            Color headColor = AxisColor(axis);
            Vector4 color = headColor.ToVector4();
            MyTransparentGeometry.AddLineBillboard(ArrowMaterial, color, start, (Vector3)worldDirection, shaft,
                (float)(ARROW_SHAFT_THICKNESS * size));

            // The cone's apex is its matrix's origin and it opens along Forward: point it back at the shaft.
            Vector3D tip = start + worldDirection * (shaft + head);
            MatrixD cone = MatrixD.CreateWorld(tip, -worldDirection, Vector3D.CalculatePerpendicularVector(worldDirection));
            MySimpleObjectDraw.DrawTransparentCone(ref cone, (float)(ARROW_HEAD_RADIUS * size), head, ref headColor,
                ARROW_HEAD_SIDES, ArrowMaterial);
        }

        static Color AxisColor(Vector3I axis)
        {
            Color baseColor = axis.X != 0 ? new Color(230, 60, 60) : axis.Y != 0 ? new Color(60, 200, 60) : new Color(60, 110, 240);
            int sign = axis.X + axis.Y + axis.Z;
            return sign > 0 ? Color.Lerp(baseColor, Color.White, 0.35f) : Color.Lerp(baseColor, Color.Black, 0.35f);
        }

        public override void GetHints(List<ToolHint> hints)
        {
            if (!_isPlacing)
            {
                AddSelectionHints(hints);
                return;
            }

            Keybinds.Placement.Cancel.AddHint(hints, "Cancel");
            Keybinds.Placement.Confirm.AddHint(hints, "Confirm");
            AddPlacingHints(hints);
            Keybinds.Placement.ResizeSelection.AddHint(hints, "Resize Selection");
            Keybinds.Placement.GrowSelection.AddHint(hints, "Grow Selection");
            Keybinds.Placement.MoveSelection.AddHint(hints, "Move Selection");
            if (CanTurnAndAim)
            {
                Keybinds.Placement.Rotate.AddHint(hints, "Rotate");
                Keybinds.Placement.Flip.AddHint(hints, "Flip");
            }
            Keybinds.Placement.KeepExisting.AddHint(hints,
                "Keep Existing: " + PlacementOptions.YesNo(PlacementOptions.KeepExisting));
            if (_plan.Actions.Count > 1)
                hints.Add(ToolHint.Status("Symmetry: mirrored " + (_plan.Actions.Count - 1) +
                                          (_plan.Actions.Count == 2 ? " time" : " times")));
        }

        void Cancel()
        {
            _isPlacing = false;
            _offset = Vector3I.Zero;
            _rotation = GridRotation.Identity;
            _shownMirrors = -1;
            _marksValid = false;
            ResetPlacing();
            _plan.Actions.Clear();
            _actionsValid = false;
            Selection.IsLocked = false;
            Selection.Clear();
        }

        void MoveToAim()
        {
            if (Selection.AimGrid != Selection.Grid)
                return;
            _offset = Selection.AimCell + Selection.AimFace - Selection.Min;
        }

        Vector3I CameraAxis()
        {
            var camera = MyAPIGateway.Session.Camera;
            Vector3D local = Vector3D.TransformNormal(camera.WorldMatrix.Forward,
                MatrixD.Transpose(Selection.Grid.WorldMatrix));
            Vector3D abs = Vector3D.Abs(local);
            if (abs.X >= abs.Y && abs.X >= abs.Z)
                return new Vector3I(Math.Sign(local.X), 0, 0);
            if (abs.Y >= abs.Z)
                return new Vector3I(0, Math.Sign(local.Y), 0);
            return new Vector3I(0, 0, Math.Sign(local.Z));
        }

        void Confirm()
        {
            if (!HasEdit || _awaitingServer)
                return;

            BuildActions(true);
            if (_plan.PlacementCount == 0)
            {
                Notify("Nothing to " + Label.ToLowerInvariant() + ": no block lies entirely inside the selection",
                    MyFontEnum.Red);
                return;
            }

            BoundingBoxI source = Source;
            var job = new PlacementJobPacket
            {
                GridId = Selection.Grid.EntityId,
                Kind = (int)Kind,
                SourceMin = source.Min,
                SourceMax = source.Max,
                RotationX = _rotation.X,
                RotationY = _rotation.Y,
                RotationZ = _rotation.Z,
                KeepExisting = PlacementOptions.KeepExisting,
                AllowPartial = PlacementOptions.AllowPartial,
                CopyEntities = PlacementOptions.CopyEntities,
                CopyEmpty = PlacementOptions.CopyEmpty,
                UseSymmetry = LocalSymmetry.IsOn
            };
            foreach (var offset in _offsets)
                job.Offsets.Add(offset);
            _awaitingServer = true;
            int activation = _activation;
            JobClient.Send(job, result => OnJobCompleted(result, activation));
        }

        // The server answers after its edit, so the grid already shows it: a clone keeps placing from the same
        // selection and spot, a move is done and drops the selection. A refused job keeps placing as it was.
        void OnJobCompleted(JobResultPacket result, int activation)
        {
            if (activation != _activation)
                return;
            _awaitingServer = false;
            if (!result.Success || !_isPlacing)
                return;

            Selection.Preview.Clear();
            _shownMirrors = -1;
            _marksValid = false;
            if (Settings.KeepsOriginals)
            {
                OnConfirmed();
                RefreshPreview();
            }
            else
                Cancel();
        }

        static void Notify(string text, string font)
        {
            MyAPIGateway.Utilities.ShowNotification(text, 2000, font);
        }
    }
}
