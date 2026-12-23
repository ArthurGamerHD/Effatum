using System;
using System.Collections.Generic;
using VRage.Game;
using VRageMath;

namespace BuildersToolkit.Common.Editing
{
    /// <summary>The shapes the editor's Shape tool builds: solids, then flat shapes one cell thick.</summary>
    public enum ShapeKind
    {
        Sphere,
        Cuboid,
        Octahedron,
        Cylinder,
        Supersphere,
        Supercylinder,
        Capsule,
        Tube,
        Cone,
        Pyramid,
        Torus,
        Dodecahedron,
        Icosahedron,
        Disk,
        Plane,
        RegularPolygon,
        Superellipse,
        Spiral
    }

    /// <summary>
    /// A shape standing on a grid face, filling a box of <see cref="Size"/> cells in its own frame: X and Z across the
    /// face, Y out along <see cref="Face"/>. Its base is on the cell <see cref="Anchor"/>, centred there across the
    /// face. Flat shapes are one cell thick whatever Size.Y says.
    /// </summary>
    public struct ShapeSpec
    {
        public ShapeKind Kind;
        public Vector3I Anchor;

        /// <summary>The way the shape grows, a signed unit axis.</summary>
        public Vector3I Face;

        public Vector3I Size;
        public bool Hollow;

        /// <summary>A hollow shape's wall, in cells.</summary>
        public int Thickness;

        /// <summary>The shape's own numbers, where it has them (<see cref="ShapeCells.Parameters"/>).</summary>
        public float Parameter;

        public float Parameter2;

        /// <summary>A torus's ring is as thick up as across unless set apart (Separate HV).</summary>
        public bool SeparateHv;

        /// <summary>Edge cells take the armor piece that fits the shape best (<see cref="ShapeCells.GetBlocks"/>).</summary>
        public bool Smooth;


        /// <summary>
        /// The box the shape fills: flat shapes one cell thick, a torus as tall as its ring is thick.
        /// </summary>
        public Vector3I Box
        {
            get
            {
                if (ShapeCells.IsFlat(Kind))
                    return new Vector3I(Size.X, 1, Size.Z);
                if (Kind == ShapeKind.Torus)
                    return new Vector3I(Size.X, ShapeCells.RingHeight(this), Size.Z);
                return Size;
            }
        }
    }

    /// <summary>
    /// The cells of a <see cref="ShapeSpec"/>, worked out the same on the client (preview) and the server (the job):
    /// the job carries the spec only.
    /// </summary>
    public static class ShapeCells
    {
        public const int MAX_EXTENT = 128;

        // A spiral's line, in cells from its middle: half a diagonal, the thinnest whose blocks join face to face.
        const double SPIRAL_HALF_WIDTH = 0.71;

        static readonly double Phi = (1.0 + Math.Sqrt(5.0)) / 2.0;
        static readonly Vector3D[] DodecahedronNormals;
        static readonly double DodecahedronReach;
        static readonly Vector3D[] IcosahedronNormals;
        static readonly double IcosahedronReach;

        // Each solid is the points within reach of its face planes, scaled so its widest vertex is at 1: the faces of
        // one are the vertices of the other.
        static ShapeCells()
        {
            var cube = new List<Vector3D>();
            for (int i = 0; i < 8; i++)
                cube.Add(new Vector3D((i & 1) == 0 ? 1 : -1, (i & 2) == 0 ? 1 : -1, (i & 4) == 0 ? 1 : -1));
            List<Vector3D> golden = Cyclic(1.0 / Phi, Phi);
            List<Vector3D> icosahedron = Cyclic(1.0, Phi);
            var dodecahedron = new List<Vector3D>(cube);
            dodecahedron.AddRange(golden);

            DodecahedronNormals = Normalized(icosahedron);
            DodecahedronReach = Reach(DodecahedronNormals[0], dodecahedron) / Phi;
            IcosahedronNormals = Normalized(dodecahedron);
            IcosahedronReach = Reach(IcosahedronNormals[0], icosahedron) / Phi;
        }

        // (0, +-a, +-b) and its cyclic turns.
        static List<Vector3D> Cyclic(double a, double b)
        {
            var points = new List<Vector3D>();
            for (int i = 0; i < 4; i++)
            {
                double sa = (i & 1) == 0 ? a : -a, sb = (i & 2) == 0 ? b : -b;
                points.Add(new Vector3D(0, sa, sb));
                points.Add(new Vector3D(sa, sb, 0));
                points.Add(new Vector3D(sb, 0, sa));
            }
            return points;
        }

        static Vector3D[] Normalized(List<Vector3D> points)
        {
            var normals = new Vector3D[points.Count];
            for (int i = 0; i < points.Count; i++)
                normals[i] = Vector3D.Normalize(points[i]);
            return normals;
        }

        static double Reach(Vector3D normal, List<Vector3D> vertices)
        {
            double reach = double.MinValue;
            foreach (Vector3D vertex in vertices)
                reach = Math.Max(reach, Vector3D.Dot(normal, vertex));
            return reach;
        }

        public static bool IsFlat(ShapeKind kind)
        {
            return kind >= ShapeKind.Disk;
        }

        /// <summary>Whether Hollow means anything for the shape: a tube and a spiral are only walls or lines already.</summary>
        public static bool CanHollow(ShapeKind kind)
        {
            return kind != ShapeKind.Tube && kind != ShapeKind.Spiral;
        }

        /// <summary>
        /// The shape's own numbers, first and second (the second only where it has two): none for most shapes.
        /// </summary>
        public static ShapeParameter[] Parameters(ShapeKind kind)
        {
            switch (kind)
            {
                case ShapeKind.Supersphere:
                case ShapeKind.Supercylinder:
                case ShapeKind.Superellipse:
                    return Exponent;
                case ShapeKind.Capsule:
                    return CapHeight;
                case ShapeKind.Tube:
                    return TubeThickness;
                case ShapeKind.Cone:
                    return ConeRounding;
                case ShapeKind.Torus:
                    return TorusRing;
                case ShapeKind.RegularPolygon:
                    return PolygonSides;
                case ShapeKind.Spiral:
                    return SpiralLoops;
                default:
                    return NoParameters;
            }
        }

        static readonly ShapeParameter[] NoParameters = new ShapeParameter[0];
        static readonly ShapeParameter[] Exponent = { new ShapeParameter("Exponent", 0.1f, 16f, 2f, false) };
        static readonly ShapeParameter[] CapHeight = { new ShapeParameter("Cap Height", 0f, 4f, 1f, false) };
        static readonly ShapeParameter[] TubeThickness =
            { new ShapeParameter("Thickness", 1f, MAX_EXTENT, 1f, false) };
        static readonly ShapeParameter[] ConeRounding = { new ShapeParameter("Rounding", 0f, 1f, 0f, false) };
        static readonly ShapeParameter[] TorusRing =
        {
            new ShapeParameter("Ring", 1f, MAX_EXTENT, 7f, false),
            new ShapeParameter("Outer", 1f, MAX_EXTENT, 7f, false)
        };
        static readonly ShapeParameter[] PolygonSides = { new ShapeParameter("Sides", 3f, 64f, 3f, true) };
        static readonly ShapeParameter[] SpiralLoops = { new ShapeParameter("Loops", 0.5f, 64f, 5f, false) };

        /// <summary>
        /// A torus's height, in cells: its ring's thickness up (Outer, when set apart), or across (Ring).
        /// </summary>
        public static int RingHeight(ShapeSpec spec)
        {
            float up = spec.SeparateHv ? spec.Parameter2 : spec.Parameter;
            return Math.Max(1, Math.Min(MAX_EXTENT, (int)Math.Round(up)));
        }

        public static bool IsValid(ShapeSpec spec)
        {
            if (!Enum.IsDefined(typeof(ShapeKind), spec.Kind) ||
                Math.Abs(spec.Face.X) + Math.Abs(spec.Face.Y) + Math.Abs(spec.Face.Z) != 1 ||
                !InRange(spec.Size.X) || !InRange(spec.Size.Y) || !InRange(spec.Size.Z) ||
                spec.Hollow && (spec.Thickness < 1 || spec.Thickness > MAX_EXTENT))
                return false;
            ShapeParameter[] parameters = Parameters(spec.Kind);
            return (parameters.Length < 1 || parameters[0].Accepts(spec.Parameter)) &&
                   (parameters.Length < 2 || parameters[1].Accepts(spec.Parameter2));
        }

        static bool InRange(int extent)
        {
            return extent >= 1 && extent <= MAX_EXTENT;
        }

        /// <summary>The shape in its own frame, indexed [x, y, z] over <see cref="ShapeSpec.Box"/>. Null for an invalid spec.</summary>
        public static bool[,,] Mask(ShapeSpec spec)
        {
            if (!IsValid(spec))
                return null;
            Vector3I box = spec.Box;
            var mask = new bool[box.X, box.Y, box.Z];
            // Half sizes in cells, and the cell centres from -1 to 1 across the box.
            double hx = box.X * 0.5, hy = box.Y * 0.5, hz = box.Z * 0.5;
            for (int x = 0; x < box.X; x++)
            for (int y = 0; y < box.Y; y++)
            for (int z = 0; z < box.Z; z++)
            {
                double a = (x + 0.5 - hx) / hx;
                double c = (y + 0.5 - hy) / hy;
                double b = (z + 0.5 - hz) / hz;
                // The shrinking shapes give their top layer a cell too.
                double taper = (double)(box.Y - y) / box.Y;
                mask[x, y, z] = Inside(spec, a, b, c, taper, hx, hy, hz);
            }

            if (spec.Hollow && CanHollow(spec.Kind))
                Hollow(mask, spec.Thickness, IsFlat(spec.Kind));
            return mask;
        }

        // a and b run across the face, c along it, each -1 to 1 over the box.
        static bool Inside(ShapeSpec spec, double a, double b, double c, double taper, double hx, double hy, double hz)
        {
            switch (spec.Kind)
            {
                case ShapeKind.Sphere:
                    return a * a + b * b + c * c <= 1.0;
                case ShapeKind.Octahedron:
                    return Math.Abs(a) + Math.Abs(b) + Math.Abs(c) <= 1.0;
                case ShapeKind.Supersphere:
                    return Super(a, spec.Parameter) + Super(b, spec.Parameter) + Super(c, spec.Parameter) <= 1.0;
                case ShapeKind.Supercylinder:
                    return Super(a, spec.Parameter) + Super(b, spec.Parameter) <= 1.0;
                case ShapeKind.Capsule:
                {
                    // A cylinder with a dome on each end, each Cap Height times the radius tall (as far as the box
                    // allows); in cells along the axis, across stretched to a circle.
                    double cap = Math.Min(hy, spec.Parameter * Math.Min(hx, hz));
                    double fromBody = Math.Abs(c) * hy - (hy - cap);
                    double across = a * a + b * b;
                    if (fromBody <= 0.0)
                        return across <= 1.0;
                    double t = cap > 0.0 ? fromBody / cap : 1.0;
                    return across + t * t <= 1.0;
                }
                case ShapeKind.Cylinder:
                case ShapeKind.Disk:
                    return a * a + b * b <= 1.0;
                case ShapeKind.Tube:
                {
                    if (a * a + b * b > 1.0)
                        return false;
                    // The hole, the wall's cells in from the outside each way across.
                    double ix = 1.0 - spec.Parameter / hx, iz = 1.0 - spec.Parameter / hz;
                    if (ix <= 0.0 || iz <= 0.0)
                        return true;
                    return (a / ix) * (a / ix) + (b / iz) * (b / iz) > 1.0;
                }
                case ShapeKind.Cone:
                {
                    // Rounding bends the straight side out towards a dome: 0 a cone, 1 a half ellipsoid.
                    double up = 1.0 - taper;
                    double rounding = spec.Parameter;
                    double radius = (1.0 - rounding) * taper + rounding * Math.Sqrt(Math.Max(0.0, 1.0 - up * up));
                    return Math.Sqrt(a * a + b * b) <= Math.Max(radius, taper);
                }
                case ShapeKind.Pyramid:
                    return Math.Max(Math.Abs(a), Math.Abs(b)) <= taper;
                case ShapeKind.Torus:
                {
                    // Around the face's axis, its outside the box's width: the ring is Ring thick across and as thick
                    // up (or Outer, set apart), which is the box's height. In cells, across stretched to a circle.
                    double ringAcross = Math.Min(spec.Parameter, hx * 2.0) * 0.5;
                    double ringUp = hy;
                    double middle = hx - ringAcross;
                    double across = (Math.Sqrt(a * a + b * b) * hx - middle) / ringAcross;
                    double along = c * hy / ringUp;
                    return across * across + along * along <= 1.0;
                }
                case ShapeKind.Dodecahedron:
                    return InPolyhedron(DodecahedronNormals, DodecahedronReach, a, c, b);
                case ShapeKind.Icosahedron:
                    return InPolyhedron(IcosahedronNormals, IcosahedronReach, a, c, b);
                case ShapeKind.RegularPolygon:
                    return InPolygon(a, b, spec.Parameter);
                case ShapeKind.Superellipse:
                    return Super(a, spec.Parameter) + Super(b, spec.Parameter) <= 1.0;
                case ShapeKind.Spiral:
                    return OnSpiral(a, b, spec.Parameter, Math.Min(hx, hz));
                default:
                    return true;
            }
        }

