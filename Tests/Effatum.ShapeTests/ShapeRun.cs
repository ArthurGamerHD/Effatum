using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using BuildersToolkit.Common.Editing;
using VRage.Game;
using VRageMath;

namespace Effatum.ShapeTests
{
    /// <summary>A shape built by the solver with every armor shape available, measured against the shape itself.</summary>
    public sealed class ShapeRun
    {
        const int F = ArmorShapes.FINE;

        public static readonly List<ArmorPiece> AllPieces =
            ArmorShapes.Pieces(Enum.GetValues<MyCubeTopology>().Where(ArmorShapes.IsSupported).ToList());

        public readonly ShapeSpec Spec;
        public readonly SmoothRules Rules;
        public readonly List<ShapeBlock> Blocks = new List<ShapeBlock>();
        public readonly Vector3I Box;
        readonly Vector3I _u, _v;
        // Each cell's piece by its place in the shape's frame.
        readonly Dictionary<Vector3I, ArmorPiece> _cells = new Dictionary<Vector3I, ArmorPiece>();

        public readonly ShapeMetrics Metrics = new ShapeMetrics();

        /// <summary>Where the spikes are, in half cells of the shape's frame (cell centres at odd numbers).</summary>
        public readonly List<Vector3I> SpikePoints = new List<Vector3I>();

        public ShapeRun(ShapeSpec spec, SmoothRules rules = null)
        {
            Spec = spec;
            Rules = rules ?? SmoothRules.For(spec);
            Box = spec.Box;
            ShapeCells.Across(spec.Face, out _u, out _v);
            var watch = Stopwatch.StartNew();
            ShapeCells.GetBlocks(spec, AllPieces, Blocks, null, Rules, ShapeExtras.Columns | ShapeExtras.RoundSlopes);
            Metrics.Milliseconds = watch.ElapsedMilliseconds;
            var byTurn = new Dictionary<(MyCubeTopology, MyBlockOrientation), ArmorPiece>();
            foreach (ArmorPiece piece in AllPieces)
                byTurn[(piece.Topology, piece.Orientation)] = piece;
            foreach (ShapeBlock block in Blocks)
            {
                ArmorPiece piece;
                // Measured as the shapes they stand for: a column as a full block, a round slope as its straight one.
                MyCubeTopology measured = block.Column ? MyCubeTopology.Box :
                    block.Topology == MyCubeTopology.RoundSlope ? MyCubeTopology.Slope : block.Topology;
                if (measured == MyCubeTopology.Box)
                    piece = AllPieces.First(p => p.Topology == MyCubeTopology.Box);
                else if (!byTurn.TryGetValue((measured, block.Orientation), out piece))
                    throw new InvalidOperationException("Block " + block.Topology + " " + block.Orientation + " is no piece");
                _cells[ToLocal(block.Cell)] = piece;
            }
            Measure();
        }

        public Vector3I ToLocal(Vector3I cell)
        {
            Vector3I d = cell - Spec.Anchor;
            return new Vector3I(Dot(d, _u) + (Box.X - 1) / 2, Dot(d, Spec.Face), Dot(d, _v) + (Box.Z - 1) / 2);
        }

        public ArmorPiece PieceAt(Vector3I local)
        {
            ArmorPiece piece;
            return _cells.TryGetValue(local, out piece) ? piece : null;
        }

        /// <summary>Whether the blocks fill the point of the shape's frame, cell centres at whole numbers.</summary>
        public bool Filled(double x, double y, double z)
        {
            var cell = new Vector3I((int)Math.Round(x), (int)Math.Round(y), (int)Math.Round(z));
            ArmorPiece piece = PieceAt(cell);
            if (piece == null)
                return false;
            double lx = x - cell.X, ly = y - cell.Y, lz = z - cell.Z;
            // The piece's samples are along the grid's axes.
            double gx = lx * _u.X + ly * Spec.Face.X + lz * _v.X;
            double gy = lx * _u.Y + ly * Spec.Face.Y + lz * _v.Y;
            double gz = lx * _u.Z + ly * Spec.Face.Z + lz * _v.Z;
            int index = Sample(gx) + F * (Sample(gy) + F * Sample(gz));
            return (piece.Fine[index >> 6] >> (index & 63) & 1) != 0;
        }

        public bool Inside(double x, double y, double z) => ShapeCells.Contains(Spec, x, y, z);

        /// <summary>
        /// Lines through cell centres along each axis (across it only for a shape open at its ends) that meet the
        /// shape's solid, built without its hole, yet none of these blocks: a wall gone through.
        /// </summary>
        public int SeeThrough()
        {
            ShapeSpec solidSpec = Spec;
            solidSpec.Hollow = false;
            if (solidSpec.Kind == ShapeKind.Tube)
                solidSpec.Kind = ShapeKind.Cylinder;
            var solid = new ShapeRun(solidSpec, Rules);
            bool through = Spec.Kind == ShapeKind.Tube || ShapeCells.IsFlat(Spec.Kind);
            int count = 0;
            for (int axis = 0; axis < 3; axis++)
            {
                if (through && axis == 1)
                    continue;
                int n = axis == 0 ? Box.X : axis == 1 ? Box.Y : Box.Z;
                int a1 = axis == 0 ? Box.Y : Box.X, a2 = axis == 2 ? Box.Y : Box.Z;
                for (int j = 0; j < a2; j++)
                for (int i = 0; i < a1; i++)
                {
                    bool crosses = false, met = false;
                    for (int k = 0; k < n * F && !met; k++)
                    {
                        double t = (k + 0.5) / F - 0.5;
                        double x = axis == 0 ? t : i, y = axis == 1 ? t : axis == 0 ? i : j, z = axis == 2 ? t : j;
                        crosses |= solid.Filled(x, y, z);
                        met |= Filled(x, y, z);
                    }
                    if (crosses && !met)
                        count++;
                }
            }
            return count;
        }

