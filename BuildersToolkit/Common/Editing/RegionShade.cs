using System;
using System.Collections.Generic;
using BuildersToolkit.Common.Grids;
using VRageMath;

namespace BuildersToolkit.Common.Editing
{
    /// <summary>Where Autoshade's light comes from, and how much each part of it counts.</summary>
    public struct ShadeSettings
    {
        public bool Sun;

        /// <summary>
        /// <see cref="Light"/> is a place, in cells; otherwise the direction to a light far away. Both on the grid's axes.
        /// </summary>
        public bool FromPoint;

        public Vector3 Light;

        /// <summary>The light where the sun does not reach, 0 to 1.</summary>
        public float Ambient;

        /// <summary>How dark corners and hollows get, 0 to 1; 0 is off.</summary>
        public float Occlusion;
    }

    /// <summary>
    /// Autoshade: how bright each block should be painted, by the surfaces of it that can be seen. Two blocks on one
    /// slanted plane come out alike, whatever their shapes.
    /// </summary>
    public static class RegionShade
    {
        /// <summary>How far around a surface Occlusion looks, in cells; the cells read must reach this far.</summary>
        public const int REACH = 3;

        const int SIDE = ArmorShapes.FINE;
        const int MAX_SHADOW_CELLS = 256;

        // A slope's samples end one row short of its edge, so the block behind it seems to stick out by that much.
        const int SLIVER = 10;

        // Rays start this far off a surface, further than a sample's corner is from its middle, so a slanted plane
        // does not shade itself.
        const float LIFT = 0.15f;

        static readonly Vector3[] Around = Directions();

        /// <summary>
        /// The light on a block, 0 to 1, over the surfaces in sight; negative when there are none, so nobody sees it.
        /// </summary>
        public static float Light(ShapedCells cells, Vector3I min, Vector3I max, ShadeSettings settings)
        {
            float sum = 0f, area = 0f, sliverSum = 0f, sliverArea = 0f;
            for (int x = min.X; x <= max.X; x++)
            for (int y = min.Y; y <= max.Y; y++)
            for (int z = min.Z; z <= max.Z; z++)
            {
                var cell = new Vector3I(x, y, z);
                ArmorPiece piece = cells.Piece(cell);
                if (piece != null)
                    foreach (ArmorFace face in piece.Faces)
                    {
                        sum += face.Area * SurfaceLight(cells, (Vector3)cell + face.Centre, face.Normal, settings);
                        area += face.Area;
                    }
                for (int i = 0; i < 6; i++)
                {
                    Vector3I normal = Base6Directions.IntDirections[i];
                    Vector3I next = cell + normal;
                    if (next.IsInsideInclusiveEnd(ref min, ref max))
                        continue;
                    int count;
                    Vector3 centre;
                    Measure(cells.OpenSide(cell, i), i, out count, out centre);
                    if (count == 0)
                        continue;
                    float side = (float)count / (SIDE * SIDE);
                    float light = side * SurfaceLight(cells, (Vector3)cell + centre, (Vector3)normal, settings);
                    if (count > SLIVER)
                    {
                        sum += light;
                        area += side;
                    }
                    else
                    {
                        sliverSum += light;
                        sliverArea += side;
                    }
                }
            }
            if (area > 0f)
                return sum / area;
            return sliverArea > 0f ? sliverSum / sliverArea : -1f;
        }

        static void Measure(ulong samples, int direction, out int count, out Vector3 centre)
        {
            count = 0;
            centre = Vector3.Zero;
            if (samples == 0)
                return;
            int u = 0, v = 0;
            for (int i = 0; i < 64; i++)
            {
                if ((samples & (1UL << i)) == 0)
                    continue;
                count++;
                u += i % SIDE;
                v += i / SIDE;
            }
            centre = ArmorPiece.OnSide(direction, ((float)u / count + 0.5f) / SIDE - 0.5f,
                ((float)v / count + 0.5f) / SIDE - 0.5f);
        }