        static double Super(double v, double exponent)
        {
            return Math.Pow(Math.Abs(v), exponent);
        }

        static bool InPolyhedron(Vector3D[] normals, double reach, double x, double y, double z)
        {
            var point = new Vector3D(x, y, z);
            foreach (Vector3D normal in normals)
                if (Vector3D.Dot(normal, point) > reach)
                    return false;
            return true;
        }

        // A corner points along +b; each side is as far from the middle as the corners allow.
        static bool InPolygon(double a, double b, double count)
        {
            int sides = Math.Max(3, (int)Math.Round(count));
            double apothem = Math.Cos(Math.PI / sides);
            for (int i = 0; i < sides; i++)
            {
                double angle = Math.PI / 2 + Math.PI / sides + 2 * Math.PI * i / sides;
                if (a * Math.Cos(angle) + b * Math.Sin(angle) > apothem)
                    return false;
            }
            return true;
        }

        // Archimedes' spiral from the middle out to the edge in `turns` loops: its radius grows evenly with the angle.
        // A cell is on it when it is near the loop passing its own radius.
        static bool OnSpiral(double a, double b, double turns, double halfCells)
        {
            double radius = Math.Sqrt(a * a + b * b);
            if (radius > 1.0)
                return false;
            double angle = Math.Atan2(b, a);
            if (angle < 0)
                angle += 2 * Math.PI;
            double perTurn = 1.0 / turns;
            double turn = Math.Round((radius - angle / (2 * Math.PI) * perTurn) / perTurn);
            if (turn < 0)
                turn = 0;
            double nearest = (angle / (2 * Math.PI) + turn) * perTurn;
            if (nearest > 1.0)
                nearest -= perTurn;
            return Math.Abs(radius - nearest) * halfCells <= SPIRAL_HALF_WIDTH;
        }

        // Keeps the cells at most `thickness` steps (face to face) from the outside: off the mask counts as outside. A
        // flat shape's wall runs round its edge only, its two faces not counting as outside.
        static void Hollow(bool[,,] mask, int thickness, bool flat)
        {
            int dx = mask.GetLength(0), dy = mask.GetLength(1), dz = mask.GetLength(2);
            var depth = new int[dx, dy, dz];
            var queue = new Queue<Vector3I>();
            for (int x = 0; x < dx; x++)
            for (int y = 0; y < dy; y++)
            for (int z = 0; z < dz; z++)
            {
                if (!mask[x, y, z])
                    continue;
                bool edge = x == 0 || z == 0 || x == dx - 1 || z == dz - 1 ||
                            !mask[x - 1, y, z] || !mask[x + 1, y, z] || !mask[x, y, z - 1] || !mask[x, y, z + 1];
                if (!flat)
                    edge = edge || y == 0 || y == dy - 1 || !mask[x, y - 1, z] || !mask[x, y + 1, z];
                if (edge)
                {
                    depth[x, y, z] = 1;
                    queue.Enqueue(new Vector3I(x, y, z));
                }
            }

            while (queue.Count > 0)
            {
                Vector3I cell = queue.Dequeue();
                int next = depth[cell.X, cell.Y, cell.Z] + 1;
                if (next > thickness)
                    continue;
                foreach (Vector3I step in Base6Directions.IntDirections)
                {
                    if (flat && step.Y != 0)
                        continue;
                    Vector3I n = cell + step;
                    if (n.X < 0 || n.Y < 0 || n.Z < 0 || n.X >= dx || n.Y >= dy || n.Z >= dz ||
                        !mask[n.X, n.Y, n.Z] || depth[n.X, n.Y, n.Z] != 0)
                        continue;
                    depth[n.X, n.Y, n.Z] = next;
                    queue.Enqueue(n);
                }
            }

            for (int x = 0; x < dx; x++)
            for (int y = 0; y < dy; y++)
            for (int z = 0; z < dz; z++)
                mask[x, y, z] = depth[x, y, z] != 0;
        }

        /// <summary>A cell of the shape's frame (as in <see cref="Mask"/>) on the grid.</summary>
        public static Vector3I ToGrid(ShapeSpec spec, Vector3I local)
        {
            Vector3I u, v;
            Across(spec.Face, out u, out v);
            Vector3I box = spec.Box;
            return spec.Anchor + spec.Face * local.Y + u * (local.X - (box.X - 1) / 2) + v * (local.Z - (box.Z - 1) / 2);
        }

        public static void GetCells(ShapeSpec spec, List<Vector3I> cells)
        {
            cells.Clear();
            bool[,,] mask = Mask(spec);
            if (mask == null)
                return;
            for (int y = 0; y < mask.GetLength(1); y++)
            for (int z = 0; z < mask.GetLength(2); z++)
            for (int x = 0; x < mask.GetLength(0); x++)
                if (mask[x, y, z])
                    cells.Add(ToGrid(spec, new Vector3I(x, y, z)));
        }

        /// <summary>
        /// Whether some sizes of the shape are made exactly by armor pieces (<see cref="ExactSize"/>): an octahedron,
        /// a pyramid, and a four-sided polygon (a diamond).
        /// </summary>
        public static bool HasExactProportions(ShapeKind kind, float parameter)
        {
            return kind == ShapeKind.Octahedron || kind == ShapeKind.Pyramid ||
                   kind == ShapeKind.RegularPolygon && Math.Round(parameter) == 4;
        }

        /// <summary>
        /// The nearest size the armor pieces make exactly, led by the way <paramref name="driver"/> (0 to 2, X Y Z),
        /// which moves on from <paramref name="previous"/> the way it was changed; a step of one keeps the shape's
        /// proportions. An octahedron's sides are even, each
        /// the shortest or twice it; a pyramid's base is square and twice its height; a diamond's sides are even, alike
        /// or one twice the other. Other shapes keep their size.
        /// </summary>
        /// <summary>
        /// For a size dragged by hand from <paramref name="start"/> to <paramref name="size"/>: the exact size
        /// (<see cref="ExactSize"/>) nearest along the way dragged furthest, then nearest the others, which scale with
        /// it unless dragged too. A tie along the way dragged keeps <paramref name="current"/>, so the size changes only
        /// once past halfway to the next.
        /// </summary>
        public static Vector3I NearestExactSize(ShapeKind kind, float parameter, Vector3I size, Vector3I start,
            Vector3I current)
        {
            if (!HasExactProportions(kind, parameter))
                return size;
            int driver = 0;
            for (int axis = 1; axis < 3; axis++)
                if (Math.Abs(Get(size, axis) - Get(start, axis)) > Math.Abs(Get(size, driver) - Get(start, driver)))
                    driver = axis;
            if (Get(size, driver) == Get(start, driver))
                return start;
            double scale = (double)Get(size, driver) / Get(start, driver);
            var wanted = new Vector3D();
            for (int axis = 0; axis < 3; axis++)
                wanted.SetDim(axis, Get(size, axis) != Get(start, axis) ? Get(size, axis) : Get(start, axis) * scale);
            Vector3I best = current;
            long bestCost = long.MaxValue;
            bool solid = kind == ShapeKind.Octahedron;
            for (int unit = 1; unit <= MAX_EXTENT; unit++)
            for (int twice = 0; twice < 8; twice++)
            {
                Vector3I candidate;
                if (kind == ShapeKind.Pyramid)
                {
                    if (twice != 0)
                        break;
                    candidate = new Vector3I(unit * 2, unit, unit * 2);
                }
                else
                {
                    if (unit % 2 != 0 || !solid && (twice & 2) != 0 || twice == (solid ? 7 : 5))
                        continue;
                    candidate = new Vector3I((twice & 1) != 0 ? unit * 2 : unit,
                        solid ? ((twice & 2) != 0 ? unit * 2 : unit) : size.Y, (twice & 4) != 0 ? unit * 2 : unit);
                }
                if (candidate.X > MAX_EXTENT || candidate.Y > MAX_EXTENT || candidate.Z > MAX_EXTENT)
                    continue;
                int along = Math.Abs(Get(candidate, driver) - Get(size, driver));
                double others = 0;
                for (int axis = 0; axis < 3; axis++)
                    if (axis != driver)
                        others += Math.Abs(Get(candidate, axis) - wanted.GetDim(axis));
                long cost = along * 2000000L + (candidate == current ? 0 : 1000000L) + (long)(others * 1000);
                if (cost < bestCost)
                {
                    bestCost = cost;
                    best = candidate;
                }
            }
            return best;
        }

        public static Vector3I ExactSize(ShapeKind kind, float parameter, Vector3I size, int driver, int previous)
        {
            if (!HasExactProportions(kind, parameter))
                return size;
            if (kind == ShapeKind.Pyramid)
            {
                int height;
                if (driver == 1)
                    height = size.Y;
                else
                {
                    int across = driver == 2 ? size.Z : size.X;
                    height = across > previous ? (across + 1) / 2 : across / 2;
                }
                height = Math.Max(1, Math.Min(MAX_EXTENT / 2, height));
                return new Vector3I(height * 2, height, height * 2);
            }

            bool solid = kind == ShapeKind.Octahedron;
            Vector3I best = size;
            long bestCost = long.MaxValue;
            for (int unit = 2; unit <= MAX_EXTENT; unit += 2)
            for (int twice = 0; twice < 8; twice++)
            {
                if (!solid && (twice & 2) != 0)
                    continue;
                var candidate = new Vector3I((twice & 1) != 0 ? unit * 2 : unit,
                    solid ? ((twice & 2) != 0 ? unit * 2 : unit) : size.Y, (twice & 4) != 0 ? unit * 2 : unit);
                if (twice == (solid ? 7 : 5) || candidate.X > MAX_EXTENT || candidate.Y > MAX_EXTENT ||
                    candidate.Z > MAX_EXTENT)
                    continue;
                long cost = 0;
                int step = Get(size, driver) - previous;
                for (int axis = 0; axis < 3; axis++)
                {
                    if (!solid && axis == 1)
                        continue;
                    int want = Get(size, axis), have = Get(candidate, axis);
                    // A step of one keeps the shape's proportions, as far as they were exact.
                    if (axis != driver && Math.Abs(step) == 1 &&
                        (long)Get(candidate, driver) * want != (long)previous * have)
                        cost += 500000;
                    if (axis != driver)
                        cost += Math.Abs(have - want);
                    else if (want > previous && have <= previous || want < previous && have >= previous)
                        cost += 1000000;
                    else
                        cost += 1000L * Math.Abs(have - want);
                }
                if (cost < bestCost)
                {
                    bestCost = cost;
                    best = candidate;
                }
            }
            return best;
        }

        static int Get(Vector3I v, int axis)
        {
            return axis == 0 ? v.X : axis == 1 ? v.Y : v.Z;
        }

        /// <summary>Whether smoothing means anything for the shape: a spiral is only a line one block wide.</summary>
        public static bool CanSmooth(ShapeKind kind)
        {
            return kind != ShapeKind.Spiral;
        }

