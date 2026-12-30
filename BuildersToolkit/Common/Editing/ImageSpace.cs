using System;
using VRageMath;

namespace BuildersToolkit.Common.Editing
{
    public enum ImageProjection
    {
        /// <summary>Straight through along the direction.</summary>
        Flat,
        /// <summary>On each side of the box, upright.</summary>
        Box,
        /// <summary>Around the line up from the direction, its middle towards who looks along it.</summary>
        Cylinder,
        /// <summary>As the cylinder, with the top and bottom drawn together, as a map on a globe.</summary>
        Sphere
    }

    public enum ImageFit
    {
        /// <summary>All of the picture shows.</summary>
        Fit,
        /// <summary>The picture leaves nothing bare.</summary>
        Fill,
        /// <summary>Both, at the cost of its proportions.</summary>
        Stretch
    }

    /// <summary>How a picture lies in a box.</summary>
    public struct ImageSpace
    {
        public ImageProjection Projection;

        /// <summary>The way it is looked at.</summary>
        public SphereAngles Direction;

        public ImageFit Fit;
        public float Scale;

        /// <summary>How far the picture is moved right and up, in shares of the side it lies on.</summary>
        public Vector2 Offset;

        /// <summary>Clockwise, in degrees.</summary>
        public int Rotation;

        public bool Mirror;

        /// <summary>It goes on past its edges, over and over.</summary>
        public bool Repeat;

        // A point on the side the picture lies on, from its middle, and the side's size, in cells.
        struct Spot
        {
            public Vector2 At;
            public Vector2 Side;
        }

        /// <summary>Where in the picture <paramref name="point"/> is, from its top left; false when beside it.</summary>
        /// <param name="point">In cells, a cell's middle being whole.</param>
        /// <param name="aspect">The picture's width over its height.</param>
        public bool TryLocate(BoundingBoxI bounds, Vector3 point, float aspect, out float u, out float v)
        {
            Spot spot = Project(bounds, point);
            Vector2 size = SizeOn(spot.Side, aspect);
            Vector2 at = spot.At - Offset * spot.Side;
            float cos = SphereAngles.Cos(Rotation), sin = SphereAngles.Sin(Rotation);
            float x = at.X * cos - at.Y * sin, y = at.X * sin + at.Y * cos;
            // Rounded, so that a row of blocks on the picture's edge is wholly in or out.
            u = (float)Math.Round(0.5f + (Mirror ? -x : x) / size.X, 5);
            v = (float)Math.Round(0.5f - y / size.Y, 5);
            if (Repeat)
            {
                u -= (float)Math.Floor(u);
                v -= (float)Math.Floor(v);
            }
            return u >= 0f && u < 1f && v >= 0f && v < 1f;
        }

        /// <summary>How large the picture is where it is largest, in cells: no more pixels than that show.</summary>
        public Vector2 LargestSize(BoundingBoxI bounds, float aspect)
        {
            if (Projection != ImageProjection.Box)
                return SizeOn(Project(bounds, (Vector3)(bounds.Min + bounds.Max) * 0.5f).Side, aspect);
            Vector3 size = bounds.Max - bounds.Min + Vector3I.One;
            return Vector2.Max(SizeOn(new Vector2(size.X, size.Y), aspect),
                Vector2.Max(SizeOn(new Vector2(size.Z, size.Y), aspect), SizeOn(new Vector2(size.X, size.Z), aspect)));
        }

        Vector2 SizeOn(Vector2 side, float aspect)
        {
            float cos = Math.Abs(SphereAngles.Cos(Rotation)), sin = Math.Abs(SphereAngles.Sin(Rotation));
            var size = new Vector2(side.X * cos + side.Y * sin, side.X * sin + side.Y * cos);
            if (Fit != ImageFit.Stretch)
            {
                float height = Fit == ImageFit.Fit ? Math.Min(size.X / aspect, size.Y) : Math.Max(size.X / aspect, size.Y);
                size = new Vector2(height * aspect, height);
            }
            return size * Scale;
        }

        Spot Project(BoundingBoxI bounds, Vector3 point)
        {
            Vector3 half = (Vector3)(bounds.Max - bounds.Min + Vector3I.One) * 0.5f;
            Vector3 from = point - (Vector3)(bounds.Min + bounds.Max) * 0.5f;
            SphereAngles direction = Projection == ImageProjection.Box ? Side(from / half) : Direction;
            Vector3 forward = direction.Forward, up = direction.Up, right = direction.Right;
            float near = -Vector3.Dot(from, forward), side = Vector3.Dot(from, right), rise = Vector3.Dot(from, up);
            switch (Projection)
            {
                case ImageProjection.Cylinder:
                {
                    float radius = Math.Max(Reach(half, right), Reach(half, forward));
                    return new Spot
                    {
                        At = new Vector2(Around(side, near) * radius, rise),
                        Side = new Vector2(MathHelper.TwoPi * radius, 2f * Reach(half, up))
                    };
                }
                case ImageProjection.Sphere:
                {
                    float radius = half.Max();
                    var latitude = (float)Math.Atan2(rise, Math.Sqrt(side * side + near * near));
                    return new Spot
                    {
                        At = new Vector2(Around(side, near), latitude) * radius,
                        Side = new Vector2(MathHelper.TwoPi, MathHelper.Pi) * radius
                    };
                }
                default:
                    return new Spot
                    {
                        At = new Vector2(side, rise), Side = new Vector2(Reach(half, right), Reach(half, up)) * 2f
                    };
            }
        }

        // The way to look at the side of the box a block is nearest to; along an edge, the upright side.
        static SphereAngles Side(Vector3 from)
        {
            const float EVEN = 0.0001f;
            float x = Math.Abs(from.X), y = Math.Abs(from.Y), z = Math.Abs(from.Z);
            if (y > x + EVEN && y > z + EVEN)
                return new SphereAngles(0, from.Y > 0f ? -90 : 90);
            if (x > z + EVEN)
                return new SphereAngles(from.X > 0f ? 270 : 90, 0);
            return new SphereAngles(from.Z > 0f ? 0 : 180, 0);
        }

        // From -pi up to pi, so that the seam is on one side of the picture only.
        static float Around(float side, float near)
        {
            var angle = (float)Math.Atan2(side, near);
            return angle > MathHelper.Pi - 0.0001f ? -MathHelper.Pi : angle;
        }

        static float Reach(Vector3 half, Vector3 direction)
        {
            return Vector3.Dot(half, Vector3.Abs(direction));
        }
    }
}