        static float SurfaceLight(ShapedCells cells, Vector3 centre, Vector3 normal, ShadeSettings settings)
        {
            Vector3 from = centre + normal * LIFT;
            float light = 1f;
            if (settings.Sun)
            {
                Vector3 toLight = settings.FromPoint ? settings.Light - centre : settings.Light;
                float distance = settings.FromPoint ? toLight.Length() : float.MaxValue;
                float direct = 0f;
                if (toLight.LengthSquared() > 1e-6f)
                {
                    toLight = Vector3.Normalize(toLight);
                    direct = Math.Max(0f, Vector3.Dot(toLight, normal));
                    if (direct > 0f && IsShadowed(cells, from, toLight, distance))
                        direct = 0f;
                }
                light = settings.Ambient + (1f - settings.Ambient) * direct;
            }
            if (settings.Occlusion > 0f)
                light *= 1f - settings.Occlusion * Enclosure(cells, from, normal);
            return light;
        }

        // How much of what a surface faces is close by, 0 to 1.
        static float Enclosure(ShapedCells cells, Vector3 from, Vector3 normal)
        {
            const float step = 0.5f, grazing = 0.15f;
            Vector3I start = Vector3I.Floor(from + 0.5f);
            bool leaving = cells.IsSeeThrough(start);
            float taken = 0f, total = 0f;
            foreach (Vector3 direction in Around)
            {
                float facing = Vector3.Dot(direction, normal);
                if (facing < grazing)
                    continue;
                total += facing;
                for (float far = step; far <= REACH; far += step)
                {
                    Vector3 point = from + direction * far;
                    if (!cells.IsFilled(point) || leaving && Vector3I.Floor(point + 0.5f) == start)
                        continue;
                    taken += facing * (1f - (far - step) / REACH);
                    break;
                }
            }
            // Half taken is a corner already.
            return Math.Min(1f, taken / total * 1.5f);
        }

        // From cell to cell along the ray, by whichever cell wall it meets next; inside an armor shape by its samples.
        static bool IsShadowed(ShapedCells cells, Vector3 from, Vector3 direction, float distance)
        {
            Vector3I cell = Vector3I.Floor(from + 0.5f);
            bool leaving = cells.IsSeeThrough(cell);
            var step = new Vector3I(Math.Sign(direction.X), Math.Sign(direction.Y), Math.Sign(direction.Z));
            var perCell = new Vector3(Inverse(direction.X), Inverse(direction.Y), Inverse(direction.Z));
            Vector3 toWall = new Vector3(0.5f) - (from - (Vector3)cell) * (Vector3)step;
            Vector3 next = toWall * perCell;
            float travelled = 0f;
            for (int i = 0; i < MAX_SHADOW_CELLS && cells.Contains(cell) && travelled < distance; i++)
            {
                int axis = next.X <= next.Y ? next.X <= next.Z ? 0 : 2 : next.Y <= next.Z ? 1 : 2;
                float leave = Math.Min(next.GetDim(axis), distance);
                if (!cells.IsEmpty(cell) && !leaving)
                {
                    if (cells.Piece(cell) == null)
                        return true;
                    const float sample = 1f / SIDE;
                    for (float at = travelled + sample * 0.5f; at < leave; at += sample)
                        if (cells.IsFilled(from + direction * at))
                            return true;
                }
                leaving = false;
                travelled = leave;
                next.SetDim(axis, next.GetDim(axis) + perCell.GetDim(axis));
                cell += Base6Directions.IntDirections[SideOf(axis, step)];
            }
            return false;
        }

        static int SideOf(int axis, Vector3I step)
        {
            switch (axis)
            {
                case 0:
                    return (int)(step.X < 0 ? Base6Directions.Direction.Left : Base6Directions.Direction.Right);
                case 1:
                    return (int)(step.Y < 0 ? Base6Directions.Direction.Down : Base6Directions.Direction.Up);
                default:
                    return (int)(step.Z < 0 ? Base6Directions.Direction.Forward : Base6Directions.Direction.Backward);
            }
        }

        static float Inverse(float value)
        {
            return Math.Abs(value) < 1e-6f ? float.MaxValue * 0.25f : 1f / Math.Abs(value);
        }

        static Vector3[] Directions()
        {
            const int reach = 2;
            var directions = new List<Vector3>();
            for (int x = -reach; x <= reach; x++)
            for (int y = -reach; y <= reach; y++)
            for (int z = -reach; z <= reach; z++)
                if (Math.Max(Math.Abs(x), Math.Max(Math.Abs(y), Math.Abs(z))) == reach)
                    directions.Add(Vector3.Normalize(new Vector3(x, y, z)));
            return directions.ToArray();
        }
    }
}