        /// <summary>
        /// The shape's blocks, its edges smoothed with the <paramref name="pieces"/> so that every two neighbours meet
        /// face to face with the same shape. Without a full block among them, or unsmoothed, a full block in each cell.
        /// Once <paramref name="cancel"/> is cancelled the work stops soon, the blocks left incomplete.
        /// </summary>
        public static void GetBlocks(ShapeSpec spec, IList<ArmorPiece> pieces, List<ShapeBlock> blocks,
            ShapeCancel cancel = null, SmoothRules rules = null, ShapeExtras extras = ShapeExtras.None)
        {
            blocks.Clear();
            ArmorPiece full = null;
            if (pieces != null)
                foreach (ArmorPiece piece in pieces)
                    if (piece.Topology == MyCubeTopology.Box)
                    {
                        full = piece;
                        break;
                    }
            if (full == null || !spec.Smooth || !CanSmooth(spec.Kind) || !IsValid(spec))
            {
                var cells = new List<Vector3I>();
                GetCells(spec, cells);
                foreach (Vector3I cell in cells)
                    blocks.Add(new ShapeBlock(cell, MyCubeTopology.Box, Upright));
                return;
            }
            if (Thin(spec, extras, pieces, blocks))
                return;
            if (rules == null)
                rules = SmoothRules.For(spec);
            pieces = rules.Usable(pieces, spec.Face);
            bool hollow = spec.Hollow && CanHollow(spec.Kind);
            ShapeSpec solid = spec;
            if (spec.Kind == ShapeKind.Tube)
                solid.Kind = ShapeKind.Cylinder;
            int[] chosen = new Smoother(solid, pieces, cancel, rules, 0, false).Solve();
            if (chosen == null)
                return;
            // A hollow is its shape less a smaller one, each smoothed alone: the inner surface is the outer one of the
            // hole, and as that shrinks toward its middle the wall grows into it.
            if (hollow || spec.Kind == ShapeKind.Tube)
            {
                double wall = hollow ? spec.Thickness : spec.Parameter;
                bool through = spec.Kind == ShapeKind.Tube || IsFlat(spec.Kind);
                int[] hole = Hole(solid, pieces, cancel, rules, wall, through);
                if (hole == null)
                    return;
                KeepShell(chosen, hole, spec.Box, through);
                Carve(chosen, hole, pieces);
            }
            Vector3I box = spec.Box;
            for (int y = 0; y < box.Y; y++)
            for (int z = 0; z < box.Z; z++)
            for (int x = 0; x < box.X; x++)
            {
                int piece = chosen[x + box.X * (y + box.Y * z)];
                if (piece >= 0)
                    blocks.Add(new ShapeBlock(ToGrid(spec, new Vector3I(x, y, z)), pieces[piece].Topology,
                        pieces[piece].Orientation));
            }
        }

        // A round shape too thin for armor to round: one cell across, a column a cell; two, a round slope a cell, each
        // turned as the straight slope closest to its quarter of the circle. False to smooth it as any other.
        static bool Thin(ShapeSpec spec, ShapeExtras extras, IList<ArmorPiece> pieces, List<ShapeBlock> blocks)
        {
            if (spec.Kind != ShapeKind.Cylinder && spec.Kind != ShapeKind.Disk && spec.Kind != ShapeKind.Supercylinder &&
                spec.Kind != ShapeKind.Superellipse || spec.Parameter < 1f && spec.Kind != ShapeKind.Cylinder &&
                spec.Kind != ShapeKind.Disk)
                return false;
            Vector3I box = spec.Box;
            if (box.X != box.Z)
                return false;
            Vector3I u, v;
            Across(spec.Face, out u, out v);
            if (box.X == 1 && (extras & ShapeExtras.Columns) != 0)
            {
                var upright = new MyBlockOrientation(Base6Directions.GetDirection(u), Base6Directions.GetDirection(spec.Face));
                for (int y = 0; y < box.Y; y++)
                    blocks.Add(new ShapeBlock(ToGrid(spec, new Vector3I(0, y, 0)), MyCubeTopology.Box, upright, true));
                return true;
            }
            if (box.X != 2 || (extras & ShapeExtras.RoundSlopes) == 0)
                return false;
            int axis = spec.Face.X != 0 ? 0 : spec.Face.Y != 0 ? 1 : 2;
            for (int z = 0; z < 2; z++)
            for (int x = 0; x < 2; x++)
            {
                int best = -1, bestMisfit = int.MaxValue;
                for (int p = 0; p < pieces.Count; p++)
                {
                    if (pieces[p].Topology != MyCubeTopology.Slope || !SmoothRules.SameAlong(pieces[p].Fine, axis))
                        continue;
                    int misfit = 0;
                    const int side = ArmorShapes.FINE;
                    for (int i = 0; i < side * side * side; i++)
                    {
                        var grid = new Vector3D((i % side + 0.5) / side - 0.5, (i / side % side + 0.5) / side - 0.5,
                            (i / (side * side) + 0.5) / side - 0.5);
                        bool inside = Contains(spec, x + Vector3D.Dot(grid, (Vector3D)u), 0,
                            z + Vector3D.Dot(grid, (Vector3D)v));
                        if (inside != ((pieces[p].Fine[i >> 6] >> (i & 63) & 1) != 0))
                            misfit++;
                    }
                    if (misfit < bestMisfit)
                    {
                        best = p;
                        bestMisfit = misfit;
                    }
                }
                if (best < 0)
                    return false;
                for (int y = 0; y < box.Y; y++)
                    blocks.Add(new ShapeBlock(ToGrid(spec, new Vector3I(x, y, z)), MyCubeTopology.RoundSlope,
                        pieces[best].Orientation));
            }
            return true;
        }

        // The hole's pieces in the shape's box, or null if stopped. A whole number of cells in, it is smoothed as a
        // shape of its own in its own box, so that it meets its box's sides as the shape does.
        static int[] Hole(ShapeSpec solid, IList<ArmorPiece> pieces, ShapeCancel cancel, SmoothRules rules, double wall,
            bool through)
        {
            Vector3I box = solid.Box;
            int cells = (int)wall;
            if (cells != wall)
                return new Smoother(solid, pieces, cancel, rules, wall, through).Solve();
            var inset = new Vector3I(cells, through ? 0 : cells, cells);
            ShapeSpec inner = solid;
            inner.Size = solid.Size - inset * 2;
            Vector3I innerBox = inner.Box;
            var hole = new int[box.X * box.Y * box.Z];
            for (int i = 0; i < hole.Length; i++)
                hole[i] = EMPTY;
            if (innerBox.X <= 0 || innerBox.Y <= 0 || innerBox.Z <= 0)
                return hole;
            int[] solved = new Smoother(inner, pieces, cancel, rules, 0, false, true).Solve();
            if (solved == null)
                return null;
            for (int z = 0; z < innerBox.Z; z++)
            for (int y = 0; y < innerBox.Y; y++)
            for (int x = 0; x < innerBox.X; x++)
                hole[x + inset.X + box.X * (y + inset.Y + box.Y * (z + inset.Z))] =
                    solved[x + innerBox.X * (y + innerBox.Y * z)];
            return hole;
        }

        // However thin the wall, the shape's outer layer stays whole: the hole is not taken out of a cell beside one
        // left empty (across the axis only, through: there the hole opens at both ends).
        static void KeepShell(int[] shape, int[] hole, Vector3I box, bool through)
        {
            var outer = new bool[shape.Length];
            for (int z = 0; z < box.Z; z++)
            for (int y = 0; y < box.Y; y++)
            for (int x = 0; x < box.X; x++)
            {
                int cell = x + box.X * (y + box.Y * z);
                if (shape[cell] < 0)
                    continue;
                for (int d = 0; d < 6 && !outer[cell]; d++)
                {
                    if (through && d / 2 == 1)
                        continue;
                    int step = d % 2 == 0 ? 1 : -1;
                    int nx = x + (d / 2 == 0 ? step : 0), ny = y + (d / 2 == 1 ? step : 0), nz = z + (d / 2 == 2 ? step : 0);
                    outer[cell] = nx < 0 || ny < 0 || nz < 0 || nx >= box.X || ny >= box.Y || nz >= box.Z ||
                                  shape[nx + box.X * (ny + box.Y * nz)] < 0;
                }
            }
            for (int cell = 0; cell < shape.Length; cell++)
                if (outer[cell])
                    hole[cell] = EMPTY;
        }

        // Takes the hole's pieces out of the shape's. What is left is the shape's points less the hole's, its surface
        // kept: where a piece has just those, it; else the piece within the shape's closest to what is left.
        static void Carve(int[] shape, int[] hole, IList<ArmorPiece> pieces)
        {
            var byPoints = new Dictionary<uint, int>();
            for (int p = 0; p < pieces.Count; p++)
                if (!byPoints.ContainsKey(pieces[p].Points))
                    byPoints[pieces[p].Points] = p;
            var left = new ulong[8];
            for (int cell = 0; cell < shape.Length; cell++)
            {
                if (shape[cell] < 0 || hole[cell] < 0)
                    continue;
                ArmorPiece outer = pieces[shape[cell]], inner = pieces[hole[cell]];
                uint points = outer.Points & (~inner.Points & ALL_POINTS | Surface(inner.Points));
                int exact;
                if (byPoints.TryGetValue(points, out exact))
                {
                    shape[cell] = exact;
                    continue;
                }
                bool any = false;
                for (int w = 0; w < 8; w++)
                {
                    left[w] = outer.Fine[w] & ~inner.Fine[w];
                    any |= left[w] != 0;
                }
                int best = EMPTY, bestOff = 0;
                for (int w = 0; w < 8; w++)
                    bestOff += BitCount(left[w]);
                for (int p = 0; any && p < pieces.Count; p++)
                {
                    ulong[] fine = pieces[p].Fine;
                    int off = 0;
                    bool within = true;
                    for (int w = 0; w < 8 && within; w++)
                    {
                        within = (fine[w] & ~outer.Fine[w]) == 0;
                        off += BitCount(fine[w] ^ left[w]);
                    }
                    if (within && off < bestOff)
                    {
                        best = p;
                        bestOff = off;
                    }
                }
                shape[cell] = best;
            }
        }

        const uint ALL_POINTS = (1u << 27) - 1;

        // The points of a piece beside one it lacks, along an axis: its surface inside the cell.
        static uint Surface(uint points)
        {
            uint surface = 0;
            for (int i = 0; i < 27; i++)
            {
                if ((points >> i & 1) == 0)
                    continue;
                int x = i % 3, y = i / 3 % 3, z = i / 9;
                if (x > 0 && (points >> (i - 1) & 1) == 0 || x < 2 && (points >> (i + 1) & 1) == 0 ||
                    y > 0 && (points >> (i - 3) & 1) == 0 || y < 2 && (points >> (i + 3) & 1) == 0 ||
                    z > 0 && (points >> (i - 9) & 1) == 0 || z < 2 && (points >> (i + 9) & 1) == 0)
                    surface |= 1u << i;
            }
            return surface;
        }

        static int BitCount(ulong value)
        {
            int count = 0;
            for (; value != 0; value &= value - 1)
                count++;
            return count;
        }

        static readonly MyBlockOrientation Upright =
            new MyBlockOrientation(Base6Directions.Direction.Forward, Base6Directions.Direction.Up);

        // How sure a point is of its side: how far the share of the half-cell cube about it that the shape takes is
        // from this (SmoothRules.SureCost).
        const double INSIDE_SHARE = 0.5;

        // Flips are tried at most this many rounds; a point turns only once.
        const int ROUNDS = 64;

        // Uneven cells one shared point from a piece are then mended, at most this many times over.
        const int REPAIR_PASSES = 3;

        // The most cells Repair looks at for one shape, so many per cell of its box. Thin walls leave cells no turn
        // evens, and trying them all took minutes; a count, not a time, so the server builds what the client previews.
        // A solid sphere of 24 measured 580 per cell, 40 430; a tube of 40 needed under 600 to leave none uneven.
        const long REPAIR_WORK_PER_CELL = 600;

        const int EMPTY = -1;
        const int UNEVEN = -2;

        // A cell's points, its own first (its middle and the middles of its faces, which at most one neighbour
        // shares), then the middles of its edges and its corners.
        static readonly int[] MendOrder =
        {
            13, 4, 10, 12, 14, 16, 22, 1, 3, 5, 7, 9, 11, 15, 17, 19, 21, 23, 25, 0, 2, 6, 8, 18, 20, 24, 26,
        };

