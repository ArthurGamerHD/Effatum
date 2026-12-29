using System.Collections.Generic;
using BuildersToolkit.Client.Editing;
using BuildersToolkit.Client.Editor.ToolSettings;
using BuildersToolkit.Client.Helpers;
using BuildersToolkit.Client.Hud;
using BuildersToolkit.Client.Keybinding;
using BuildersToolkit.Client.Networking;
using BuildersToolkit.Client.Tools;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Common.Networking;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRage.Game;
using VRage.Utils;
using VRageMath;
using VRageRender;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>
    /// Move Pivot: the context grid's new origin and orientation, picked first and applied on confirm. It starts on the
    /// current pivot, whose axes are drawn there; a click on a block puts it on the cell clicked, Box Select's handles
    /// (<see cref="CellGizmo"/>) move it a cell at a time and their rings turn its axes in quarter turns. Confirm moves
    /// the pivot there: the blocks stay where they are; their coordinates and orientations and the grid's entity id
    /// change (the server rebuilds the grid around the new origin, see Server.Editing.GridMoveEdits.MovePivot), and
    /// the editor follows the new grid.
    /// </summary>
    sealed class PivotTool : IEditorTool, IGizmoTarget
    {
        const float HOVER_ALPHA = 0.2f;
        const float PENDING_ALPHA = 0.3f;
        const double AXIS_LENGTH = 1.5;
        const float AXIS_WIDTH = 0.04f;

        static readonly MyStringId Material = MyStringId.GetOrCompute("Square");
        static readonly Color[] AxisColors = { new Color(230, 60, 60), new Color(60, 200, 60), new Color(60, 110, 240) };

        readonly IMyCubeGrid _grid;
        readonly CellGizmo _gizmo;
        Vector3I _pending;
        GridRotation _rotation = GridRotation.Identity;
        Vector3I _dragStart;
        GridRotation _dragRotation;
        bool _waiting;

        public PivotTool(IMyCubeGrid grid)
        {
            _grid = grid;
            _gizmo = new CellGizmo(grid, this);
            Settings = new IToolSettings[] { new PivotSettings(this) };
        }

        /// <summary>The cell the pivot moves to on confirm; zero, the current pivot, until one is picked.</summary>
        public Vector3I Pending
        {
            get { return _pending; }
            set { _pending = value; }
        }

        /// <summary>
        /// The new axes, each as a direction of the grid as it is now (a rotation, never a mirror); identity until
        /// turned.
        /// </summary>
        public GridRotation Rotation
        {
            get { return _rotation; }
            set { _rotation = value; }
        }

        /// <summary>A new pivot or orientation is picked, to be confirmed.</summary>
        public bool HasPending => _pending != Vector3I.Zero || !_rotation.IsIdentity;

        /// <summary>The axes whose forward (-Z) and up (+Y) are the given perpendicular grid directions.</summary>
        public static GridRotation FromForwardUp(Vector3I forward, Vector3I up)
        {
            Vector3I z = -forward;
            return new GridRotation(GridRotation.Cross(up, z), up, z);
        }

        public const string NAME = "Move Pivot";

        public const string ICON = "BuildersToolkit_Pivot";

        public const string DESCRIPTION =
            "Moves the grid's pivot, its origin, and turns its axes. Click a block to put the new pivot on the cell " +
            "clicked, or drag the arrows or squares to move it a cell at a time; drag the rings, or pick Forward and " +
            "Up, to turn the grid's axes. Confirm moves the pivot there. Nothing moves in the world; block coordinates " +
            "start from the new pivot. Undo puts the old pivot back.";

        public string Name => NAME;

        public string Icon => ICON;

        public string Description => DESCRIPTION;

        public IReadOnlyList<IToolSettings> Settings { get; }

        public string Status => null;

        public void HandleInput(EditorAim aim, bool free)
        {
            if (_waiting || _gizmo.HandleInput(aim, free))
                return;
            if (!free || !Keybinds.Editor.UseTool.IsNewPressed())
                return;
            Vector3I cell;
            if (!TryAimedCell(aim, out cell) || cell == _pending)
                return;
            _pending = cell;
            AudioHelper.Play(AudioHelper.HudClick);
        }

        public bool Confirm()
        {
            if (_waiting)
                return true;
            if (!HasPending)
            {
                FailureToast.Show("Click a block, drag the handles or turn the axes to pick the new pivot first");
                return true;
            }
            _waiting = true;
            _gizmo.Cancel();
            JobClient.Send(new GridPivotJobPacket
            {
                GridId = _grid.EntityId,
                Cell = _pending,
                AxisX = _rotation.X,
                AxisY = _rotation.Y
            }, result =>
            {
                _waiting = false;
                if (!result.Success)
                    return;
                // The grid is a new one now, whose tools start over; this one stays for a failure only.
                _pending = Vector3I.Zero;
                _rotation = GridRotation.Identity;
            });
            AudioHelper.Play(AudioHelper.HudClick);
            return true;
        }

        bool TryAimedCell(EditorAim aim, out Vector3I cell)
        {
            cell = Vector3I.Zero;
            if (aim.AnyBlock == null || aim.AnyBlock.CubeGrid != _grid)
                return false;
            cell = aim.AnyCell;
            return true;
        }

        public void Draw(EditorAim aim)
        {
            DrawAxes(Vector3I.Zero, GridRotation.Identity, HasPending ? 0.35f : 1f);
            Vector3I cell;
            if (!_waiting && !_gizmo.HasMouse && TryAimedCell(aim, out cell) && cell != _pending)
                SelectionContext.DrawRegion(_grid, cell, cell, Color.White, HOVER_ALPHA, 0.02);
            if (HasPending)
            {
                SelectionContext.DrawRegion(_grid, _pending, _pending, SelectionColors.First, PENDING_ALPHA, 0.05, true,
                    null, MyBillboard.BlendTypeEnum.PostPP);
                DrawAxes(_pending, _rotation, 1f);
            }
            if (!_waiting)
                _gizmo.Draw();
        }

        // Axes' +X, +Y and +Z from a cell's centre, over everything.
        void DrawAxes(Vector3I cell, GridRotation axes, float alpha)
        {
            MatrixD world = _grid.WorldMatrix;
            Vector3D origin = _grid.GridIntegerToWorld(cell);
            float length = (float)(AXIS_LENGTH * _grid.GridSize);
            for (int i = 0; i < 3; i++)
            {
                Vector3I local = i == 0 ? axes.X : i == 1 ? axes.Y : axes.Z;
                Vector3D axis = Vector3D.TransformNormal((Vector3D)local, world);
                MyTransparentGeometry.AddLineBillboard(Material, (AxisColors[i] * alpha).ToVector4(), origin,
                    (Vector3)axis, length, AXIS_WIDTH, MyBillboard.BlendTypeEnum.PostPP);
            }
        }

        public void Cancel()
        {
            _pending = Vector3I.Zero;
            _rotation = GridRotation.Identity;
            _gizmo.Cancel();
        }

        bool IGizmoTarget.HasNodes => true;

        int IGizmoTarget.NodeCount => 1;

        int IGizmoTarget.DefaultNode => 0;

        Vector3D IGizmoTarget.NodeLocal(int node)
        {
            return (Vector3D)_pending * _grid.GridSize;
        }

        void IGizmoTarget.BeginDrag()
        {
            _dragStart = _pending;
            _dragRotation = _rotation;
        }

        bool IGizmoTarget.Resizes(int node) => false;

        void IGizmoTarget.Drag(int node, Vector3I offset, GizmoModifiers modifiers, Vector3I facing)
        {
            _pending = _dragStart + offset;
        }

        bool IGizmoTarget.CanRotate => true;

        // Each turn is from the drag's start, so turning back puts the axes back.
        void IGizmoTarget.Rotate(GridRotation turn)
        {
            _rotation = _dragRotation.Then(turn);
        }
    }
}