        static int Sample(double centred) => Math.Max(0, Math.Min(F - 1, (int)Math.Floor((centred + 0.5) * F)));

        static int Dot(Vector3I a, Vector3I b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        void Measure()
        {
            Metrics.Blocks = Blocks.Count;
            long over = 0, under = 0;
            for (int z = 0; z < Box.Z; z++)
            for (int y = 0; y < Box.Y; y++)
            for (int x = 0; x < Box.X; x++)
            {
                int inside = 0, cellOver = 0, cellUnder = 0;
                for (int i = 0; i < F * F * F; i++)
                {
                    double px = x + (i % F + 0.5) / F - 0.5, py = y + (i / F % F + 0.5) / F - 0.5,
                        pz = z + (i / (F * F) + 0.5) / F - 0.5;
                    bool shape = Inside(px, py, pz), block = Filled(px, py, pz);
                    if (shape)
                        inside++;
                    if (block && !shape)
                        cellOver++;
                    else if (shape && !block)
                        cellUnder++;
                }
                over += cellOver;
                under += cellUnder;
                bool built = PieceAt(new Vector3I(x, y, z)) != null;
                if (built && inside == 0)
                    Metrics.Outside++;
                if (!built && inside * 2 > F * F * F)
                    Metrics.Holes++;
            }
            Metrics.Overfill = Math.Round(over / 512.0, 1);
            Metrics.Underfill = Math.Round(under / 512.0, 1);
            Metrics.Spikes = CountSpikes();
            foreach (var group in Blocks.GroupBy(b => b.Topology).OrderByDescending(g => g.Count()))
                Metrics.Pieces[group.Key.ToString()] = group.Count();
        }

        // A spike or notch: a half-cell lattice point of the blocks unlike both its neighbours along an axis, where
        // the shape's own lattice has it alike to one of them (a cone's tip is the shape's, no spike).
        int CountSpikes()
        {
            int lx = Box.X * 2 + 1, ly = Box.Y * 2 + 1, lz = Box.Z * 2 + 1;
            var built = new bool[lx * ly * lz];
            var truth = new bool[built.Length];
            foreach (KeyValuePair<Vector3I, ArmorPiece> cell in _cells)
                for (int k = 0; k < 3; k++)
                for (int j = 0; j < 3; j++)
                for (int i = 0; i < 3; i++)
                {
                    if ((cell.Value.Points >> (i + 3 * (j + 3 * k)) & 1) == 0)
                        continue;
                    var grid = new Vector3I(i - 1, j - 1, k - 1);
                    int px = cell.Key.X * 2 + 1 + Dot(grid, _u), py = cell.Key.Y * 2 + 1 + Dot(grid, Spec.Face),
                        pz = cell.Key.Z * 2 + 1 + Dot(grid, _v);
                    built[px + lx * (py + ly * pz)] = true;
                }
            for (int z = 0; z < lz; z++)
            for (int y = 0; y < ly; y++)
            for (int x = 0; x < lx; x++)
                truth[x + lx * (y + ly * z)] = Touches(x * 0.5 - 0.5, y * 0.5 - 0.5, z * 0.5 - 0.5);
            int spikes = 0;
            for (int z = 0; z < lz; z++)
            for (int y = 0; y < ly; y++)
            for (int x = 0; x < lx; x++)
            {
                int i = x + lx * (y + ly * z);
                if ((Alone(built, i, x, y, z, lx, ly, lz) & ~Alone(truth, i, x, y, z, lx, ly, lz)) != 0)
                {
                    spikes++;
                    SpikePoints.Add(new Vector3I(x, y, z));
                }
            }
            return spikes;
        }

        static int Alone(bool[] points, int i, int x, int y, int z, int lx, int ly, int lz)
        {
            bool on = points[i];
            int alone = 0, layer = lx * ly;
            if (x > 0 && x < lx - 1 && points[i - 1] != on && points[i + 1] != on)
                alone |= 1;
            if (y > 0 && y < ly - 1 && points[i - lx] != on && points[i + lx] != on)
                alone |= 2;
            if (z > 0 && z < lz - 1 && points[i - layer] != on && points[i + layer] != on)
                alone |= 4;
            return alone;
        }

        // As the solver lays the shape out: its surface included, its box's outer sides as whole.
        bool Touches(double x, double y, double z)
        {
            x = Math.Max(-0.49, Math.Min(Box.X - 0.51, x));
            y = Math.Max(-0.49, Math.Min(Box.Y - 0.51, y));
            z = Math.Max(-0.49, Math.Min(Box.Z - 0.51, z));
            const double nudge = 1e-6;
            return Inside(x, y, z) || Inside(x + nudge, y, z) || Inside(x - nudge, y, z) || Inside(x, y + nudge, z) ||
                   Inside(x, y - nudge, z) || Inside(x, y, z + nudge) || Inside(x, y, z - nudge);
        }
    }

    /// <summary>Holes: cells the shape fills more than half of left empty. Outside: pieces in cells the shape does not
    /// reach. Overfill, underfill: in cells, what the blocks fill outside the shape and leave empty within it.</summary>
    public sealed class ShapeMetrics
    {
        public int Blocks { get; set; }
        public int Spikes { get; set; }
        public int Holes { get; set; }
        public int Outside { get; set; }
        public double Overfill { get; set; }
        public double Underfill { get; set; }
        public long Milliseconds { get; set; }
        public SortedDictionary<string, int> Pieces { get; set; } = new SortedDictionary<string, int>();
    }
}