        // Of a face's 9 points, indexed a + 3 b across it, whether they span any area.
        static readonly bool[] FaceHasArea = FaceAreas();

        static bool[] FaceAreas()
        {
            var areas = new bool[512];
            for (int mask = 0; mask < 512; mask++)
                for (int p = 0; p < 9 && !areas[mask]; p++)
                for (int q = p + 1; q < 9 && !areas[mask]; q++)
                for (int r = q + 1; r < 9 && !areas[mask]; r++)
                {
                    if ((mask >> p & 1) == 0 || (mask >> q & 1) == 0 || (mask >> r & 1) == 0)
                        continue;
                    int cross = (q % 3 - p % 3) * (r / 3 - p / 3) - (q / 3 - p / 3) * (r % 3 - p % 3);
                    areas[mask] = cross != 0;
                }
            return areas;
        }

        // The shape is laid out over a lattice of half-cell points first (the cells' corners, the middles of their
        // edges and faces, and their middles), and each cell takes the piece with just its 27 points. Every armor
        // shape has its corners on these points, and a face's shape follows from its 9 points alone, so neighbours,
        // which share theirs, never meet with differing faces. A cell whose points make no piece but span a face is
        // uneven: it stays empty, a notch in the surface. Points near the surface turn to even such cells out, then
        // while that brings the blocks closer to the shape.
        sealed class Smoother
        {
            readonly ShapeSpec _spec;
            readonly IList<ArmorPiece> _pieces;
            readonly Vector3I _box;
            // The shape smoothed is the spec's solid shrunk by this many cells, through: not along the axis.
            readonly double _shrink;
            readonly bool _through;
            // A hole: a cell left only whole faces of it is wall.
            readonly bool _hole;
            readonly Vector3I _u;
            readonly Vector3I _v;
            readonly bool _mirrored;
            // By a cell's 27 points in grid axes, bit x + 3 (y + 3 z): the piece with just those, EMPTY or UNEVEN.
            readonly Dictionary<uint, int> _byPoints = new Dictionary<uint, int>();
            // Pieces with the same points as another (a Square Sloped Corner Base and a Raised Sloped Corner): their
            // faces are the same, so either joins its neighbours; the one nearer the shape is built.
            readonly Dictionary<uint, List<int>> _alike = new Dictionary<uint, List<int>>();
            readonly int _lx, _ly, _lz;
            // Each cell's 27 points, by bit, as offsets into the lattice.
            readonly int[] _offsets = new int[27];
            // The same, in the shape's frame's order (x + 3 (y + 3 z)): moves are tried in it, so that the shape
            // comes out alike on every face.
            readonly int[] _frameOffsets = new int[27];
            bool[] _points;
            double[] _sure;
            // The samples' offsets from a cell's centre in the shape's frame, taken in grid order as the pieces' are.
            readonly Vector3D[] _fine;
            // Below this, from a cell's middle, a side is no way in particular: a full block, or a cell deep inside.
            const double MIN_SIDE = 0.02;
            // The most a piece's solid side may turn from the shape's: cos 45 degrees. Measured, every piece of solid
            // spheres, cones and cylinders lies within 37; only a few dozen on tubes and hollow walls lay between 45 and
            // 60.
            const double MIN_COS = 0.7071;
            Vector3D[] _solidSide;
            Vector3D[] _shapeSide;
            bool[] _hasShapeSide;
            // Each cell's samples of the shape, taken when first needed.
            ulong[][] _samples;
            readonly ShapeCancel _cancel;
            readonly SmoothRules _rules;
            // Each cell's piece as last worked out, or DIRTY since one of its points turned.
            int[] _cellPiece;
            const int DIRTY = int.MinValue;
            // Each point's orbit, and the points of each: it and its images in the shape's mirrors.
            int[] _orbitOf;
            int[][] _orbits;
            // Cells marked as listed, by the mark of the listing: one for CellsAround, one for a repair's cells.
            int[] _cellMark;
            int _mark;
            // Cells looked at by Repair so far: it stops at REPAIR_WORK, the same on the server and the client.
            long _repairWork;
            int[] _repairMark;
            int _repair;
            readonly List<int> _gainCells = new List<int>();

            public Smoother(ShapeSpec spec, IList<ArmorPiece> pieces, ShapeCancel cancel, SmoothRules rules,
                double shrink, bool through, bool hole = false)
            {
                _shrink = shrink;
                _through = through;
                _hole = hole || shrink > 0;
                _cancel = cancel;
                _rules = rules;
                _spec = spec;
                _pieces = pieces;
                _box = spec.Box;
                Vector3I u, v;
                Across(spec.Face, out u, out v);
                _u = u;
                // A face whose frame is a mirror image (Down's) is smoothed mirrored, in a turned frame: some pieces have
                // no mirror image among the pieces, and the shape must come out the same on every face.
                Vector3I face = spec.Face, normal;
                Vector3I.Cross(ref u, ref face, out normal);
                _mirrored = Dot(normal, v) < 0;
                _v = _mirrored ? -v : v;
                _lx = _box.X * 2 + 1;
                _ly = _box.Y * 2 + 1;
                _lz = _box.Z * 2 + 1;
                for (int k = 0; k < 3; k++)
                for (int j = 0; j < 3; j++)
                for (int i = 0; i < 3; i++)
                {
                    var grid = new Vector3I(i - 1, j - 1, k - 1);
                    _offsets[i + 3 * (j + 3 * k)] = Dot(grid, _u) + _lx * (Dot(grid, spec.Face) + _ly * Dot(grid, _v));
                    _frameOffsets[i + 3 * (j + 3 * k)] = i - 1 + _lx * (j - 1 + _ly * (k - 1));
                }
                for (int p = 0; p < pieces.Count; p++)
                {
                    int first;
                    if (!_byPoints.TryGetValue(pieces[p].Points, out first))
                    {
                        _byPoints[pieces[p].Points] = p;
                        continue;
                    }
                    List<int> alike;
                    if (!_alike.TryGetValue(pieces[p].Points, out alike))
                        _alike[pieces[p].Points] = alike = new List<int> { first };
                    alike.Add(p);
                }
                _fine = new Vector3D[ArmorShapes.FINE * ArmorShapes.FINE * ArmorShapes.FINE];
                for (int i = 0; i < _fine.Length; i++)
                {
                    const int side = ArmorShapes.FINE;
                    var grid = new Vector3D((i % side + 0.5) / side - 0.5, (i / side % side + 0.5) / side - 0.5,
                        (i / (side * side) + 0.5) / side - 0.5);
                    _fine[i] = new Vector3D(Vector3D.Dot(grid, (Vector3D)_u), Vector3D.Dot(grid, (Vector3D)spec.Face),
                        Vector3D.Dot(grid, (Vector3D)_v));
                }
            }

            // Each cell's piece, by x + X (y + Y z) in the shape's frame, or null if stopped.
            public int[] Solve()
            {
                int count = _lx * _ly * _lz;
                _points = new bool[count];
                _sure = new double[count];
                _share = new double[count];
                for (int z = 0; z < _lz; z++)
                for (int y = 0; y < _ly; y++)
                for (int x = 0; x < _lx; x++)
                {
                    if (x == 0 && y == 0 && Stopped)
                        return null;
                    _points[x + _lx * (y + _ly * z)] = Touches(x * 0.5 - 0.5, y * 0.5 - 0.5, z * 0.5 - 0.5);
                }
                // Whether a point on the box's side is on a flat face depends on its neighbours' sides, all set above.
                for (int z = 0; z < _lz; z++)
                for (int y = 0; y < _ly; y++)
                for (int x = 0; x < _lx; x++)
                {
                    if (x == 0 && y == 0 && Stopped)
                        return null;
                    int index = x + _lx * (y + _ly * z);
                    bool clamp = !_rules.ClampFlatFacesOnly || OnFlatFace(x, y, z);
                    _share[index] = Share(x * 0.5 - 0.5, y * 0.5 - 0.5, z * 0.5 - 0.5, clamp);
                    _sure[index] = Math.Abs(_share[index] - INSIDE_SHARE);
                }

                if (_rules.DropSmallPlateaus)
                    DropPlateaus();
                FindOrbits();
                FindStart();
                Even();
                for (int pass = 0; pass < REPAIR_PASSES && !Stopped && Repair(); pass++)
                {
                }
                Fit();
                if (_rules.BreakSymmetry && SplitAtUneven())
                {
                    _alone = true;
                    _repairWork = 0;
                    for (int pass = 0; pass < REPAIR_PASSES && !Stopped && Repair(); pass++)
                    {
                    }
                    Fit();
                    for (int pass = 0; pass < SWAP_PASSES && !Stopped && Swap(); pass++)
                    {
                    }
                }
                if (Stopped)
                    return null;

                var chosen = new int[_cellMark.Length];
                for (int cell = 0; cell < chosen.Length; cell++)
                {
                    int piece = CellPiece(cell);
                    if (piece == UNEVEN && _rules.RoundUneven)
                        piece = Round(cell);
                    if (piece >= 0 && _rules.DropOutside && Untouched(cell))
                        piece = EMPTY;
                    chosen[cell] = Nearest(cell % _box.X, cell / _box.X % _box.Y, cell / (_box.X * _box.Y), piece);
                }
                RoundCornerLoops(chosen);
                if (Stopped)
                    return null;
                if (!_mirrored)
                    return chosen;
                var unmirrored = new int[chosen.Length];
                for (int z = 0; z < _box.Z; z++)
                for (int y = 0; y < _box.Y; y++)
                for (int x = 0; x < _box.X; x++)
                    unmirrored[x + _box.X * (y + _box.Y * z)] = chosen[x + _box.X * (y + _box.Y * (_box.Z - 1 - z))];
                return unmirrored;
            }

            // Every move turns a point with all its images in the shape's mirrors (across X, Y and Z, and X for Z where
            // the shape is as wide as deep), and with the points along each way through layers the shape runs through
            // unchanged (a cylinder's wall, between a hollow one's caps), as far as the shape has them: a shape alike on
            // both sides is built alike, and a straight side of straight pieces, never one changing partway along it.
            void FindOrbits()
            {
                _cellPiece = new int[_box.X * _box.Y * _box.Z];
                for (int i = 0; i < _cellPiece.Length; i++)
                    _cellPiece[i] = DIRTY;
                var mirrors = new List<int[]>();
                AddRuns(mirrors, 0);
                AddRuns(mirrors, 1);
                AddRuns(mirrors, 2);
                AddMirror(mirrors, (x, y, z) => new Vector3I(_lx - 1 - x, y, z));
                AddMirror(mirrors, (x, y, z) => new Vector3I(x, _ly - 1 - y, z));
                AddMirror(mirrors, (x, y, z) => new Vector3I(x, y, _lz - 1 - z));
                if (_lx == _lz)
                    AddMirror(mirrors, (x, y, z) => new Vector3I(z, y, x));
                // Along the axis too, where the shape is the same that way (a sphere): its sides as its top. Not about
                // the lines where all three axes meet, which no pieces could follow every way.
                if (_lx == _ly)
                    AddMirror(mirrors, (x, y, z) => new Vector3I(y, x, z), OffCorner);
                if (_ly == _lz)
                    AddMirror(mirrors, (x, y, z) => new Vector3I(x, z, y), OffCorner);
                // A run's map goes one way along it: orbits follow every map back as well.
                int maps = mirrors.Count;
                for (int m = 0; m < maps; m++)
                {
                    int[] map = mirrors[m];
                    var back = new int[map.Length];
                    for (int i = 0; i < back.Length; i++)
                        back[i] = i;
                    for (int i = 0; i < map.Length; i++)
                        if (map[i] != i)
                            back[map[i]] = i;
                    mirrors.Add(back);
                }

                _orbitOf = new int[_points.Length];
                for (int i = 0; i < _orbitOf.Length; i++)
                    _orbitOf[i] = -1;
                var orbits = new List<int[]>();
                var members = new List<int>();
                for (int i = 0; i < _points.Length; i++)
                {
                    if (_orbitOf[i] >= 0)
                        continue;
                    members.Clear();
                    members.Add(i);
                    _orbitOf[i] = orbits.Count;
                    for (int m = 0; m < members.Count; m++)
                        foreach (int[] mirror in mirrors)
                        {
                            int image = mirror[members[m]];
                            if (_orbitOf[image] >= 0)
                                continue;
                            _orbitOf[image] = orbits.Count;
                            members.Add(image);
                        }
                    orbits.Add(members.ToArray());
                }
                _orbits = orbits.ToArray();
                _cellMark = new int[_box.X * _box.Y * _box.Z];
                _repairMark = new int[_cellMark.Length];
            }

