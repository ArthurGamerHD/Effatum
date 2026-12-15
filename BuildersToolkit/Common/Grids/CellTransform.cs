using VRageMath;

namespace BuildersToolkit.Common.Grids
{
    /// <summary>
    /// A 90-degree rotation or mirror of grid axes: the images of the unit X, Y and Z vectors, each a signed unit axis.
    /// Mirrors have <see cref="Determinant"/> -1.
    /// </summary>
    public struct GridRotation
    {
        public readonly Vector3I X;
        public readonly Vector3I Y;
        public readonly Vector3I Z;

        public GridRotation(Vector3I x, Vector3I y, Vector3I z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public static readonly GridRotation Identity =
            new GridRotation(Vector3I.UnitX, Vector3I.UnitY, Vector3I.UnitZ);

        /// <summary>A quarter turn about the signed unit <paramref name="axis"/>, right-handed: v' = a(a.v) + a x v.</summary>
        public static GridRotation QuarterTurn(Vector3I axis)
        {
            return new GridRotation(Turn(axis, Vector3I.UnitX), Turn(axis, Vector3I.UnitY), Turn(axis, Vector3I.UnitZ));
        }

        /// <summary>The mirror across the plane through the origin normal to unit <paramref name="axis"/>: v' = v - 2a(a.v).</summary>
        public static GridRotation Mirror(Vector3I axis)
        {
            return new GridRotation(Reflect(axis, Vector3I.UnitX), Reflect(axis, Vector3I.UnitY),
                Reflect(axis, Vector3I.UnitZ));
        }

        public bool IsIdentity => X == Vector3I.UnitX && Y == Vector3I.UnitY && Z == Vector3I.UnitZ;

        public int Determinant => Dot(X, Cross(Y, Z));

        public Vector3I Transform(Vector3I v)
        {
            return X * v.X + Y * v.Y + Z * v.Z;
        }

        /// <summary>This, then <paramref name="next"/>: the result maps v to next(this(v)).</summary>
        public GridRotation Then(GridRotation next)
        {
            return new GridRotation(next.Transform(X), next.Transform(Y), next.Transform(Z));
        }

        static Vector3I Turn(Vector3I a, Vector3I v)
        {
            return a * Dot(a, v) + Cross(a, v);
        }

        static Vector3I Reflect(Vector3I a, Vector3I v)
        {
            return v - a * (2 * Dot(a, v));
        }

        public static int Dot(Vector3I a, Vector3I b)
        {
            return a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        }

        public static Vector3I Cross(Vector3I a, Vector3I b)
        {
            return new Vector3I(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        }
    }

    /// <summary>
    /// Where a tool puts cells: <c>cell' = Rotation(cell) + Translation</c>, with Rotation a quarter-turn rotation or
    /// mirror of the grid axes.
    /// </summary>
    public struct CellTransform
    {
        public readonly GridRotation Rotation;
        public readonly Vector3I Translation;

        public CellTransform(GridRotation rotation, Vector3I translation)
        {
            Rotation = rotation;
            Translation = translation;
        }

        /// <summary>
        /// Turns or mirrors <paramref name="source"/> by <paramref name="rotation"/> in place, then moves it by
        /// <paramref name="offset"/>: the result's lowest corner is the source's lowest corner plus the offset.
        /// </summary>
        public static CellTransform About(GridRotation rotation, BoundingBoxI source, Vector3I offset)
        {
            Vector3I a = rotation.Transform(Vector3I.Zero);
            Vector3I b = rotation.Transform(source.Max - source.Min);
            Vector3I shift = source.Min + offset - Vector3I.Min(a, b);
            return new CellTransform(rotation, shift - rotation.Transform(source.Min));
        }

        public Vector3I Transform(Vector3I cell)
        {
            return Rotation.Transform(cell) + Translation;
        }

        /// <summary>The cell this puts at <paramref name="cell"/>.</summary>
        public Vector3I InverseTransform(Vector3I cell)
        {
            // A rotation of signed unit axes is orthonormal: its inverse is its transpose.
            Vector3I v = cell - Translation;
            return new Vector3I(GridRotation.Dot(Rotation.X, v), GridRotation.Dot(Rotation.Y, v),
                GridRotation.Dot(Rotation.Z, v));
        }

        public BoundingBoxI Transform(Vector3I min, Vector3I max)
        {
            Vector3I a = Transform(min);
            Vector3I b = Transform(max);
            return new BoundingBoxI(Vector3I.Min(a, b), Vector3I.Max(a, b));
        }

        public CellTransform Then(CellTransform next)
        {
            return new CellTransform(Rotation.Then(next.Rotation), next.Transform(Translation));
        }

        /// <summary>
        /// The same edit seen in a mirror: <c>mirror * this * mirror</c> (a mirror is its own inverse). Applied to the
        /// mirror image of the cells, it puts them at the mirror image of where this puts the originals.
        /// </summary>
        public CellTransform Mirrored(CellTransform mirror)
        {
            return mirror.Then(this).Then(mirror);
        }
    }
}
