using System;
using BuildersToolkit.Client.Helpers;
using BuildersToolkit.Client.Hud;
using BuildersToolkit.Client.Keybinding;
using BuildersToolkit.Common.Grids;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>The modifiers held through a gizmo drag, as image editors and CAD programs take them.</summary>
    [Flags]
    enum GizmoModifiers
    {
        None = 0,

        /// <summary>Shift: a resize keeps the box's proportions; a move keeps to one axis.</summary>
        Constrain = 1,

        /// <summary>Alt: a resize goes both ways about the box's centre; a move of the centre moves faces only.</summary>
        Centre = 2,

        /// <summary>Ctrl: no snapping, where there is any to leave off (free moves and turns).</summary>
        Free = 4
    }

    /// <summary>What a <see cref="CellGizmo"/> moves: points on the context grid it shows as nodes.</summary>
    interface IGizmoTarget
    {
        /// <summary>Whether there is anything to move: the gizmo shows nothing otherwise.</summary>
        bool HasNodes { get; }

        int NodeCount { get; }

        /// <summary>The node the gizmo goes back to on <see cref="CellGizmo.Reset"/>.</summary>
        int DefaultNode { get; }

        /// <summary>In metres, in the grid's own frame.</summary>
        Vector3D NodeLocal(int node);

        /// <summary>A drag begins: what it moves is kept as it is now, for <see cref="Drag"/> to move from.</summary>
        void BeginDrag();

        /// <summary>Whether dragging the node resizes what it moves (a box's corner) rather than moving it.</summary>
        bool Resizes(int node);

        /// <summary>
        /// The drag of <paramref name="node"/> has gone <paramref name="offset"/> cells since it began, with
        /// <paramref name="modifiers"/> held; <paramref name="facing"/> is the side, along each axis, its handles point
        /// to.
        /// </summary>
        void Drag(int node, Vector3I offset, GizmoModifiers modifiers, Vector3I facing);

        /// <summary>Whether the gizmo has rings that turn what it moves.</summary>
        bool CanRotate { get; }

        /// <summary>The drag of a ring has turned what it moves by <paramref name="turn"/> since it began.</summary>
        void Rotate(GridRotation turn);
    }

    /// <summary>A <see cref="IGizmoTarget"/> whose rings may turn it by any angle, not only in quarter turns.</summary>
    interface IFreeGizmoTarget : IGizmoTarget
    {
        /// <summary>Whether the rings turn freely now: <see cref="RotateFree"/> then, else <see cref="IGizmoTarget.Rotate"/>.</summary>
        bool FreeRotation { get; }

        /// <summary>
        /// The drag of the ring about <paramref name="axis"/> (0 X, 1 Y, 2 Z) has turned what it moves by
        /// <paramref name="radians"/> since it began, right-handed.
        /// </summary>
        void RotateFree(int axis, double radians);

        /// <summary>The drag of <paramref name="node"/> has gone <paramref name="cells"/> since it began, unsnapped.</summary>
        void DragFree(int node, Vector3D cells);
    }

    /// <summary>
    /// Axiom's handles: a cube on each of the target's nodes, and on the picked node a gizmo of three axis arrows and
    /// three plane squares, in the grid's axes. Dragging them moves the node in whole cells (what that does is the
    /// target's: the selection's corners resize its box, a placement's centre moves it). A target that can turn also
    /// gets a ring about each axis, which turns it in quarter turns.
    /// </summary>
    sealed class CellGizmo
    {
        // Sizes are fractions of the distance from the camera, so the gizmo keeps its size on screen.
        const double ARROW_LENGTH = 0.16;
        const double SHAFT_THICKNESS = 0.006;
        const double HEAD_LENGTH = 0.04;
        const double HEAD_RADIUS = 0.014;
        const int HEAD_SIDES = 12;
        const double PLANE_OFFSET = 0.06;
        const double PLANE_HALF = 0.018;
        const double NODE_HALF = 0.01;
        const double PICK_RADIUS = 0.018;
        const double PICK_SLACK = 1.4;
        const double AXIS_LINE_LENGTH = 1000.0;
        const double AXIS_LINE_THICKNESS = 0.002;
        const double AXIS_LINE_MIN_DEPTH = 0.25;
        const double RING_RADIUS = 0.13;
        const double RING_THICKNESS = 0.006;
        const double RING_PICK = 0.012;
        // The ring's arc stops short of the arrows it runs between, in radians at each end.
        const double RING_GAP = 0.25;
        const int RING_SEGMENTS = 48;

        // Axiom draws its handles over the world. Billboards are depth tested in every blend but additive, so they are
        // drawn shrunk toward the camera instead, the same on screen, where no block comes between: the gizmo nearer
        // than the nodes, which stay under it.
        const double GIZMO_DISTANCE = 0.9;
        const double NODE_DISTANCE = 1.0;

        // Far off along an axis seen end on, a cursor ray meets it a long way out.
        const int MAX_DRAG_CELLS = 256;

        // A free turn with Shift held goes in steps of this many radians (15 degrees).
        const double TURN_STEP = Math.PI / 12;

        static bool _hadMouse;

        static readonly MyStringId Material = MyStringId.GetOrCompute("Square");
        static readonly Color[] AxisColors = { new Color(230, 60, 60), new Color(60, 200, 60), new Color(60, 110, 240) };
        static readonly Color HoverColor = new Color(255, 220, 60);

        enum Part
        {
            None,
            AxisX,
            AxisY,
            AxisZ,
            PlaneX,
            PlaneY,
            PlaneZ,
            RingX,
            RingY,
            RingZ,
            Node
        }

        readonly Func<MatrixD> _frame;
        readonly double _cellSize;
        readonly IGizmoTarget _target;
        int _node;
        Part _hover;
        int _hoverNode;
        Part _drag;
        int _dragNode;
        Vector3D _dragOrigin;
        Vector3I _dragSigns;
        Vector2D _dragStart;
        int _dragTurns;
        bool _dragFreeTurn;
        MatrixD _dragFrame;

        public CellGizmo(IMyCubeGrid grid, IGizmoTarget target) : this(() => grid.WorldMatrix, grid.GridSize, target)
        {
        }

        /// <param name="frame">The world frame the nodes are in and the handles point along, which may turn.</param>
        /// <param name="cellSize">In metres: what one cell of a drag is.</param>
        public CellGizmo(Func<MatrixD> frame, double cellSize, IGizmoTarget target)
        {
            _frame = frame;
            _cellSize = cellSize;
            _target = target;
            _node = target.DefaultNode;
        }

        /// <summary>Whether a handle is under the cursor or being dragged: the mouse is the gizmo's.</summary>
        public bool HasMouse => _hover != Part.None || _drag != Part.None;

        public bool IsDragging => _drag != Part.None;

        /// <summary>The picked node, which has the handles; the target's default node if it has no longer.</summary>
        public int Node
        {
            get { return _node; }
            set { _node = value; }
        }

        // A target's nodes may go between frames.
        void KeepNode()
        {
            if (_node < 0 || _node >= _target.NodeCount)
                _node = _target.DefaultNode;
        }

        /// <summary>
        /// Whether any gizmo has had the mouse since the last call: the editor shows what the modifiers do then.
        /// </summary>
        public static bool TakeHadMouse()
        {
            bool had = _hadMouse;
            _hadMouse = false;
            return had;
        }

        static GizmoModifiers HeldModifiers()
        {
            var input = MyAPIGateway.Input;
            if (input == null)
                return GizmoModifiers.None;
            var held = GizmoModifiers.None;
            if (input.IsAnyShiftKeyPressed())
                held |= GizmoModifiers.Constrain;
            if (input.IsAnyAltKeyPressed())
                held |= GizmoModifiers.Centre;
            if (input.IsAnyCtrlKeyPressed())
                held |= GizmoModifiers.Free;
            return held;
        }

        /// <summary>Something new to move: the gizmo goes back to the target's default node.</summary>
        public void Reset()
        {
            _node = _target.DefaultNode;
            Cancel();
        }

        public void Cancel()
        {
            _hover = Part.None;
            _drag = Part.None;
        }

        /// <returns>Whether the gizmo has the mouse; the tool leaves the click alone then.</returns>
        public bool HandleInput(EditorAim aim, bool free)
        {
            var camera = MyAPIGateway.Session?.Camera;
            if (!_target.HasNodes || camera == null)
            {
                Cancel();
                return false;
            }
            KeepNode();
            Keybind use = Keybinds.Editor.UseTool;
            if (_drag != Part.None)
            {
                _hadMouse = true;
                if (!use.IsHeld(false))
                    _drag = Part.None;
                else if (aim.HasRay)
                    UpdateDrag(aim.Ray);
                return true;
            }
            _hover = free && aim.HasRay ? Pick(aim.Ray, camera.Position, out _hoverNode) : Part.None;
            if (_hover == Part.None)
                return false;
            _hadMouse = true;
            // Over a handle the click is the gizmo's, whatever modifiers come with it.
            if (!use.IsNewPressed(Modifiers.Ctrl | Modifiers.Shift | Modifiers.Alt))
                return true;
            if (_hover == Part.Node)
            {
                _node = _hoverNode;
                AudioHelper.Play(AudioHelper.HudClick);
                return true;
            }
            BeginDrag(_hover, aim.Ray, camera.Position);
            return true;
        }

        void BeginDrag(Part part, RayD ray, Vector3D camera)
        {
            Vector3D origin = NodeWorld(_node);
            Vector3I signs = Signs(origin, camera);
            Vector2D start;
            if (!DragParameter(part, origin, signs, ray, out start))
                return;
            _drag = part;
            _dragNode = _node;
            _dragOrigin = origin;
            _dragSigns = signs;
            _dragStart = start;
            _dragTurns = 0;
            _dragFreeTurn = false;
            _dragFrame = _frame();
            _target.BeginDrag();
        }

        void UpdateDrag(RayD ray)
        {
            Vector2D now;
            if (!DragParameter(_drag, _dragOrigin, _dragSigns, ray, out now))
                return;
            Vector2D delta = now - _dragStart;
            if (_drag >= Part.RingX && _drag <= Part.RingZ)
            {
                UpdateTurn(_drag - Part.RingX, delta.X);
                return;
            }
            GizmoModifiers modifiers = HeldModifiers();
            var metres = Vector3D.Zero;
            if (_drag <= Part.AxisZ)
                metres.SetDim(_drag - Part.AxisX, delta.X);
            else
            {
                int normal = _drag - Part.PlaneX;
                metres.SetDim((normal + 1) % 3, delta.X);
                metres.SetDim((normal + 2) % 3, delta.Y);
                // Shift keeps a move to the axis it has gone furthest along; a resize keeps proportions instead.
                if ((modifiers & GizmoModifiers.Constrain) != 0 && !_target.Resizes(_dragNode))
                {
                    if (Math.Abs(delta.X) >= Math.Abs(delta.Y))
                        metres.SetDim((normal + 2) % 3, 0);
                    else
                        metres.SetDim((normal + 1) % 3, 0);
                }
            }

            var free = _target as IFreeGizmoTarget;
            if ((modifiers & GizmoModifiers.Free) != 0 && free != null)
            {
                Vector3D cells = metres / _cellSize;
                free.DragFree(_dragNode, Vector3D.Clamp(cells, new Vector3D(-MAX_DRAG_CELLS), new Vector3D(MAX_DRAG_CELLS)));
                return;
            }
            var offset = new Vector3I(Cells(metres.X, _cellSize), Cells(metres.Y, _cellSize), Cells(metres.Z, _cellSize));
            _target.Drag(_dragNode, offset, modifiers, _dragSigns);
        }

        void UpdateTurn(int axis, double radians)
        {
            radians = Math.IEEERemainder(radians, 2 * Math.PI);
            GizmoModifiers modifiers = HeldModifiers();
            var free = _target as IFreeGizmoTarget;
            // Ctrl turns the other way of the two: snapped where the target turns freely, freely where it snaps.
            bool freely = free != null && free.FreeRotation != ((modifiers & GizmoModifiers.Free) != 0);
            if (freely)
            {
                if ((modifiers & GizmoModifiers.Constrain) != 0)
                    radians = Math.Round(radians / TURN_STEP) * TURN_STEP;
                free.RotateFree(axis, radians);
                _dragFreeTurn = true;
                return;
            }
            int turns = ((int)Math.Round(radians / (Math.PI / 2)) % 4 + 4) % 4;
            if (turns == _dragTurns && !_dragFreeTurn)
                return;
            _dragFreeTurn = false;
            _dragTurns = turns;
            Vector3I unit = Vector3I.Zero;
            unit[axis] = 1;
            GridRotation quarter = GridRotation.QuarterTurn(unit);
            GridRotation turn = GridRotation.Identity;
            for (int i = 0; i < turns; i++)
                turn = turn.Then(quarter);
            _target.Rotate(turn);
        }

        static int Cells(double metres, double size)
        {
            return MathHelper.Clamp((int)Math.Round(metres / size), -MAX_DRAG_CELLS, MAX_DRAG_CELLS);
        }

        // Where the cursor ray is along the dragged axis (X), or on the dragged plane along its two other axes (X, Y),
        // in metres from the node; for a ring, the angle about its axis (X) from the next axis toward the one after,
        // the way a right-handed quarter turn goes. False when the ray runs along the axis or the plane.
        bool DragParameter(Part part, Vector3D origin, Vector3I signs, RayD ray, out Vector2D value)
        {
            value = Vector2D.Zero;
            if (part >= Part.AxisX && part <= Part.AxisZ)
            {
                Vector3D axis = Axis(part - Part.AxisX);
                double along = Vector3D.Dot(axis, ray.Direction);
                double denominator = 1 - along * along;
                if (denominator < 1e-4)
                    return false;
                Vector3D w = origin - ray.Position;
                value.X = (along * Vector3D.Dot(ray.Direction, w) - Vector3D.Dot(axis, w)) / denominator;
                return true;
            }
            if (part >= Part.PlaneX && part <= Part.PlaneZ)
            {
                int normal = part - Part.PlaneX;
                Vector3D hit;
                if (!PlaneHit(Axis(normal), origin, ray, out hit))
                    return false;
                value.X = Vector3D.Dot(hit - origin, Axis((normal + 1) % 3));
                value.Y = Vector3D.Dot(hit - origin, Axis((normal + 2) % 3));
                return true;
            }
            if (part >= Part.RingX && part <= Part.RingZ)
            {
                int axis = part - Part.RingX;
                Vector3D hit;
                if (!PlaneHit(Axis(axis), origin, ray, out hit))
                    return false;
                value.X = Math.Atan2(Vector3D.Dot(hit - origin, Axis((axis + 2) % 3)),
                    Vector3D.Dot(hit - origin, Axis((axis + 1) % 3)));
                return true;
            }
            return false;
        }

        static bool PlaneHit(Vector3D normal, Vector3D point, RayD ray, out Vector3D hit)
        {
            hit = Vector3D.Zero;
            double facing = Vector3D.Dot(normal, ray.Direction);
            if (Math.Abs(facing) < 1e-3)
                return false;
            double distance = Vector3D.Dot(normal, point - ray.Position) / facing;
            if (distance <= 0)
                return false;
            hit = ray.Position + ray.Direction * distance;
            return true;
        }

        // The gizmo's handles come before the nodes: the gizmo stands on one.
        Part Pick(RayD ray, Vector3D camera, out int pickedNode)
        {
            pickedNode = 0;
            Vector3D origin = NodeWorld(_node);
            double scale = Vector3D.Distance(camera, origin);
            Vector3I signs = Signs(origin, camera);
            Part best = Part.None;
            double bestDistance = double.MaxValue;
            for (int i = 0; i < 3; i++)
            {
                Vector3D direction = Axis(i) * signs[i];
                Vector3D tip = origin + direction * (ARROW_LENGTH + HEAD_LENGTH) * scale;
                double along;
                if (RaySegmentDistance(ray, origin, tip, out along) <= PICK_RADIUS * scale && along < bestDistance)
                {
                    best = Part.AxisX + i;
                    bestDistance = along;
                }

                Vector3D u = Axis((i + 1) % 3) * signs[(i + 1) % 3];
                Vector3D v = Axis((i + 2) % 3) * signs[(i + 2) % 3];
                Vector3D center = origin + (u + v) * PLANE_OFFSET * scale;
                Vector3D hit;
                if (PlaneHit(Axis(i), center, ray, out hit))
                {
                    double reach = PLANE_HALF * PICK_SLACK * scale;
                    double distance = Vector3D.Distance(ray.Position, hit);
                    if (Math.Abs(Vector3D.Dot(hit - center, u)) <= reach &&
                        Math.Abs(Vector3D.Dot(hit - center, v)) <= reach && distance < bestDistance)
                    {
                        best = Part.PlaneX + i;
                        bestDistance = distance;
                    }
                }

                if (_target.CanRotate && PlaneHit(Axis(i), origin, ray, out hit))
                {
                    double a = Vector3D.Dot(hit - origin, u) / scale;
                    double b = Vector3D.Dot(hit - origin, v) / scale;
                    double angle = Math.Atan2(b, a);
                    double distance = Vector3D.Distance(ray.Position, hit);
                    if (Math.Abs(Math.Sqrt(a * a + b * b) - RING_RADIUS) <= RING_PICK && angle >= RING_GAP * 0.5 &&
                        angle <= Math.PI / 2 - RING_GAP * 0.5 && distance < bestDistance)
                    {
                        best = Part.RingX + i;
                        bestDistance = distance;
                    }
                }
            }
            if (best != Part.None)
                return best;

            for (int i = 0; i < _target.NodeCount; i++)
            {
                Vector3D node = NodeWorld(i);
                double half = NODE_HALF * PICK_SLACK * Vector3D.Distance(camera, node);
                var box = new BoundingBoxD(node - half, node + half);
                double? distance = box.Intersects(ray);
                if (distance.HasValue && distance.Value < bestDistance)
                {
                    best = Part.Node;
                    pickedNode = i;
                    bestDistance = distance.Value;
                }
            }
            return best;
        }

        // The closest the ray comes to the segment, and how far along the ray that is.
        static double RaySegmentDistance(RayD ray, Vector3D from, Vector3D to, out double along)
        {
            Vector3D segment = to - from;
            Vector3D r = ray.Position - from;
            double a = Vector3D.Dot(ray.Direction, ray.Direction);
            double b = Vector3D.Dot(ray.Direction, segment);
            double c = Vector3D.Dot(ray.Direction, r);
            double e = Vector3D.Dot(segment, segment);
            double f = Vector3D.Dot(segment, r);
            double denominator = a * e - b * b;
            double s = denominator > 1e-12 ? Math.Max((b * f - c * e) / denominator, 0) : 0;
            double t = e > 1e-12 ? (b * s + f) / e : 0;
            if (t < 0)
            {
                t = 0;
                s = Math.Max(-c / a, 0);
            }
            else if (t > 1)
            {
                t = 1;
                s = Math.Max((b - c) / a, 0);
            }
            along = s;
            return Vector3D.Distance(ray.Position + ray.Direction * s, from + segment * t);
        }

        /// <summary>Each frame with the world's billboards.</summary>
        public void Draw()
        {
            var camera = MyAPIGateway.Session?.Camera;
            if (!_target.HasNodes || camera == null)
                return;
            KeepNode();
            Vector3D eye = camera.Position;
            for (int i = 0; i < _target.NodeCount; i++)
                DrawNode(i, eye);

            int node = _drag != Part.None ? _dragNode : _node;
            Vector3D origin = NodeWorld(node);
            Vector3I signs = _drag != Part.None ? _dragSigns : Signs(origin, eye);
            double scale = Vector3D.Distance(eye, origin);
            if (scale < 1e-3)
                return;
            double shrink = GIZMO_DISTANCE / scale;
            Vector3D near = eye + (origin - eye) * shrink;
            Part lit = _drag != Part.None ? _drag : _hover;

            for (int i = 0; i < 3; i++)
            {
                Color color = lit == Part.AxisX + i ? HoverColor : AxisColors[i];
                Vector3D direction = Axis(i) * signs[i];
                Vector3D start = near + direction * NODE_HALF * GIZMO_DISTANCE;
                float shaft = (float)((ARROW_LENGTH - NODE_HALF) * GIZMO_DISTANCE);
                MyTransparentGeometry.AddLineBillboard(Material, color.ToVector4(), start, (Vector3)direction, shaft,
                    (float)(SHAFT_THICKNESS * GIZMO_DISTANCE));
                // The cone's apex is its matrix's origin and it opens along Forward: point it back at the shaft.
                Vector3D tip = near + direction * (ARROW_LENGTH + HEAD_LENGTH) * GIZMO_DISTANCE;
                MatrixD cone = MatrixD.CreateWorld(tip, -direction, Vector3D.CalculatePerpendicularVector(direction));
                MySimpleObjectDraw.DrawTransparentCone(ref cone, (float)(HEAD_RADIUS * GIZMO_DISTANCE),
                    (float)(HEAD_LENGTH * GIZMO_DISTANCE), ref color, HEAD_SIDES, Material);

                Color planeColor = lit == Part.PlaneX + i ? HoverColor : AxisColors[i];
                Vector3D u = Axis((i + 1) % 3) * signs[(i + 1) % 3];
                Vector3D v = Axis((i + 2) % 3) * signs[(i + 2) % 3];
                MyTransparentGeometry.AddBillboardOriented(Material, planeColor.ToVector4(),
                    near + (u + v) * PLANE_OFFSET * GIZMO_DISTANCE, (Vector3)u, (Vector3)v,
                    (float)(PLANE_HALF * GIZMO_DISTANCE));

                if (!_target.CanRotate)
                    continue;
                // The ring dragged shows whole, the way it turns; the others are the arc on the camera's side.
                if (_drag == Part.RingX + i)
                    DrawArc(near, u, v, 0, 2 * Math.PI, RING_SEGMENTS, HoverColor);
                else
                    DrawArc(near, u, v, RING_GAP, Math.PI / 2 - RING_GAP, RING_SEGMENTS / 4,
                        lit == Part.RingX + i ? HoverColor : AxisColors[i]);
            }

            if (lit >= Part.AxisX && lit <= Part.AxisZ)
                DrawAxisLine(lit - Part.AxisX, origin, camera.WorldMatrix.Forward, eye);
            else if (lit >= Part.PlaneX && lit <= Part.PlaneZ)
            {
                int normal = lit - Part.PlaneX;
                DrawAxisLine((normal + 1) % 3, origin, camera.WorldMatrix.Forward, eye);
                DrawAxisLine((normal + 2) % 3, origin, camera.WorldMatrix.Forward, eye);
            }
        }

        static void DrawArc(Vector3D center, Vector3D u, Vector3D v, double from, double to, int segments, Color color)
        {
            double radius = RING_RADIUS * GIZMO_DISTANCE;
            Vector4 tint = color.ToVector4();
            Vector3D previous = center + (u * Math.Cos(from) + v * Math.Sin(from)) * radius;
            for (int s = 1; s <= segments; s++)
            {
                double angle = from + (to - from) * s / segments;
                Vector3D point = center + (u * Math.Cos(angle) + v * Math.Sin(angle)) * radius;
                Vector3D line = point - previous;
                double length = line.Length();
                MyTransparentGeometry.AddLineBillboard(Material, tint, previous, (Vector3)(line / length),
                    (float)length, (float)(RING_THICKNESS * GIZMO_DISTANCE));
                previous = point;
            }
        }

        // The node's cube, lit from above as Axiom's: the grid's up face brightest.
        void DrawNode(int node, Vector3D eye)
        {
            Vector3D position = NodeWorld(node);
            double distance = Vector3D.Distance(eye, position);
            if (distance < 1e-3)
                return;
            MatrixD matrix = Frame();
            matrix.Translation = eye + (position - eye) * (NODE_DISTANCE / distance);
            double half = NODE_HALF * NODE_DISTANCE;
            var box = new BoundingBoxD(new Vector3D(-half), new Vector3D(half));
            bool lit = _hover == Part.Node && _hoverNode == node;
            Color top = lit ? HoverColor : Color.White;
            Color side = Color.Lerp(top, Color.Black, 0.15f);
            Color front = Color.Lerp(top, Color.Black, 0.3f);
            Color bottom = Color.Lerp(top, Color.Black, 0.45f);
            Color wire = top;
            MySimpleObjectDraw.DrawTransparentBox(ref matrix, ref box, ref side, ref top, ref front, ref side,
                ref bottom, ref front, ref wire, MySimpleObjectRasterizer.Solid, 1, 0.001f, Material);
        }

        // The dragged axis through the node, both ways, as far as it is in front of the camera.
        void DrawAxisLine(int axis, Vector3D origin, Vector3D forward, Vector3D eye)
        {
            Vector3D direction = Axis(axis);
            double scale = Vector3D.Distance(eye, origin);
            double depth = Vector3D.Dot(origin - eye, forward);
            double rate = Vector3D.Dot(direction, forward);
            double minDepth = AXIS_LINE_MIN_DEPTH * scale;
            double from = -AXIS_LINE_LENGTH;
            double to = AXIS_LINE_LENGTH;
            if (Math.Abs(rate) > 1e-6)
            {
                double limit = (minDepth - depth) / rate;
                if (rate > 0)
                    from = Math.Max(from, limit);
                else
                    to = Math.Min(to, limit);
            }
            else if (depth < minDepth)
                return;
            if (to <= from)
                return;
            double shrink = GIZMO_DISTANCE / scale;
            Vector3D start = eye + (origin + direction * from - eye) * shrink;
            Vector3D end = eye + (origin + direction * to - eye) * shrink;
            Vector3D line = end - start;
            double length = line.Length();
            if (length < 1e-6)
                return;
            MyTransparentGeometry.AddLineBillboard(Material, AxisColors[axis].ToVector4(), start,
                (Vector3)(line / length), (float)length, (float)(AXIS_LINE_THICKNESS * GIZMO_DISTANCE));
        }

        // Each arrow points to the camera's side of the node along its axis, as Axiom's.
        Vector3I Signs(Vector3D origin, Vector3D eye)
        {
            Vector3D toEye = eye - origin;
            return new Vector3I(Vector3D.Dot(toEye, Axis(0)) >= 0 ? 1 : -1, Vector3D.Dot(toEye, Axis(1)) >= 0 ? 1 : -1,
                Vector3D.Dot(toEye, Axis(2)) >= 0 ? 1 : -1);
        }

        Vector3D Axis(int index)
        {
            MatrixD matrix = Frame();
            return index == 0 ? matrix.Right : index == 1 ? matrix.Up : matrix.Backward;
        }

        Vector3D NodeWorld(int node)
        {
            return Vector3D.Transform(_target.NodeLocal(node), Frame());
        }

        // A drag keeps the axes it began with, so a ring turning the frame does not turn under the cursor; the frame's
        // origin still follows.
        MatrixD Frame()
        {
            MatrixD live = _frame();
            if (_drag == Part.None)
                return live;
            MatrixD held = _dragFrame;
            held.Translation = live.Translation;
            return held;
        }
    }
}