            // Along the axis, each point goes to the next where its layer and the next are alike (and as sure), else stays:
            // as a mirror, a map from each point to one it turns with.
            void AddRuns(List<int[]> mirrors, int axis)
            {
                int length = axis == 0 ? _lx : axis == 1 ? _ly : _lz;
                int step = axis == 0 ? 1 : axis == 1 ? _lx : _lx * _ly;
                var map = new int[_points.Length];
                for (int i = 0; i < map.Length; i++)
                    map[i] = i;
                bool any = false;
                for (int layer = 0; layer + 1 < length; layer++)
                {
                    bool alike = true;
                    for (int z = 0; z < _lz && alike; z++)
                    for (int y = 0; y < _ly && alike; y++)
                    for (int x = 0; x < _lx && alike; x++)
                    {
                        if ((axis == 0 ? x : axis == 1 ? y : z) != layer)
                            continue;
                        int from = x + _lx * (y + _ly * z);
                        alike = _points[from] == _points[from + step] && _sure[from] == _sure[from + step];
                    }
                    if (!alike)
                        continue;
                    any = true;
                    for (int z = 0; z < _lz; z++)
                    for (int y = 0; y < _ly; y++)
                    for (int x = 0; x < _lx; x++)
                        if ((axis == 0 ? x : axis == 1 ? y : z) == layer)
                        {
                            int from = x + _lx * (y + _ly * z);
                            map[from] = from + step;
                        }
                }
                if (any)
                    mirrors.Add(map);
            }

            // A mirror counts where the points start alike on both sides of it, and as sure of themselves.
            // Within this many half cells of a line through the middle at equal distances along all three axes.
            const int CORNER_REACH = 4;

            bool OffCorner(int x, int y, int z)
            {
                int a = Math.Abs(2 * x - (_lx - 1)), b = Math.Abs(2 * y - (_ly - 1)), c = Math.Abs(2 * z - (_lz - 1));
                return Math.Max(a, Math.Max(b, c)) - Math.Min(a, Math.Min(b, c)) > 2 * CORNER_REACH;
            }

            // The mirror moves only points where `moves` holds (and where it holds of their images), the rest staying.
            void AddMirror(List<int[]> mirrors, Func<int, int, int, Vector3I> image, Func<int, int, int, bool> moves = null)
            {
                var map = new int[_points.Length];
                for (int z = 0; z < _lz; z++)
                for (int y = 0; y < _ly; y++)
                for (int x = 0; x < _lx; x++)
                {
                    Vector3I to = moves == null || moves(x, y, z) ? image(x, y, z) : new Vector3I(x, y, z);
                    int from = x + _lx * (y + _ly * z), onto = to.X + _lx * (to.Y + _ly * to.Z);
                    if (_points[from] != _points[onto] || _sure[from] != _sure[onto])
                        return;
                    map[from] = onto;
                }
                mirrors.Add(map);
            }

            // Every point of a cell still uneven, or far from the shape, turns on its own from now on: where the shape's
            // mirrors meet (a sphere's corners between its three axes) no pieces may be alike in all of them. False if
            // there was none.
            bool SplitAtUneven()
            {
                var split = new HashSet<int>();
                for (int cell = 0; cell < _cellMark.Length; cell++)
                {
                    int piece = CellPiece(cell);
                    if (piece != UNEVEN && CellMisfit(cell, piece) < SPLIT_MISFIT)
                        continue;
                    int middle = CellMiddle(cell);
                    foreach (int offset in _frameOffsets)
                        if (_orbits[_orbitOf[middle + offset]].Length > 1)
                            split.Add(middle + offset);
                }
                if (split.Count == 0)
                    return false;
                var orbits = new List<int[]>(_orbits.Length + split.Count);
                var kept = new List<int>();
                foreach (int[] orbit in _orbits)
                {
                    kept.Clear();
                    foreach (int point in orbit)
                        if (!split.Contains(point))
                            kept.Add(point);
                    if (kept.Count > 0)
                        orbits.Add(kept.Count == orbit.Length ? orbit : kept.ToArray());
                }
                var alone = new List<int>(split);
                alone.Sort();
                foreach (int point in alone)
                    orbits.Add(new[] { point });
                _orbits = orbits.ToArray();
                for (int orbit = 0; orbit < _orbits.Length; orbit++)
                    foreach (int point in _orbits[orbit])
                        _orbitOf[point] = orbit;
                return true;
            }

            // Each cell still far from the shape takes whichever piece, its points turned to it, brings the cells
            // about closest to the shape without leaving more uneven. False if none changed.
            const int SWAP_PASSES = 4;

            bool Swap()
            {
                bool changed = false;
                var cells = new List<int>();
                var flips = new List<int>();
                var tried = new HashSet<uint>();
                for (int cell = 0; cell < _cellMark.Length && !Stopped; cell++)
                {
                    int piece = CellPiece(cell);
                    if (piece == UNEVEN || CellMisfit(cell, piece) < SPLIT_MISFIT)
                        continue;
                    int middle = CellMiddle(cell);
                    uint points = 0;
                    for (int i = 0; i < 27; i++)
                        if (_points[middle + _offsets[i]])
                            points |= 1u << i;
                    cells.Clear();
                    _mark++;
                    foreach (int offset in _frameOffsets)
                        AddCellsAround(middle + offset, cells);
                    int unevenBefore = UnevenIn(cells);
                    int best = Cost(cells);
                    uint bestPoints = points;
                    tried.Clear();
                    foreach (ArmorPiece candidate in _pieces)
                    {
                        if (!tried.Add(candidate.Points) || !Flip(middle, points ^ candidate.Points, flips))
                            continue;
                        int cost = Cost(cells);
                        if (UnevenIn(cells) <= unevenBefore && cost < best)
                        {
                            best = cost;
                            bestPoints = candidate.Points;
                        }
                        Flip(middle, points ^ candidate.Points, flips);
                    }
                    Flip(middle, points ^ bestPoints, flips);
                    changed |= bestPoints != points;
                }
                return changed;
            }

            int Cost(List<int> cells)
            {
                return MisfitIn(cells) + _rules.SpikeMisfit * SpikesIn(cells);
            }

            // Turns the cell's points of the mask, each alone in its orbit; false, turning none, if any may not turn.
            bool Flip(int middle, uint mask, List<int> flips)
            {
                flips.Clear();
                for (int i = 0; i < 27; i++)
                {
                    if ((mask >> i & 1) == 0)
                        continue;
                    int orbit = _orbitOf[middle + _offsets[i]];
                    if (_orbits[orbit].Length != 1 || Held(orbit))
                        return false;
                    flips.Add(orbit);
                }
                foreach (int orbit in flips)
                    Turn(orbit);
                return true;
            }

            // A patch of points the shape touches on a side of its box, too small to hold one cell's whole face, could
            // only be built as a bump: it is left off, unless it is a tip of the shape.
            void DropPlateaus()
            {
                // A point on an edge of the box is on two sides: it stays if either side keeps it.
                var drop = new bool[_points.Length];
                var keep = new bool[_points.Length];
                var patch = new List<int>();
                for (int axis = 0; axis < 3; axis++)
                for (int side = 0; side < 2; side++)
                {
                    int size = axis == 0 ? _lx : axis == 1 ? _ly : _lz;
                    int at = side == 0 ? 0 : size - 1;
                    int ua = axis == 0 ? 1 : 0, va = axis == 2 ? 1 : 2;
                    int us = ua == 0 ? _lx : _ly, vs = va == 1 ? _ly : _lz;
                    var seen = new bool[_points.Length];
                    for (int v = 0; v < vs; v++)
                    for (int u = 0; u < us; u++)
                    {
                        int first = FacePoint(axis, at, ua, u, va, v);
                        if (!_points[first] || seen[first])
                            continue;
                        patch.Clear();
                        patch.Add(first);
                        seen[first] = true;
                        bool tip = false, wide = false;
                        for (int k = 0; k < patch.Count; k++)
                        {
                            int point = patch[k];
                            int pu = Coordinate(point, ua), pv = Coordinate(point, va);
                            tip |= _share[point] < _rules.TipShare;
                            wide |= pu % 2 == 1 && pv % 2 == 1 && WholeFace(axis, at, ua, pu, va, pv);
                            for (int d = 0; d < 4; d++)
                            {
                                int nu = pu + (d == 0 ? 1 : d == 1 ? -1 : 0), nv = pv + (d == 2 ? 1 : d == 3 ? -1 : 0);
                                if (nu < 0 || nv < 0 || nu >= us || nv >= vs)
                                    continue;
                                int next = FacePoint(axis, at, ua, nu, va, nv);
                                if (_points[next] && !seen[next])
                                {
                                    seen[next] = true;
                                    patch.Add(next);
                                }
                            }
                        }
                        foreach (int point in patch)
                            if (tip || wide)
                                keep[point] = true;
                            else
                                drop[point] = true;
                    }
                }
                for (int i = 0; i < _points.Length; i++)
                    if (drop[i] && !keep[i])
                        _points[i] = false;
            }

            int FacePoint(int axis, int at, int ua, int u, int va, int v)
            {
                var p = new int[3];
                p[axis] = at;
                p[ua] = u;
                p[va] = v;
                return p[0] + _lx * (p[1] + _ly * p[2]);
            }

            int Coordinate(int point, int axis)
            {
                return axis == 0 ? point % _lx : axis == 1 ? point / _lx % _ly : point / (_lx * _ly);
            }

            // Whether the 9 points of a cell's face, centred at (u, v), are all on.
            bool WholeFace(int axis, int at, int ua, int u, int va, int v)
            {
                for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                    if (!_points[FacePoint(axis, at, ua, u + i, va, v + j)])
                        return false;
                return true;
            }

            // Points split off their orbits by SplitAtUneven are about.
            bool _alone;

            // A cell whose piece is off the shape by half its samples or more.
            const int SPLIT_MISFIT = ArmorShapes.FINE * ArmorShapes.FINE * ArmorShapes.FINE / 2;

            int CellMisfit(int cell, int piece)
            {
                return SampleMisfit(cell % _box.X, cell / _box.X % _box.Y, cell / (_box.X * _box.Y),
                    piece < 0 ? null : _pieces[piece].Fine);
            }

            void Turn(int orbit)
            {
                foreach (int point in _orbits[orbit])
                {
                    _points[point] = !_points[point];
                    int px = point % _lx, py = point / _lx % _ly, pz = point / (_lx * _ly);
                    for (int cz = (pz - 1) >> 1; cz <= pz >> 1; cz++)
                    for (int cy = (py - 1) >> 1; cy <= py >> 1; cy++)
                    for (int cx = (px - 1) >> 1; cx <= px >> 1; cx++)
                        if (cx >= 0 && cy >= 0 && cz >= 0 && cx < _box.X && cy < _box.Y && cz < _box.Z)
                            _cellPiece[cx + _box.X * (cy + _box.Y * cz)] = DIRTY;
                }
            }

            bool Stopped => _cancel != null && _cancel.IsCancelled;

            // The cells holding any point of the orbit, each once.
            void CellsAround(int orbit, List<int> cells)
            {
                _mark++;
                foreach (int point in _orbits[orbit])
                    AddCellsAround(point, cells);
            }

            // Adds the cells holding the point not yet marked with _mark.
            void AddCellsAround(int point, List<int> cells)
            {
                int px = point % _lx, py = point / _lx % _ly, pz = point / (_lx * _ly);
                for (int cz = (pz - 1) >> 1; cz <= pz >> 1; cz++)
                for (int cy = (py - 1) >> 1; cy <= py >> 1; cy++)
                for (int cx = (px - 1) >> 1; cx <= px >> 1; cx++)
                {
                    if (cx < 0 || cy < 0 || cz < 0 || cx >= _box.X || cy >= _box.Y || cz >= _box.Z)
                        continue;
                    int cell = cx + _box.X * (cy + _box.Y * cz);
                    if (_cellMark[cell] == _mark)
                        continue;
                    _cellMark[cell] = _mark;
                    cells.Add(cell);
                }
            }

