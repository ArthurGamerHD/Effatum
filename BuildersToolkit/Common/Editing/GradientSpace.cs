using System;
using VRageMath;

namespace BuildersToolkit.Common.Editing
{
    public enum GradientShape
    {
        Linear,
        /// <summary>Out from the centre, alike in every direction.</summary>
        RadialSphere,
        /// <summary>Out from the line through the centre along the direction.</summary>
        RadialCylinder,
        /// <summary>Once around that line.</summary>
        Angle,
        /// <summary>From the centre both ways along the direction.</summary>
        Reflected,
        /// <summary>As the cylinder, with a diamond for its circle.</summary>
        Diamond2D,
        /// <summary>As the sphere, with an octahedron for it.</summary>
        Diamond3D
    }

    /// <summary>A direction of a grid, as whole degrees on a sphere.</summary>
    public struct SphereAngles : IEquatable<SphereAngles>
    {
        /// <summary>From forward towards the right, as a compass, 0 to 360.</summary>
        public readonly int Azimuth;

        /// <summary>Up from level, -90 to 90.</summary>
        public readonly int Elevation;

        public SphereAngles(int azimuth, int elevation)
        {
            Azimuth = azimuth;
            Elevation = elevation;
        }

        public bool IsValid => Azimuth >= 0 && Azimuth <= 360 && Elevation >= -90 && Elevation <= 90;

        public Vector3 Forward
        {
            get
            {
                float level = Cos(Elevation);
                return new Vector3(Sin(Azimuth) * level, Sin(Elevation), -Cos(Azimuth) * level);
            }
        }

        /// <summary>Square to <see cref="Forward"/>, also where that is straight up or down.</summary>
        public Vector3 Up
        {
            get
            {
                float level = Sin(Elevation);
                return new Vector3(-Sin(Azimuth) * level, Cos(Elevation), Cos(Azimuth) * level);
            }
        }

        public Vector3 Right => new Vector3(Cos(Azimuth), 0f, Sin(Azimuth));

        // Exact at right angles: a level gradient must not lean by a rounding error.
        internal static float Sin(int degrees)
        {
            return degrees % 180 == 0 ? 0f : (float)Math.Sin(degrees * Math.PI / 180.0);
        }

        internal static float Cos(int degrees)
        {
            return Sin(degrees + 90);
        }

        public bool Equals(SphereAngles other)
        {
            return Azimuth == other.Azimuth && Elevation == other.Elevation;
        }

        public override bool Equals(object obj)
        {
            return obj is SphereAngles && Equals((SphereAngles)obj);
        }

        public override int GetHashCode()
        {
            return Azimuth * 397 ^ Elevation;
        }
    }

    /// <summary>How a gradient lies in a box.</summary>
    public struct GradientSpace
    {
        public GradientShape Shape;
        public SphereAngles Direction;

        /// <summary>1 fits the box; more stretches the gradient, less ends it sooner.</summary>
        public float Scale;

        /// <summary>How far the centre is moved, in shares of the box's size.</summary>
        public Vector3 Offset;

        /// <summary>How far along the gradient <paramref name="point"/> is, 0 to 1.</summary>
        /// <param name="point">In cells, a cell's middle being whole.</param>
        public float At(BoundingBoxI bounds, Vector3 point)
        {
            Vector3 min = bounds.Min, max = bounds.Max;
            Vector3 half = (max - min) * 0.5f;
            Vector3 from = point - (min + max) * 0.5f - Offset * (max - min);
            Vector3 forward = Direction.Forward, up = Direction.Up, right = Direction.Right;
            float along = Vector3.Dot(from, forward);
            float rise = Vector3.Dot(from, up), side = Vector3.Dot(from, right);
            float t;
            switch (Shape)
            {
                case GradientShape.RadialSphere:
                    t = Share(from.Length(), half.Max());
                    break;
                case GradientShape.RadialCylinder:
                    t = Share((float)Math.Sqrt(rise * rise + side * side), Around(half, up, right));
                    break;
                case GradientShape.Angle:
                    t = Rounded(Turn(rise, side));
                    // A whole turn is where it starts.
                    return t >= 1f ? 0f : t;
                case GradientShape.Reflected:
                    t = Share(Math.Abs(along), Reach(half, forward));
                    break;
                case GradientShape.Diamond2D:
                    t = Share(Math.Abs(rise) + Math.Abs(side), Around(half, up, right));
                    break;
                case GradientShape.Diamond3D:
                    t = Share(Math.Abs(along) + Math.Abs(rise) + Math.Abs(side), half.Max());
                    break;
                default:
                    float reach = Reach(half, forward);
                    t = reach < 0.001f ? 0f : 0.5f + Share(along, reach) * 0.5f;
                    break;
            }
            return Rounded(MathHelper.Clamp(t, 0f, 1f));
        }

        // Cells in line across a slanted gradient differ by a rounding error, which would speckle the edge of a band.
        static float Rounded(float t)
        {
            return (float)Math.Round(t, 5);
        }

        static float Turn(float rise, float side)
        {
            if (Math.Abs(rise) < 0.001f && Math.Abs(side) < 0.001f)
                return 0f;
            double turn = Math.Atan2(side, rise) / (2.0 * Math.PI);
            return (float)(turn < 0.0 ? turn + 1.0 : turn);
        }

        float Share(float distance, float reach)
        {
            return reach < 0.001f ? 0f : distance / (reach * Scale);
        }

        // How far the box goes from its centre along a direction.
        static float Reach(Vector3 half, Vector3 direction)
        {
            return Vector3.Dot(half, Vector3.Abs(direction));
        }

        static float Around(Vector3 half, Vector3 up, Vector3 right)
        {
            return Math.Max(Reach(half, up), Reach(half, right));
        }
    }
}
