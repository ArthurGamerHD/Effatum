using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using BuildersToolkit.Client.Editing;
using BuildersToolkit.Client.Editor.ToolSettings;
using BuildersToolkit.Client.Helpers;
using BuildersToolkit.Client.Keybinding;
using BuildersToolkit.Client.Tools;
using BuildersToolkit.Common.Grids;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;
using VRageRender;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>
    /// Ruler: each click on a block of the context grid adds a node on the cell clicked. In Line mode each node is
    /// joined to the one before by a line with its length in the middle; in Circle mode each node after the first is on
    /// a circle about the node before it. Lengths are in blocks (the cells a straight line of blocks between two nodes
    /// takes, both ends included) or in metres between the cells' centres. Nodes are picked and moved with
    /// <see cref="CellGizmo"/>'s handles, deleted, and lines split into several. Nothing in the world changes.
    /// </summary>
    sealed class RulerTool : IEditorTool, IGizmoTarget
    {
        const float NODE_ALPHA = 0.3f;
        const float PICKED_ALPHA = 0.5f;
        const float HOVER_ALPHA = 0.2f;
        // Metres from the camera the lines and lengths are drawn at; their sizes are fractions of it.
        const float DRAW_DISTANCE = 0.9f;
        const float LINE_WIDTH = 0.004f;
        const float TEXT_HEIGHT = 0.05f;
        const int CIRCLE_SEGMENTS = 96;

        static readonly MyStringId LineMaterial = MyStringId.GetOrCompute("Square");
        static readonly Color LineColor = new Color(255, 210, 60);

        readonly IMyCubeGrid _grid;
        readonly CellGizmo _gizmo;
        readonly RulerSettings _settings;
        readonly List<Vector3I> _nodes = new List<Vector3I>();
        Vector3I _dragStart;
        string _description;
        RulerMode _describedMode;
        RulerUnits _describedUnits;

        public RulerTool(IMyCubeGrid grid)
        {
            _grid = grid;
            _gizmo = new CellGizmo(grid, this);
            _settings = new RulerSettings(this);
            Settings = new IToolSettings[] { _settings };
        }

        public const string NAME = "Ruler";

        public const string ICON = "BuildersToolkit_Ruler";

        public const string DESCRIPTION =
            "Measures in blocks or metres. Click blocks to add nodes; each is joined to the one before, with the " +
            "length between them, or in Circle mode is on a circle about it. Click a node's cube to pick it, drag its " +
            "arrows to move it, Delete to delete it; Split adds nodes along the lines.";

        public string Name => NAME;

        public string Icon => ICON;

        public string Description => DESCRIPTION;

        public IReadOnlyList<IToolSettings> Settings { get; }

        public IReadOnlyList<Vector3I> Nodes => _nodes;

        /// <summary>The node with the handles; 0 when there are none.</summary>
        public int Picked => _nodes.Count == 0 ? 0 : Math.Min(Math.Max(_gizmo.Node, 0), _nodes.Count - 1);

        /// <summary>The blocks a straight line of blocks from <paramref name="a"/> to <paramref name="b"/> takes, both ends included.</summary>
        public static int Count(Vector3I a, Vector3I b)
        {
            Vector3I d = Vector3I.Abs(b - a);
            return Math.Max(d.X, Math.Max(d.Y, d.Z)) + 1;
        }

        public void HandleInput(EditorAim aim, bool free)
        {
            if (_nodes.Count > 0 && !_gizmo.IsDragging && Keybinds.Ruler.DeleteNode.IsNewPressed())
            {
                DeleteNode(Picked);
                AudioHelper.Play(AudioHelper.HudClick);
                return;
            }
            if (_gizmo.HandleInput(aim, free))
                return;
            if (!free || !Keybinds.Editor.UseTool.IsNewPressed())
                return;
            Vector3I cell;
            if (!TryAimedCell(aim, out cell) || (_nodes.Count > 0 && _nodes[_nodes.Count - 1] == cell))
                return;
            _nodes.Add(cell);
            _gizmo.Node = _nodes.Count - 1;
            Changed();
            AudioHelper.Play(AudioHelper.HudClick);
        }

        public void MoveNode(int node, Vector3I cell)
        {
            _nodes[node] = cell;
            Changed();
        }

        /// <summary>The picked node stays at the same place in the list, which is the next node now, or the last.</summary>
        public void DeleteNode(int node)
        {
            if (node < 0 || node >= _nodes.Count)
                return;
            _nodes.RemoveAt(node);
            _gizmo.Node = Math.Min(node, _nodes.Count - 1);
            _gizmo.Cancel();
            Changed();
        }

        /// <summary>
        /// Splits the line from <paramref name="node"/> to the next into <paramref name="parts"/>, with a node on the
        /// nearest cell to each place between; places that round to the same cell get one node.
        /// </summary>
        public void Split(int node, int parts)
        {
            if (node < 0 || node + 1 >= _nodes.Count)
                return;
            int added = SplitLine(node, parts);
            if (_gizmo.Node > node)
                _gizmo.Node += added;
            Changed();
        }

        public void SplitAll(int parts)
        {
            int picked = Picked;
            for (int node = _nodes.Count - 2; node >= 0; node--)
            {
                int added = SplitLine(node, parts);
                if (picked > node)
                    picked += added;
            }
            _gizmo.Node = picked;
            Changed();
        }

        int SplitLine(int node, int parts)
        {
            Vector3I a = _nodes[node], b = _nodes[node + 1];
            Vector3D step = (Vector3D)(b - a) / parts;
            int added = 0;
            Vector3I previous = a;
            for (int k = 1; k < parts; k++)
            {
                Vector3D place = (Vector3D)a + step * k;
                var cell = new Vector3I((int)Math.Round(place.X), (int)Math.Round(place.Y), (int)Math.Round(place.Z));
                if (cell == previous || cell == b)
                    continue;
                _nodes.Insert(node + 1 + added, cell);
                added++;
                previous = cell;
            }
            return added;
        }

        void Changed()
        {
            _description = null;
        }

        public string Describe()
        {
            if (_description == null || _describedMode != _settings.Mode || _describedUnits != _settings.Units)
            {
                _describedMode = _settings.Mode;
                _describedUnits = _settings.Units;
                _description = Write();
            }
            return _description;
        }

        string Write()
        {
            if (_nodes.Count == 0)
                return "Click a block to add the first node";
            if (_nodes.Count == 1)
                return "Click another block to measure to it";
            var text = new StringBuilder();
            bool circle = _settings.Mode == RulerMode.Circle;
            for (int i = 1; i < _nodes.Count; i++)
            {
                text.Append(i).Append(": ");
                if (circle)
                    WriteCircle(text, _nodes[i - 1], _nodes[i]);
                else
                    WriteLine(text, _nodes[i - 1], _nodes[i]);
                text.Append('\n');
            }
            text.Append(_nodes.Count).Append(" nodes");
            if (circle)
                return text.ToString();

            Vector3I first = _nodes[0], last = _nodes[_nodes.Count - 1];
            Vector3I min = first, max = first;
            double path = 0;
            int pathBlocks = 1;
            for (int i = 1; i < _nodes.Count; i++)
            {
                path += Metres(_nodes[i - 1], _nodes[i]);
                pathBlocks += Count(_nodes[i - 1], _nodes[i]) - 1;
                min = Vector3I.Min(min, _nodes[i]);
                max = Vector3I.Max(max, _nodes[i]);
            }
            Vector3I span = Vector3I.Abs(last - first);
            Vector3I bounds = max - min + Vector3I.One;
            bool blocks = _settings.Units == RulerUnits.Blocks;
            if (_nodes.Count > 2)
                text.Append("\nAlong the path: ").Append(blocks ? Blocks(pathBlocks) : Format(path));
            text.Append("\nFirst to last: ").Append(blocks ? Blocks(Count(first, last)) : Format(Metres(first, last)));
            text.Append("\nManhattan: ").Append(blocks
                ? Blocks(span.X + span.Y + span.Z + 1)
                : Format((span.X + span.Y + span.Z) * _grid.GridSize));
            text.Append("\nBounds: ").Append(blocks
                ? bounds.X + " x " + bounds.Y + " x " + bounds.Z + " blocks"
                : Number(bounds.X * _grid.GridSize) + " x " + Number(bounds.Y * _grid.GridSize) + " x " +
                  Format(bounds.Z * _grid.GridSize));
            if (_nodes.Count == 2)
            {
                // In the grid's own axes: forward is -Z, yaw turns toward +X.
                Vector3I d = last - first;
                double yaw = Math.Atan2(d.X, -d.Z) * 180 / Math.PI;
                double pitch = Math.Atan2(d.Y, Math.Sqrt(d.X * d.X + d.Z * d.Z)) * 180 / Math.PI;
                text.Append("\nYaw ").Append(Angle(yaw)).Append(", pitch ").Append(Angle(pitch)).Append(" degrees");
            }
            return text.ToString();
        }

        void WriteLine(StringBuilder text, Vector3I a, Vector3I b)
        {
            Vector3I d = Vector3I.Abs(b - a);
            if (_settings.Units == RulerUnits.Blocks)
                text.Append(Blocks(Count(a, b))).Append(" (").Append(d.X + 1).Append(" x ").Append(d.Y + 1)
                    .Append(" x ").Append(d.Z + 1).Append(')');
            else
                text.Append(Format(Metres(a, b)));
        }

        void WriteCircle(StringBuilder text, Vector3I centre, Vector3I edge)
        {
            if (_settings.Units == RulerUnits.Blocks)
            {
                int radius = RadiusBlocks(centre, edge);
                text.Append("radius ").Append(Blocks(radius)).Append(", ").Append(Blocks(2 * radius + 1))
                    .Append(" across");
                return;
            }
            double metres = Metres(centre, edge);
            text.Append("radius ").Append(Format(metres)).Append(", ").Append(Format(2 * metres)).Append(" across, ")
                .Append(Format(2 * Math.PI * metres)).Append(" around");
        }

        double Metres(Vector3I a, Vector3I b)
        {
            return ((Vector3D)(b - a)).Length() * _grid.GridSize;
        }

        // The blocks from the centre's out to the edge's, the centre's not counted.
        static int RadiusBlocks(Vector3I centre, Vector3I edge)
        {
            return (int)Math.Round(((Vector3D)(edge - centre)).Length());
        }

        static string Blocks(int count)
        {
            return count + (count == 1 ? " block" : " blocks");
        }

        static string Number(double value)
        {
            return value.ToString("0.00", CultureInfo.InvariantCulture);
        }

        static string Format(double metres)
        {
            return Number(metres) + " m";
        }

        static string Angle(double degrees)
        {
            return degrees.ToString("0.0", CultureInfo.InvariantCulture);
        }

        string Label(Vector3I a, Vector3I b)
        {
            bool blocks = _settings.Units == RulerUnits.Blocks;
            if (_settings.Mode == RulerMode.Circle)
                return "r " + (blocks ? RadiusBlocks(a, b).ToString() : Format(Metres(a, b)));
            return blocks ? Count(a, b).ToString() : Format(Metres(a, b));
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
            int picked = Picked;
            for (int i = 0; i < _nodes.Count; i++)
                SelectionContext.DrawRegion(_grid, _nodes[i], _nodes[i], LineColor,
                    i == picked ? PICKED_ALPHA : NODE_ALPHA, 0.05, true, null, MyBillboard.BlendTypeEnum.PostPP);
            for (int i = 1; i < _nodes.Count; i++)
                DrawMeasure(_nodes[i - 1], _nodes[i], 1f);
            Vector3I cell;
            if (!_gizmo.HasMouse && TryAimedCell(aim, out cell))
            {
                SelectionContext.DrawRegion(_grid, cell, cell, Color.White, HOVER_ALPHA, 0.02);
                if (_nodes.Count > 0 && _nodes[_nodes.Count - 1] != cell)
                    DrawMeasure(_nodes[_nodes.Count - 1], cell, 0.5f);
            }
            _gizmo.Draw();
        }

        void DrawMeasure(Vector3I from, Vector3I to, float alpha)
        {
            var camera = MyAPIGateway.Session?.Camera;
            if (camera == null)
                return;
            Vector3D eye = camera.Position;
            Vector3D forward = camera.WorldMatrix.Forward;
            Vector3D a = _grid.GridIntegerToWorld(from);
            Vector3D b = _grid.GridIntegerToWorld(to);
            Vector4 color = (LineColor * alpha).ToVector4();
            if (_settings.Mode == RulerMode.Circle)
                DrawCircle(from, to, eye, forward, color);
            if (!DrawLine(a, b, eye, forward, color))
                return;
            WorldText.Draw(Label(from, to), Near(eye, (a + b) / 2), TEXT_HEIGHT * DRAW_DISTANCE, Color.White * alpha,
                new Color(20, 20, 20) * (0.8f * alpha));
        }

        // About the centre, in the grid plane through it that the edge is closest to lying in; the radius is the
        // whole distance, so the edge is on the circle whenever it is in that plane.
        void DrawCircle(Vector3I centre, Vector3I edge, Vector3D eye, Vector3D forward, Vector4 color)
        {
            Vector3I d = edge - centre;
            if (d == Vector3I.Zero)
                return;
            Vector3I abs = Vector3I.Abs(d);
            int normal = abs.Y <= abs.X && abs.Y <= abs.Z ? 1 : abs.Z <= abs.X ? 2 : 0;
            Vector3D local = d;
            local.SetDim(normal, 0);
            if (local.LengthSquared() == 0)
                local.SetDim((normal + 1) % 3, 1);
            Vector3D axis = Vector3D.Zero;
            axis.SetDim(normal, 1);
            MatrixD world = _grid.WorldMatrix;
            Vector3D u = Vector3D.Normalize(Vector3D.TransformNormal(local, world));
            Vector3D v = Vector3D.Normalize(Vector3D.Cross(Vector3D.TransformNormal(axis, world), u));
            double radius = ((Vector3D)d).Length() * _grid.GridSize;
            Vector3D middle = _grid.GridIntegerToWorld(centre);
            Vector3D previous = middle + u * radius;
            for (int i = 1; i <= CIRCLE_SEGMENTS; i++)
            {
                double angle = 2 * Math.PI * i / CIRCLE_SEGMENTS;
                Vector3D point = middle + (u * Math.Cos(angle) + v * Math.Sin(angle)) * radius;
                DrawLine(previous, point, eye, forward, color);
                previous = point;
            }
        }

        // Drawn over everything, as the gizmo: each end is brought along its ray from the camera to a fixed distance,
        // which keeps the line where it is on screen. Nothing is drawn when an end is behind the camera.
        static bool DrawLine(Vector3D a, Vector3D b, Vector3D eye, Vector3D forward, Vector4 color)
        {
            if (Vector3D.Dot(a - eye, forward) <= 0 || Vector3D.Dot(b - eye, forward) <= 0)
                return false;
            Vector3D nearA = Near(eye, a), nearB = Near(eye, b);
            Vector3 direction = nearB - nearA;
            float length = direction.Normalize();
            MyTransparentGeometry.AddLineBillboard(LineMaterial, color, nearA, direction, length,
                LINE_WIDTH * DRAW_DISTANCE, MyBillboard.BlendTypeEnum.PostPP);
            return true;
        }

        static Vector3D Near(Vector3D eye, Vector3D point)
        {
            Vector3D ray = point - eye;
            return eye + ray * (DRAW_DISTANCE / ray.Length());
        }

        public bool Confirm()
        {
            return false;
        }

        public void Cancel()
        {
            _nodes.Clear();
            _gizmo.Reset();
            Changed();
        }

        bool IGizmoTarget.HasNodes => _nodes.Count > 0;

        int IGizmoTarget.NodeCount => _nodes.Count;

        int IGizmoTarget.DefaultNode => Math.Max(_nodes.Count - 1, 0);

        Vector3D IGizmoTarget.NodeLocal(int node)
        {
            return (Vector3D)_nodes[node] * _grid.GridSize;
        }

        void IGizmoTarget.BeginDrag()
        {
            _dragStart = _nodes[Picked];
        }

        bool IGizmoTarget.Resizes(int node) => false;

        void IGizmoTarget.Drag(int node, Vector3I offset, GizmoModifiers modifiers, Vector3I facing)
        {
            MoveNode(node, _dragStart + offset);
        }

        bool IGizmoTarget.CanRotate => false;

        void IGizmoTarget.Rotate(GridRotation turn)
        {
        }
    }
}