            // Orbits turn, the least sure first, while turning one evens out more cells than it costs.
            void Even()
            {
                var turned = new bool[_orbits.Length];
                var listed = new bool[_orbits.Length];
                var tried = new List<int>();
                var scores = new List<double>();
                for (int round = 0; round < ROUNDS && !Stopped; round++)
                {
                    tried.Clear();
                    for (int cell = 0; cell < _cellMark.Length; cell++)
                    {
                        if (CellPiece(cell) != UNEVEN)
                            continue;
                        int middle = CellMiddle(cell);
                        foreach (int offset in _frameOffsets)
                        {
                            int orbit = _orbitOf[middle + offset];
                            if (Held(orbit))
                                continue;
                            if (!turned[orbit] && !listed[orbit])
                            {
                                listed[orbit] = true;
                                tried.Add(orbit);
                            }
                        }
                    }
                    foreach (int orbit in tried)
                        listed[orbit] = false;
                    if (tried.Count == 0)
                        break;
                    scores.Clear();
                    foreach (int orbit in tried)
                        scores.Add(Gain(orbit));
                    var order = new int[tried.Count];
                    for (int i = 0; i < order.Length; i++)
                        order[i] = i;
                    Array.Sort(order, (a, b) => scores[a] != scores[b] ? scores[b].CompareTo(scores[a]) : tried[a].CompareTo(tried[b]));
                    bool changed = false;
                    foreach (int i in order)
                    {
                        if (scores[i] <= 0)
                            break;
                        int orbit = tried[i];
                        if (Gain(orbit) <= 0)
                            continue;
                        Turn(orbit);
                        turned[orbit] = true;
                        changed = true;
                    }
                    if (!changed)
                        break;
                }
            }

            // Cells evened out and spikes taken away by turning the orbit, less how sure its points were.
            double Gain(int orbit)
            {
                List<int> cells = _gainCells;
                cells.Clear();
                CellsAround(orbit, cells);
                double before = UnevenIn(cells) + _rules.SpikeEvenCost * SpikesIn(cells);
                Turn(orbit);
                double after = UnevenIn(cells) + _rules.SpikeEvenCost * SpikesIn(cells);
                Turn(orbit);
                return before - after - _rules.SureCost * _sure[_orbits[orbit][0]] * _orbits[orbit].Length;
            }

            // Each uneven cell tries turning each of its points' orbits, then mending every cell that leaves uneven by
            // turning one of that cell's; kept where fewer cells end up uneven.
            bool Repair()
            {
                bool changed = false;
                var turned = new List<int>();
                var cells = new List<int>();
                // Turning an orbit and mending around it comes out the same whichever cell asks: each is tried once a
                // pass, unless something near it changed since.
                var tried = new bool[_orbits.Length];
                // A cell's images in the mirrors come round with it, and its neighbours were tried with it: each once.
                var done = new bool[_cellMark.Length];
                for (int cell = 0; cell < _cellMark.Length; cell++)
                {
                    if (done[cell] || CellPiece(cell) != UNEVEN)
                        continue;
                    if (Stopped || _repairWork > REPAIR_WORK_PER_CELL * _cellMark.Length)
                        return false;
                    int middle = CellMiddle(cell);
                    foreach (int offset in _frameOffsets)
                    {
                        int orbit = _orbitOf[middle + offset];
                        if (tried[orbit] || Held(orbit))
                            continue;
                        tried[orbit] = true;
                        turned.Clear();
                        cells.Clear();
                        CellsAround(orbit, cells);
                        _repair++;
                        foreach (int listed in cells)
                        {
                            _repairMark[listed] = _repair;
                            done[listed] = true;
                        }
                        Turn(orbit);
                        turned.Add(orbit);
                        for (int c = 0; c < cells.Count; c++)
                            if (CellPiece(cells[c]) == UNEVEN)
                                Mend(cells[c], cells, turned);
                        int after = RepairScore(cells);
                        _repairWork += cells.Count;
                        foreach (int undone in turned)
                            Turn(undone);
                        if (RepairScore(cells) > after)
                        {
                            foreach (int redone in turned)
                            {
                                Turn(redone);
                                tried[redone] = false;
                            }
                            changed = true;
                            break;
                        }
                    }
                }
                return changed;
            }

            // The first of the cell's points whose orbit's turning leaves fewer cells uneven around it.
            const int LOCAL_ORBIT = 16;

            void Mend(int cell, List<int> cells, List<int> turned)
            {
                int middle = CellMiddle(cell);
                var around = new List<int>();
                foreach (int own in MendOrder)
                {
                    int point = middle + _frameOffsets[own];
                    int orbit = _orbitOf[point];
                    if (Held(orbit))
                        continue;
                    // A point with many images in the mirrors (a sphere's) turns alike about each: the cells about it
                    // alone tell, many times faster.
                    around.Clear();
                    if (_rules.LocalMending && _orbits[orbit].Length > LOCAL_ORBIT)
                    {
                        _mark++;
                        AddCellsAround(point, around);
                    }
                    else
                        CellsAround(orbit, around);
                    _repairWork += around.Count;
                    int before = RepairScore(around);
                    Turn(orbit);
                    if (RepairScore(around) < before)
                    {
                        turned.Add(orbit);
                        foreach (int other in around)
                            if (_repairMark[other] != _repair)
                            {
                                _repairMark[other] = _repair;
                                cells.Add(other);
                            }
                        return;
                    }
                    Turn(orbit);
                }
            }

            // Where the points stand once the shape is laid out, before any turns.
            bool[] _start;
            double[] _share;
            // The ways (bits 1, 2, 4 for X, Y, Z) each point starts unlike both its neighbours where it is the shape's
            // own sharp edge or tip, which is no spike.
            byte[] _startAlone;
            int[] _pointMark;
            int _pointMarking;
            // Which way each point may turn, toward the shape's middle (SmoothRules.TowardMiddle).
            sbyte[] _way;
            const sbyte ONLY_ON = 1;
            const sbyte ONLY_OFF = -1;

            void FindStart()
            {
                _start = (bool[])_points.Clone();
                _pointMark = new int[_points.Length];
                _startAlone = new byte[_points.Length];
                // A tip holds little of the shape about it; a point a flat side only grazes, about half, is no tip.
                if (_rules.KeepStartingSpikes)
                    for (int i = 0; i < _points.Length; i++)
                        if (_share[i] < _rules.TipShare)
                            _startAlone[i] = Alone(i);
                _way = new sbyte[_points.Length];
                for (int i = 0; i < _points.Length; i++)
                {
                    if (_rules.OnlyShrink)
                    {
                        _way[i] = ONLY_OFF;
                        continue;
                    }
                    double x = i % _lx * 0.5 - 0.5, y = i / _lx % _ly * 0.5 - 0.5, z = i / (_lx * _ly) * 0.5 - 0.5;
                    var toMiddle = new Vector3D((_box.X - 1) * 0.5 - x, (_box.Y - 1) * 0.5 - y, (_box.Z - 1) * 0.5 - z);
                    if (toMiddle.LengthSquared() < 1e-12)
                        continue;
                    toMiddle *= 0.5 / toMiddle.Length();
                    bool inward = Filled(x + toMiddle.X, y + toMiddle.Y, z + toMiddle.Z);
                    bool outward = Filled(x - toMiddle.X, y - toMiddle.Y, z - toMiddle.Z);
                    // A surface with the shape toward the middle is an outside one, which shrinks; a hole's grows.
                    if (inward && !outward)
                        _way[i] = ONLY_OFF;
                    else if (outward && !inward)
                        _way[i] = ONLY_ON;
                }
            }

            // The orbit may not turn: it would take a point outward, away from the shape's middle.
            bool Held(int orbit)
            {
                if (!_rules.TowardMiddle)
                    return false;
                int point = _orbits[orbit][0];
                if (_way[point] == ONLY_OFF)
                    return !_points[point] && !(_rules.MayTurnBack && _start[point]) &&
                           !(_alone && _orbits[orbit].Length == 1 && _start[point]);
                if (_way[point] == ONLY_ON)
                    return _points[point] || !_start[point] && _share[point] < _rules.GrowShare;
                return !_points[point] && !_start[point];
            }

            byte Alone(int point)
            {
                int px = point % _lx, py = point / _lx % _ly, pz = point / (_lx * _ly), layer = _lx * _ly;
                bool on = _points[point];
                byte alone = 0;
                if (px > 0 && px < _lx - 1 && _points[point - 1] != on && _points[point + 1] != on)
                    alone |= 1;
                if (py > 0 && py < _ly - 1 && _points[point - _lx] != on && _points[point + _lx] != on)
                    alone |= 2;
                if (pz > 0 && pz < _lz - 1 && _points[point - layer] != on && _points[point + layer] != on)
                    alone |= 4;
                return alone;
            }

            // The cells' points that are alone along some axis they did not start alone along, each once.
            int SpikesIn(List<int> cells)
            {
                _pointMarking++;
                int spikes = 0;
                foreach (int cell in cells)
                {
                    int middle = CellMiddle(cell);
                    foreach (int offset in _frameOffsets)
                    {
                        int point = middle + offset;
                        if (_pointMark[point] == _pointMarking)
                            continue;
                        _pointMark[point] = _pointMarking;
                        if ((Alone(point) & ~_startAlone[point]) != 0)
                            spikes++;
                    }
                }
                return spikes;
            }

            int RepairScore(List<int> cells)
            {
                return UnevenIn(cells) * _rules.UnevenPerSpike + SpikesIn(cells);
            }

            // An uneven cell rounds toward the shape's middle with the piece whose faces turn least from the shape's
            // surface. Points only on neighbours' whole faces may be left out, the rest kept exactly, where a piece
            // does so; else an outside cell takes a piece within its points and a hole's one taking them all in.
            int Round(int cell)
            {
                int x = cell % _box.X, y = cell / _box.X % _box.Y, z = cell / (_box.X * _box.Y);
                int middle = Middle(x, y, z);
                uint points = 0;
                for (int i = 0; i < 27; i++)
                    if (_points[middle + _offsets[i]])
                        points |= 1u << i;
                uint core = points & ~FullFaces(points);
                // Only neighbours' flat sides, as in a hollow's square inner corner: they may show.
                if (core == 0)
                    return EMPTY;
                Vector3D normal = ShapeNormal(x, y, z);
                if (normal.LengthSquared() < 0.5)
                    return EMPTY;
                int kept = Closest(normal, points, core, false);
                if (kept != EMPTY)
                    return kept;
                var toMiddle = new Vector3D((_box.X - 1) * 0.5 - x, (_box.Y - 1) * 0.5 - y, (_box.Z - 1) * 0.5 - z);
                bool grow = !_rules.OnlyShrink && Vector3D.Dot(normal, toMiddle) < 0;
                int best = grow ? Closest(normal, uint.MaxValue, points, true) : Closest(normal, points, 0, false);
                if (best != EMPTY || !grow)
                    return best;
                for (int p = 0; p < _pieces.Count; p++)
                    if (_pieces[p].Topology == MyCubeTopology.Box)
                        return p;
                return EMPTY;
            }

            // Of the pieces within the points `most` and taking in all of `least`, with faces inside their cell, the one
            // turning least from the shape's surface; a tie to the fuller, or growing the emptier.
            int Closest(Vector3D normal, uint most, uint least, bool emptier)
            {
                int best = EMPTY, bestFill = 0;
                double bestOff = double.MaxValue;
                for (int p = 0; p < _pieces.Count; p++)
                {
                    uint has = _pieces[p].Points;
                    if ((has & ~most) != 0 || (least & ~has) != 0 || Faces(p).Length == 0)
                        continue;
                    double off = Off(p, normal);
                    int fill = BitCount(has);
                    bool tieWins = best == EMPTY || (emptier ? fill < bestFill : fill > bestFill);
                    if (off < bestOff - 1e-9 || off < bestOff + 1e-9 && tieWins)
                    {
                        best = p;
                        bestOff = off;
                        bestFill = fill;
                    }
                }
                return best;
            }

