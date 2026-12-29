using System.Collections.Generic;
using System;
using BuildersToolkit.Client.Editing;
using BuildersToolkit.Client.Editor.ToolSettings;
using BuildersToolkit.Client.Helpers;
using BuildersToolkit.Client.Hud;
using BuildersToolkit.Client.Keybinding;
using BuildersToolkit.Client.Networking;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Common.Networking;
using Sandbox.Game;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRage.Game;
using VRage.Utils;
using VRageMath;
using VRageRender;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>
    /// Move: a press on any grid grabs it, with the grids joined to it as <see cref="MoveOptions"/> say, and a drag
    /// carries them across the view, in the plane facing the camera through the point grabbed. On release the move is
    /// staged: the grids' boxes show where they will go, with a gizmo on the grabbed grid's pivot (its origin), in its
    /// turned axes, whose arrows move them in whole cells and whose rings turn them about it; the game's block
    /// rotation controls turn them too, and a press on their boxes drags them again. They turn in quarter turns, or by any angle with <see cref="MoveOptions.FreeRotation"/>, as
    /// the cube builder's dynamic mode: held keys turn steadily, with Ctrl a quarter turn, with Alt one degree.
    /// Confirm moves them (on the server, undoable); a refused move stays staged.
    /// </summary>
    sealed class GridMoveTool : IEditorTool, IFreeGizmoTarget
    {
        const float BOX_ALPHA = 0.15f;
        const float LINE_WIDTH = 0.02f;
        // A staged move shorter than this, and not turned, moves nothing.
        const double MIN_MOVE = 0.01;

        static readonly MyStringId Material = MyStringId.GetOrCompute("Square");

        // The cube builder's rotation controls, and the turn of each about the camera's axis (right, up or forward)
        // snapped to the grid's nearest: MyCubeBuilder.HandleRotationInput through CalculateBlockRotation, whose box
        // edges run along the block's -X, -Y and -Z, so each turns the negated MyBlockBuilderBase.m_rotationDirections.
        static readonly MyStringId[] RotationControls =
        {
            MyControlsSpace.CUBE_ROTATE_VERTICAL_POSITIVE, MyControlsSpace.CUBE_ROTATE_VERTICAL_NEGATIVE,
            MyControlsSpace.CUBE_ROTATE_HORISONTAL_POSITIVE, MyControlsSpace.CUBE_ROTATE_HORISONTAL_NEGATIVE,
            MyControlsSpace.CUBE_ROTATE_ROLL_POSITIVE, MyControlsSpace.CUBE_ROTATE_ROLL_NEGATIVE
        };
        static readonly int[] RotationSigns = { 1, -1, -1, 1, -1, 1 };
        // In the order of the controls' pairs.
        const int CAMERA_UP = 0;
        const int CAMERA_RIGHT = 1;
        const int CAMERA_FORWARD = 2;
        // MyCubeBuilder.BLOCK_ROTATION_SPEED, in radians a millisecond, over one 60 Hz frame.
        const double FREE_TURN_PER_FRAME = 0.002 * 1000.0 / 60.0;
        const double FINE_TURN = Math.PI / 180.0;

        readonly List<IMyCubeGrid> _group = new List<IMyCubeGrid>();
        readonly Action _holdCamera;
        readonly Action _releaseCamera;
        IMyCubeGrid _grabbed;
        CellGizmo _gizmo;
        bool _includeConnected;
        bool _includeMagnetic;
        bool _includeMechanical;
        // The grabbed grid's turn about its origin, in its own frame (MoveTransform).
        MatrixD _rotation = MatrixD.Identity;
        Vector3D _offset;
        bool _dragging;
        Vector3D _grab;
        Vector3D _planeNormal;
        Vector3D _dragOffset;
        MatrixD _dragRotation;
        MatrixD _dragTarget;
        bool _waiting;

        public GridMoveTool(Action holdCamera, Action releaseCamera)
        {
            _holdCamera = holdCamera;
            _releaseCamera = releaseCamera;
        }

        public string Name => "Move";

        public IReadOnlyList<IToolSettings> Settings { get; } = new IToolSettings[] { new MoveSettings() };

        public string Status => null;

        public string Icon => "BuildersToolkit_Move";

        public string Description => "Moves a ship in the world: press on any grid and drag it where it should go, " +
                                     "across the view. Then fine-tune it with the gizmo on its pivot, or turn it with " +
                                     "the block rotation keys; confirm to move it there, cancel to drop it. The options " +
                                     "choose which joined grids come along; links to grids left behind are let go. " +
                                     "Undo puts them back.";

        bool IsStaged => _grabbed != null && !_dragging;

        bool HasChange
        {
            get
            {
                MatrixD identity = MatrixD.Identity;
                return _offset.Length() >= MIN_MOVE || !_rotation.EqualsFast(ref identity, 1e-6);
            }
        }

        public void HandleInput(EditorAim aim, bool free)
        {
            if (_waiting)
                return;
            if (_grabbed != null && _grabbed.MarkedForClose)
            {
                Cancel();
                return;
            }
            if (_dragging)
            {
                if (Keybinds.Editor.UseTool.IsHeld(false))
                {
                    Vector3D point;
                    if (aim.HasRay && TryOnPlane(aim.Ray, out point))
                        _offset = _dragOffset + point - _grab;
                }
                else
                    _dragging = false;
                return;
            }
            if (_grabbed != null)
            {
                if (Keybinds.Editor.CancelPlacement.IsNewPressed())
                {
                    Cancel();
                    AudioHelper.Play(AudioHelper.HudClick);
                    return;
                }
                CollectGroup();
                HandleRotationKeys();
                if (_gizmo.HandleInput(aim, free))
                    return;
            }
            if (!free || !Keybinds.Editor.UseTool.IsNewPressed())
                return;
            Vector3D hit;
            if (_grabbed != null && aim.HasRay && TryHitStaged(aim.Ray, out hit))
            {
                BeginDrag(hit);
                return;
            }
            // Another grid is grabbed only in place of a staged move that changes nothing, so no work is lost.
            if (aim.AnyBlock == null || _grabbed != null && HasChange)
                return;
            Grab(aim.AnyBlock.CubeGrid);
            BeginDrag(aim.AnyHitPosition);
        }

        void Grab(IMyCubeGrid grid)
        {
            _grabbed = grid;
            _gizmo = new CellGizmo(() => Target, grid.GridSize, this);
            _rotation = MatrixD.Identity;
            _offset = Vector3D.Zero;
            _group.Clear();
            CollectGroup();
            AudioHelper.Play(AudioHelper.HudClick);
        }

        void CollectGroup()
        {
            if (_group.Count > 0 && _includeConnected == MoveOptions.IncludeConnected &&
                _includeMagnetic == MoveOptions.IncludeMagnetic && _includeMechanical == MoveOptions.IncludeMechanical)
                return;
            _includeConnected = MoveOptions.IncludeConnected;
            _includeMagnetic = MoveOptions.IncludeMagnetic;
            _includeMechanical = MoveOptions.IncludeMechanical;
            GridLinks.Collect(_grabbed, _includeConnected, _includeMagnetic, _includeMechanical, _group);
        }

        void BeginDrag(Vector3D grab)
        {
            var camera = MyAPIGateway.Session.Camera;
            if (camera == null)
                return;
            _dragging = true;
            _grab = grab;
            _planeNormal = camera.WorldMatrix.Forward;
            _dragOffset = _offset;
            _gizmo.Cancel();
        }

        bool TryOnPlane(RayD ray, out Vector3D point)
        {
            point = Vector3D.Zero;
            double facing = Vector3D.Dot(_planeNormal, ray.Direction);
            if (Math.Abs(facing) < 1e-4)
                return false;
            double distance = Vector3D.Dot(_planeNormal, _grab - ray.Position) / facing;
            if (distance <= 0.0)
                return false;
            point = ray.Position + ray.Direction * distance;
            return true;
        }

        // The nearest of the staged grids' boxes, where they will go, under the cursor.
        bool TryHitStaged(RayD ray, out Vector3D hit)
        {
            hit = Vector3D.Zero;
            MatrixD transform = Transform;
            double best = double.MaxValue;
            foreach (IMyCubeGrid grid in _group)
            {
                if (grid.MarkedForClose)
                    continue;
                var box = new MyOrientedBoundingBoxD((BoundingBoxD)grid.LocalAABB, grid.WorldMatrix * transform);
                double? distance = box.Intersects(ref ray);
                if (distance.HasValue && distance.Value < best)
                    best = distance.Value;
            }
            if (best == double.MaxValue)
                return false;
            hit = ray.Position + ray.Direction * best;
            return true;
        }

        void HandleRotationKeys()
        {
            var input = MyAPIGateway.Input;
            var camera = MyAPIGateway.Session.Camera;
            if (input == null || camera == null)
                return;
            bool free = MoveOptions.FreeRotation;
            for (int i = 0; i < RotationControls.Length; i++)
            {
                bool pressed = input.IsNewGameControlPressed(RotationControls[i]);
                if (!pressed && !(free && input.IsGameControlPressed(RotationControls[i])))
                    continue;
                // About the turned grid's own axis: a turn in its frame comes before the turn so far.
                Vector3I axis = CameraAxes(camera.WorldMatrix)[i / 2] * RotationSigns[i];
                if (!free || input.IsAnyCtrlKeyPressed())
                {
                    if (!pressed)
                        continue;
                    _rotation = MoveTransform.ToMatrix(GridRotation.QuarterTurn(axis)) * _rotation;
                    AudioHelper.Play(AudioHelper.HudRotateBlock);
                }
                else if (input.IsAnyAltKeyPressed())
                {
                    if (!pressed)
                        continue;
                    _rotation = MatrixD.CreateFromAxisAngle((Vector3D)axis, FINE_TURN) * _rotation;
                    AudioHelper.Play(AudioHelper.HudRotateBlock);
                }
                else
                    _rotation = MatrixD.CreateFromAxisAngle((Vector3D)axis, FREE_TURN_PER_FRAME) * _rotation;
                _rotation = MatrixD.Orthogonalize(_rotation);
            }
        }

        // The turned grid's signed unit axes nearest the camera's up, right and forward, each a different axis: picked
        // right first, then up, then forward, as MyBlockBuilderRotationHints.GetBestAxis does.
        Vector3I[] CameraAxes(MatrixD camera)
        {
            MatrixD toLocal = MatrixD.Transpose(Target);
            var axes = new Vector3I[3];
            bool[] taken = new bool[3];
            axes[CAMERA_RIGHT] = Nearest(Vector3D.TransformNormal(camera.Right, toLocal), taken);
            axes[CAMERA_UP] = Nearest(Vector3D.TransformNormal(camera.Up, toLocal), taken);
            axes[CAMERA_FORWARD] = Nearest(Vector3D.TransformNormal(camera.Forward, toLocal), taken);
            return axes;
        }

        static Vector3I Nearest(Vector3D direction, bool[] taken)
        {
            int best = -1;
            for (int i = 0; i < 3; i++)
                if (!taken[i] && (best < 0 || Math.Abs(direction.GetDim(i)) > Math.Abs(direction.GetDim(best))))
                    best = i;
            taken[best] = true;
            var axis = Vector3I.Zero;
            axis[best] = direction.GetDim(best) >= 0 ? 1 : -1;
            return axis;
        }

        MatrixD Transform => MoveTransform.Of(_grabbed.WorldMatrix, _rotation, _offset);

        // Where the move puts the grabbed grid: the gizmo's frame.
        MatrixD Target => MoveTransform.Target(_grabbed.WorldMatrix, _rotation, _offset);

        public bool Confirm()
        {
            if (!IsStaged)
                return false;
            if (_waiting)
                return true;
            if (!HasChange)
            {
                Cancel();
                return true;
            }
            IMyCubeGrid grid = _grabbed;
            _waiting = true;
            _holdCamera();
            JobClient.Send(new GridMoveJobPacket
            {
                GridId = grid.EntityId, Offset = _offset, Forward = Vector3D.Normalize(_rotation.Forward),
                Up = Vector3D.Normalize(_rotation.Up), IncludeConnected = MoveOptions.IncludeConnected,
                IncludeMagnetic = MoveOptions.IncludeMagnetic, IncludeMechanical = MoveOptions.IncludeMechanical,
                CheckCollision = MoveOptions.CheckCollision
            }, result =>
            {
                _waiting = false;
                _releaseCamera();
                if (result.Success && _grabbed == grid)
                    Cancel();
            });
            AudioHelper.Play(AudioHelper.HudClick);
            return true;
        }

        public void Draw(EditorAim aim)
        {
            if (_grabbed == null)
            {
                if (aim.AnyBlock != null)
                    DrawBox(aim.AnyBlock.CubeGrid, MatrixD.Identity, Color.White, 0f);
                return;
            }
            if (_grabbed.MarkedForClose)
                return;
            MatrixD transform = Transform;
            foreach (IMyCubeGrid grid in _group)
                if (!grid.MarkedForClose)
                    DrawBox(grid, transform, SelectionColors.Cycle(), BOX_ALPHA);
            Vector3D from = _grabbed.WorldMatrix.Translation;
            Vector3D line = _offset;
            double length = line.Length();
            if (length > MIN_MOVE)
                MyTransparentGeometry.AddLineBillboard(Material, Color.White.ToVector4(), from, (Vector3)(line / length),
                    (float)length, LINE_WIDTH, MyBillboard.BlendTypeEnum.PostPP);
            if (!_dragging && !_waiting)
                _gizmo.Draw();
        }

        static void DrawBox(IMyCubeGrid grid, MatrixD transform, Color color, float wallAlpha)
        {
            MatrixD matrix = grid.WorldMatrix * transform;
            BoundingBoxD box = new BoundingBoxD(grid.LocalAABB.Min, grid.LocalAABB.Max);
            Color line = color;
            if (wallAlpha > 0f)
            {
                Color wall = color * wallAlpha;
                MySimpleObjectDraw.DrawTransparentBox(ref matrix, ref box, ref wall, MySimpleObjectRasterizer.Solid, 1,
                    LINE_WIDTH, Material, null, false, -1, MyBillboard.BlendTypeEnum.Standard);
            }
            MySimpleObjectDraw.DrawTransparentBox(ref matrix, ref box, ref line, MySimpleObjectRasterizer.Wireframe, 1,
                LINE_WIDTH, null, Material, false, -1, MyBillboard.BlendTypeEnum.PostPP);
        }

        public void Cancel()
        {
            _gizmo?.Cancel();
            _gizmo = null;
            _grabbed = null;
            _dragging = false;
            _group.Clear();
            _rotation = MatrixD.Identity;
            _offset = Vector3D.Zero;
        }

        bool IGizmoTarget.HasNodes => IsStaged;

        int IGizmoTarget.NodeCount => 1;

        int IGizmoTarget.DefaultNode => 0;

        // The gizmo's frame is the grid where the move puts it: the node is its origin, the pivot.
        Vector3D IGizmoTarget.NodeLocal(int node)
        {
            return Vector3D.Zero;
        }

        void IGizmoTarget.BeginDrag()
        {
            _dragOffset = _offset;
            _dragRotation = _rotation;
            _dragTarget = Target;
        }

        bool IGizmoTarget.Resizes(int node) => false;

        void IGizmoTarget.Drag(int node, Vector3I offset, GizmoModifiers modifiers, Vector3I facing)
        {
            _offset = _dragOffset + Vector3D.TransformNormal((Vector3D)offset * _grabbed.GridSize, _dragTarget);
        }

        // Ctrl leaves the move off the cells.
        void IFreeGizmoTarget.DragFree(int node, Vector3D cells)
        {
            _offset = _dragOffset + Vector3D.TransformNormal(cells * _grabbed.GridSize, _dragTarget);
        }

        bool IGizmoTarget.CanRotate => true;

        void IGizmoTarget.Rotate(GridRotation turn)
        {
            _rotation = MoveTransform.ToMatrix(turn) * _dragRotation;
        }

        bool IFreeGizmoTarget.FreeRotation => MoveOptions.FreeRotation;

        void IFreeGizmoTarget.RotateFree(int axis, double radians)
        {
            var unit = Vector3D.Zero;
            unit.SetDim(axis, 1);
            _rotation = MatrixD.CreateFromAxisAngle(unit, radians) * _dragRotation;
        }
    }
}