            static bool IsOneFace(uint points)
            {
                uint faces = FullFaces(points);
                return faces == points && BitCount(faces) == 9;
            }

            // The points of the cell's faces whose 9 points are all in.
            static uint FullFaces(uint points)
            {
                uint full = 0;
                for (int axis = 0; axis < 3; axis++)
                for (int side = 0; side <= 2; side += 2)
                {
                    uint face = 0;
                    for (int b = 0; b < 3; b++)
                    for (int a = 0; a < 3; a++)
                    {
                        int x = axis == 0 ? side : a, y = axis == 1 ? side : axis == 0 ? a : b, z = axis == 2 ? side : b;
                        face |= 1u << (x + 3 * (y + 3 * z));
                    }
                    if ((points & face) == face)
                        full |= face;
                }
                return full;
            }

            bool Untouched(int cell)
            {
                SampleMisfit(cell % _box.X, cell / _box.X % _box.Y, cell / (_box.X * _box.Y), null);
                foreach (ulong word in _samples[cell])
                    if (word != 0)
                        return false;
                return true;
            }

            int UnevenIn(List<int> cells)
            {
                int uneven = 0;
                foreach (int cell in cells)
                    if (CellPiece(cell) == UNEVEN)
                        uneven++;
                return uneven;
            }

            int CellPiece(int cell)
            {
                return Piece(cell % _box.X, cell / _box.X % _box.Y, cell / (_box.X * _box.Y));
            }

            int CellMiddle(int cell)
            {
                return Middle(cell % _box.X, cell / _box.X % _box.Y, cell / (_box.X * _box.Y));
            }

            // Each orbit not sure of its side in turn, turned where the cells around it then fit the shape better.
            void Fit()
            {
                if (_samples == null)
                    _samples = new ulong[_box.X * _box.Y * _box.Z][];
                var near = new List<int>();
                for (int orbit = 0; orbit < _orbits.Length; orbit++)
                    if (_sure[_orbits[orbit][0]] < 0.5)
                        near.Add(orbit);
                var cells = new List<int>();
                for (int pass = 0; pass < _rules.FitPasses && !Stopped; pass++)
                {
                    bool changed = false;
                    foreach (int orbit in near)
                    {
                        if (Held(orbit))
                            continue;
                        cells.Clear();
                        CellsAround(orbit, cells);
                        int unevenBefore = UnevenIn(cells);
                        int before = MisfitIn(cells) + _rules.SpikeMisfit * SpikesIn(cells);
                        Turn(orbit);
                        if ((!_rules.FitKeepsEven || UnevenIn(cells) <= unevenBefore) &&
                            MisfitIn(cells) + _rules.SpikeMisfit * SpikesIn(cells) < before)
                            changed = true;
                        else
                            Turn(orbit);
                    }
                    if (!changed)
                        break;
                }
            }

            int MisfitIn(List<int> cells)
            {
                int misfit = 0;
                foreach (int cell in cells)
                    misfit += Misfit(cell % _box.X, cell / _box.X % _box.Y, cell / (_box.X * _box.Y));
                return misfit;
            }

            // Four Square Sloped Corner Bases about one corner meet in a sharp point: each becomes the piece alike to it
            // (a Raised Sloped Corner), whose faces are the same, so it still meets its neighbours.
            void RoundCornerLoops(int[] chosen)
            {
                var rounded = new bool[chosen.Length];
                for (int z = 0; z <= _box.Z; z++)
                for (int y = 0; y <= _box.Y; y++)
                for (int x = 0; x <= _box.X; x++)
                {
                    int around = 0;
                    for (int c = 0; c < 8; c++)
                    {
                        int cell = CornerCell(x, y, z, c);
                        if (cell >= 0 && chosen[cell] >= 0 &&
                            _pieces[chosen[cell]].Topology == MyCubeTopology.SquareSlopedCornerBase)
                            around++;
                    }
                    if (around < 4)
                        continue;
                    for (int c = 0; c < 8; c++)
                    {
                        int cell = CornerCell(x, y, z, c);
                        if (cell >= 0 && chosen[cell] >= 0 &&
                            _pieces[chosen[cell]].Topology == MyCubeTopology.SquareSlopedCornerBase)
                            rounded[cell] = true;
                    }
                }
                for (int cell = 0; cell < chosen.Length; cell++)
                {
                    List<int> alike;
                    if (!rounded[cell] || !_alike.TryGetValue(_pieces[chosen[cell]].Points, out alike))
                        continue;
                    foreach (int other in alike)
                        if (_pieces[other].Topology != MyCubeTopology.SquareSlopedCornerBase)
                        {
                            chosen[cell] = other;
                            break;
                        }
                }
            }

            // The c-th of the 8 cells about the corner (x, y, z), or -1 outside the box.
            int CornerCell(int x, int y, int z, int c)
            {
                int cx = x - 1 + (c & 1), cy = y - 1 + (c >> 1 & 1), cz = z - 1 + (c >> 2 & 1);
                if (cx < 0 || cy < 0 || cz < 0 || cx >= _box.X || cy >= _box.Y || cz >= _box.Z)
                    return -1;
                return cx + _box.X * (cy + _box.Y * cz);
            }

            // Of the pieces alike to the cell's, the one whose samples differ least from the shape's.
            int Nearest(int x, int y, int z, int piece)
            {
                List<int> alike;
                if (piece < 0 || !_alike.TryGetValue(_pieces[piece].Points, out alike))
                    return piece;
                int best = piece, bestMisfit = int.MaxValue;
                foreach (int other in alike)
                {
                    int misfit = SampleMisfit(x, y, z, _pieces[other].Fine);
                    if (misfit < bestMisfit)
                    {
                        bestMisfit = misfit;
                        best = other;
                    }
                }
                return best;
            }

            // The samples the cell's piece fills outside the shape or leaves empty within it.
            int Misfit(int x, int y, int z)
            {
                int piece = Piece(x, y, z);
                return (piece == UNEVEN ? _rules.UnevenMisfit : 0) +
                       SampleMisfit(x, y, z, piece < 0 ? null : _pieces[piece].Fine) +
                       (piece >= 0 ? AngleMisfit(x, y, z, piece) : 0);
            }

            int AngleMisfit(int x, int y, int z, int piece)
            {
                if (_rules.AngleMisfit == 0)
                    return 0;
                return (int)Math.Round(_rules.AngleMisfit * Off(piece, ShapeNormal(x, y, z)));
            }

            // From 0, every face of the piece along the shape's surface, to 2, every face turned against it; 0 for a
            // piece with no face inside its cell (a full block) or where the shape has no side.
            double Off(int piece, Vector3D normal)
            {
                if (normal.LengthSquared() < 0.5)
                    return 0;
                Vector3D[] faces = Faces(piece);
                if (faces.Length == 0)
                    return 0;
                double off = 0;
                foreach (Vector3D face in faces)
                    off += 1 + Vector3D.Dot(face, normal);
                return off / faces.Length;
            }

            Vector3D[] _normals;
            bool[] _hasNormal;

            // Toward the shape's inside about the cell's middle, from which points within a cell of it are solid: the
            // cell's own samples point nowhere in particular where the shape fills nearly all of it. Zero inside or
            // outside the shape.
            Vector3D ShapeNormal(int x, int y, int z)
            {
                if (_normals == null)
                {
                    _normals = new Vector3D[_box.X * _box.Y * _box.Z];
                    _hasNormal = new bool[_normals.Length];
                }
                int cell = x + _box.X * (y + _box.Y * z);
                if (_hasNormal[cell])
                    return _normals[cell];
                var sum = Vector3D.Zero;
                for (int k = -2; k <= 2; k++)
                for (int j = -2; j <= 2; j++)
                for (int i = -2; i <= 2; i++)
                    if ((i != 0 || j != 0 || k != 0) && Filled(x + i * 0.5, y + j * 0.5, z + k * 0.5))
                        sum += new Vector3D(i, j, k);
                if (sum.LengthSquared() > 1e-9)
                    sum.Normalize();
                _hasNormal[cell] = true;
                return _normals[cell] = sum;
            }

            Vector3D[][] _faces;

            // The piece's surface inside its cell, as the outward normal at each sample on it in the shape's frame,
            // smoothed over the samples about it: the faces' own steps would read a slope as half flat, half upright.
            Vector3D[] Faces(int piece)
            {
                if (_faces == null)
                    _faces = new Vector3D[_pieces.Count][];
                if (_faces[piece] != null)
                    return _faces[piece];
                const int side = ArmorShapes.FINE;
                ulong[] fine = _pieces[piece].Fine;
                var list = new List<Vector3D>();
                for (int k = 0; k < side; k++)
                for (int j = 0; j < side; j++)
                for (int i = 0; i < side; i++)
                {
                    if (!FineAt(fine, i, j, k))
                        continue;
                    bool surface = false;
                    foreach (Vector3I step in Base6Directions.IntDirections)
                    {
                        int a = i + step.X, b = j + step.Y, c = k + step.Z;
                        if (a >= 0 && b >= 0 && c >= 0 && a < side && b < side && c < side && !FineAt(fine, a, b, c))
                        {
                            surface = true;
                            break;
                        }
                    }
                    if (!surface)
                        continue;
                    var normal = Vector3D.Zero;
                    for (int c = -2; c <= 2; c++)
                    for (int b = -2; b <= 2; b++)
                    for (int a = -2; a <= 2; a++)
                        if (!FineAt(fine, i + a, j + b, k + c))
                            normal += new Vector3D(a, b, c);
                    if (normal.LengthSquared() < 1e-9)
                        continue;
                    normal.Normalize();
                    list.Add(new Vector3D(Vector3D.Dot(normal, (Vector3D)_u), Vector3D.Dot(normal, (Vector3D)_spec.Face),
                        Vector3D.Dot(normal, (Vector3D)_v)));
                }
                return _faces[piece] = list.ToArray();
            }

            // Past the cell's sides a sample is as the nearest within it: the cell's own sides are no face.
            static bool FineAt(ulong[] fine, int i, int j, int k)
            {
                const int side = ArmorShapes.FINE;
                i = Math.Max(0, Math.Min(side - 1, i));
                j = Math.Max(0, Math.Min(side - 1, j));
                k = Math.Max(0, Math.Min(side - 1, k));
                int index = i + side * (j + side * k);
                return (fine[index >> 6] >> (index & 63) & 1) != 0;
            }

            int SampleMisfit(int x, int y, int z, ulong[] fine)
            {
                if (_samples == null)
                    _samples = new ulong[_box.X * _box.Y * _box.Z][];
                int index = x + _box.X * (y + _box.Y * z);
                ulong[] samples = _samples[index];
                if (samples == null)
                {
                    samples = _samples[index] = new ulong[_fine.Length / 64];
                    for (int i = 0; i < _fine.Length; i++)
                        if (Filled(x + _fine[i].X, y + _fine[i].Y, z + _fine[i].Z))
                            samples[i >> 6] |= 1UL << (i & 63);
                }
                int misfit = 0;
                for (int w = 0; w < samples.Length; w++)
                    misfit += Count(samples[w] ^ (fine == null ? 0 : fine[w]));
                return misfit;
            }

            static int Count(ulong word)
            {
                word -= (word >> 1) & 0x5555555555555555UL;
                word = (word & 0x3333333333333333UL) + ((word >> 2) & 0x3333333333333333UL);
                word = (word + (word >> 4)) & 0x0F0F0F0F0F0F0F0FUL;
                return (int)((word * 0x0101010101010101UL) >> 56);
            }

            int Piece(int x, int y, int z)
            {
                if (_cellPiece == null)
                    return Facing(x, y, z, WorkOutPiece(x, y, z));
                int cell = x + _box.X * (y + _box.Y * z);
                int known = _cellPiece[cell];
                if (known == DIRTY)
                    known = _cellPiece[cell] = Facing(x, y, z, WorkOutPiece(x, y, z));
                return known;
            }

            // A piece whose solid side is turned more than MAX_TURN from the shape's (a slope facing into the shape, out of
            // a hollow's wall, or sloping across the surface rather than with it) counts as uneven: the points must change
            // until one facing the shape's way fits.
            int Facing(int x, int y, int z, int piece)
            {
                if (piece < 0)
                    return piece;
                Vector3D solid = SolidSide(piece);
                if (solid.LengthSquared() < MIN_SIDE * MIN_SIDE)
                    return piece;
                Vector3D shape = ShapeSide(x, y, z);
                if (shape.LengthSquared() < MIN_SIDE * MIN_SIDE)
                    return piece;
                return Vector3D.Dot(solid, shape) < MIN_COS * solid.Length() * shape.Length() ? UNEVEN : piece;
            }

            // From the cell's middle toward its solid samples, on average: none for a full block.
            Vector3D SolidSide(int piece)
            {
                if (_solidSide == null)
                {
                    _solidSide = new Vector3D[_pieces.Count];
                    for (int p = 0; p < _pieces.Count; p++)
                        _solidSide[p] = Side(_pieces[p].Fine);
                }
                return _solidSide[piece];
            }

            // Toward the shape's inside: from the cell's own samples where the surface crosses it, else from the cells
            // about it.
            Vector3D ShapeSide(int x, int y, int z)
            {
                if (_shapeSide == null)
                {
                    _shapeSide = new Vector3D[_box.X * _box.Y * _box.Z];
                    _hasShapeSide = new bool[_shapeSide.Length];
                }
                int cell = x + _box.X * (y + _box.Y * z);
                if (_hasShapeSide[cell])
                    return _shapeSide[cell];
                SampleMisfit(x, y, z, null);
                ulong[] samples = _samples[cell];
                int inside = 0;
                foreach (ulong word in samples)
                    inside += Count(word);
                Vector3D side;
                if (inside > 0 && inside < _fine.Length)
                    side = Side(samples);
                else
                {
                    side = Vector3D.Zero;
                    for (int k = -1; k <= 1; k++)
                    for (int j = -1; j <= 1; j++)
                    for (int i = -1; i <= 1; i++)
                    {
                        var step = new Vector3D(i, j, k);
                        if (step != Vector3D.Zero && Filled(x + i, y + j, z + k))
                            side += step;
                    }
                    side /= 9;
                }
                _shapeSide[cell] = side;
                _hasShapeSide[cell] = true;
                return side;
            }

            Vector3D Side(ulong[] samples)
            {
                var sum = Vector3D.Zero;
                int count = 0;
                for (int i = 0; i < _fine.Length; i++)
                    if ((samples[i >> 6] >> (i & 63) & 1) != 0)
                    {
                        sum += _fine[i];
                        count++;
                    }
                return count == 0 ? Vector3D.Zero : sum / count;
            }

            int WorkOutPiece(int x, int y, int z)
            {
                int middle = Middle(x, y, z);
                uint points = 0;
                for (int i = 0; i < 27; i++)
                    if (_points[middle + _offsets[i]])
                        points |= 1u << i;
                int piece;
                if (_byPoints.TryGetValue(points, out piece))
                    return piece;
                // A hole's flat side leaves the cell beside it only its faces: the wall there is whole. A flat side
                // across the grid may stand on one face of a cell left empty.
                bool onlyFaces = _hole ? (points & ~FullFaces(points)) == 0 : _rules.FaceOnlyEmpty && IsOneFace(points);
                piece = SpansFace(points) && !onlyFaces ? UNEVEN : EMPTY;
                _byPoints[points] = piece;
                return piece;
            }

            static bool SpansFace(uint points)
            {
                for (int axis = 0; axis < 3; axis++)
                for (int side = 0; side <= 2; side += 2)
                {
                    int face = 0;
                    for (int b = 0; b < 3; b++)
                    for (int a = 0; a < 3; a++)
                    {
                        int x = axis == 0 ? side : a, y = axis == 1 ? side : axis == 0 ? a : b, z = axis == 2 ? side : b;
                        if ((points >> (x + 3 * (y + 3 * z)) & 1) != 0)
                            face |= 1 << (a + 3 * b);
                    }
                    if (FaceHasArea[face])
                        return true;
                }
                return false;
            }

            int Middle(int x, int y, int z)
            {
                return x * 2 + 1 + _lx * (y * 2 + 1 + _ly * (z * 2 + 1));
            }

            // The share of the shape in the half-cell cube about a point, sampled 4 a side. Clamped, it is kept within
            // the shape's box, so that a flat face on the box's side counts as whole. Where the cube's corners and middle
            // agree, it is taken as whole or empty: no shape is thin enough to slip between them.
            double Share(double x, double y, double z, bool clamp)
            {
                if (!clamp)
                    return FreeShare(x, y, z);
                bool middle = Filled(Within(x, _box.X), Within(y, _box.Y), Within(z, _box.Z));
                bool agree = true;
                for (int i = 0; i < 8 && agree; i++)
                    agree = Filled(Within(x + ((i & 1) - 0.5) * 0.5, _box.X), Within(y + (((i >> 1) & 1) - 0.5) * 0.5, _box.Y),
                        Within(z + (((i >> 2) & 1) - 0.5) * 0.5, _box.Z)) == middle;
                if (agree)
                    return middle ? 1 : 0;
                int inside = 0;
                for (int k = 0; k < 4; k++)
                for (int j = 0; j < 4; j++)
                for (int i = 0; i < 4; i++)
                    if (Filled(Within(x + (i - 1.5) * 0.125, _box.X), Within(y + (j - 1.5) * 0.125, _box.Y),
                            Within(z + (k - 1.5) * 0.125, _box.Z)))
                        inside++;
                return inside / 64.0;
            }

            double FreeShare(double x, double y, double z)
            {
                int inside = 0;
                for (int k = 0; k < 4; k++)
                for (int j = 0; j < 4; j++)
                for (int i = 0; i < 4; i++)
                    if (Filled(x + (i - 1.5) * 0.125, y + (j - 1.5) * 0.125, z + (k - 1.5) * 0.125))
                        inside++;
                return inside / 64.0;
            }

            // A point on the box's side, in, whose neighbours across that side are in too: the shape has a flat face
            // there. A round side only touching the box has one point in alone.
            bool OnFlatFace(int x, int y, int z)
            {
                if (!_points[x + _lx * (y + _ly * z)])
                    return false;
                bool onSide = false;
                for (int axis = 0; axis < 3; axis++)
                {
                    int at = axis == 0 ? x : axis == 1 ? y : z;
                    int last = axis == 0 ? _lx - 1 : axis == 1 ? _ly - 1 : _lz - 1;
                    if (at != 0 && at != last)
                        continue;
                    onSide = true;
                    for (int other = 0; other < 3; other++)
                    {
                        if (other == axis)
                            continue;
                        for (int step = -1; step <= 1; step += 2)
                        {
                            int nx = x + (other == 0 ? step : 0), ny = y + (other == 1 ? step : 0),
                                nz = z + (other == 2 ? step : 0);
                            if (nx >= 0 && ny >= 0 && nz >= 0 && nx < _lx && ny < _ly && nz < _lz &&
                                !_points[nx + _lx * (ny + _ly * nz)])
                                return false;
                        }
                    }
                }
                return onSide;
            }

            // A point starts inside where the shape takes it in, its surface included, as the pieces take in theirs: a
            // shape whose faces lie on the lattice is then laid out exactly.
            bool Touches(double x, double y, double z)
            {
                x = Within(x, _box.X);
                y = Within(y, _box.Y);
                z = Within(z, _box.Z);
                const double nudge = 1e-6;
                return Filled(x, y, z) || Filled(x + nudge, y, z) || Filled(x - nudge, y, z) ||
                       Filled(x, y + nudge, z) || Filled(x, y - nudge, z) || Filled(x, y, z + nudge) ||
                       Filled(x, y, z - nudge);
            }

            static double Within(double value, int size)
            {
                return Math.Max(-0.49, Math.Min(size - 0.51, value));
            }

            static int Dot(Vector3I a, Vector3I b)
            {
                return a.X * b.X + a.Y * b.Y + a.Z * b.Z;
            }

            bool Filled(double x, double y, double z)
            {
                return SolidAt(_spec, _box, x, y, _mirrored ? _box.Z - 1 - z : z, _shrink, _through);
            }
        }

        /// <summary>
        /// Whether the shape takes in a point of its own frame (as in <see cref="Mask"/>), cell centres at whole
        /// numbers: hollow, it is the shape less the shape shrunk by the wall's thickness.
        /// </summary>
        public static bool Contains(ShapeSpec spec, double x, double y, double z)
        {
            Vector3I box = spec.Box;
            if (!SolidAt(spec, box, x, y, z, 0, false))
                return false;
            return !(spec.Hollow && CanHollow(spec.Kind)) || !SolidAt(spec, box, x, y, z, spec.Thickness, IsFlat(spec.Kind));
        }

        static bool SolidAt(ShapeSpec spec, Vector3I box, double x, double y, double z, double shrink, bool through)
        {
            double hx = box.X * 0.5 - shrink, hz = box.Z * 0.5 - shrink;
            double hy = through ? box.Y * 0.5 : box.Y * 0.5 - shrink;
            if (hx <= 0 || hy <= 0 || hz <= 0)
                return false;
            double mx = (box.X - 1) * 0.5, my = (box.Y - 1) * 0.5, mz = (box.Z - 1) * 0.5;
            double a = (x - mx) / hx, c = (y - my) / hy, b = (z - mz) / hz;
            if (a < -1 || a > 1 || b < -1 || b > 1 || c < -1 || c > 1)
                return false;
            double taper = (1.0 - c) * 0.5;
            return Inside(spec, a, b, c, taper, hx, hy, hz);
        }

        public static BoundingBoxI Bounds(ShapeSpec spec)
        {
            Vector3I a = ToGrid(spec, Vector3I.Zero);
            Vector3I b = ToGrid(spec, spec.Box - Vector3I.One);
            return new BoundingBoxI(Vector3I.Min(a, b), Vector3I.Max(a, b));
        }

        /// <summary>The two positive grid axes across a face, the shape's X and Z.</summary>
        public static void Across(Vector3I face, out Vector3I u, out Vector3I v)
        {
            if (face.X != 0)
            {
                u = Vector3I.Backward;
                v = Vector3I.Up;
            }
            else if (face.Y != 0)
            {
                u = Vector3I.Right;
                v = Vector3I.Backward;
            }
            else
            {
                u = Vector3I.Right;
                v = Vector3I.Up;
            }
        }
    }
}

namespace BuildersToolkit.Common.Editing
{
    /// <summary>One of a shape's own numbers (<see cref="ShapeCells.Parameters"/>), as its setting shows it.</summary>
    public struct ShapeParameter
    {
        public readonly string Label;
        public readonly float Min;
        public readonly float Max;
        public readonly float Initial;

        /// <summary>Only whole numbers (a polygon's sides).</summary>
        public readonly bool Whole;

        public ShapeParameter(string label, float min, float max, float initial, bool whole)
        {
            Label = label;
            Min = min;
            Max = max;
            Initial = initial;
            Whole = whole;
        }

        public bool Accepts(float value)
        {
            return !float.IsNaN(value) && value >= Min && value <= Max;
        }

        public float Clamp(float value)
        {
            if (float.IsNaN(value))
                return Initial;
            value = Math.Max(Min, Math.Min(Max, value));
            return Whole ? (float)Math.Round(value) : value;
        }
    }
}

namespace BuildersToolkit.Common.Editing
{
    /// <summary>One block of a shape: its cell on the grid, and the armor shape turned to fill it.</summary>
    public struct ShapeBlock
    {
        public readonly Vector3I Cell;
        public readonly MyCubeTopology Topology;
        public readonly MyBlockOrientation Orientation;
        /// <summary>A round column (<see cref="ArmorFamily.Column"/>), its axis along Up, in place of armor.</summary>
        public readonly bool Column;

        public ShapeBlock(Vector3I cell, MyCubeTopology topology, MyBlockOrientation orientation, bool column = false)
        {
            Cell = cell;
            Topology = topology;
            Orientation = orientation;
            Column = column;
        }
    }

    /// <summary>Blocks beyond the armor pieces a shape may be built of.</summary>
    [Flags]
    public enum ShapeExtras
    {
        None = 0,
        /// <summary>A round shape one cell across is a stack of round columns.</summary>
        Columns = 1,
        /// <summary>A round shape two cells across is round armor slopes, four a layer.</summary>
        RoundSlopes = 2
    }
}
