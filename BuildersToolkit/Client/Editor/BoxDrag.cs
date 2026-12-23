using System;
using VRageMath;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>
    /// A box of cells resized by a gizmo's handles, with the modifiers held (<see cref="GizmoModifiers"/>): Shift keeps
    /// its proportions, Alt resizes it about its centre, and Alt on its centre moves the faces the handles point to.
    /// </summary>
    static class BoxDrag
    {
        /// <summary>
        /// The box's corners after its <paramref name="dragged"/> corner has gone <paramref name="offset"/> cells, the
        /// other corner <paramref name="kept"/> where nothing moves it.
        /// </summary>
        public static void Resize(Vector3I kept, Vector3I dragged, Vector3I offset, GizmoModifiers modifiers,
            out Vector3I newKept, out Vector3I newDragged)
        {
            bool proportional = (modifiers & GizmoModifiers.Constrain) != 0;
            bool centred = (modifiers & GizmoModifiers.Centre) != 0;
            if (!proportional && !centred)
            {
                newKept = kept;
                newDragged = dragged + offset;
                return;
            }

            // Which way the dragged corner is from the kept one along each axis; a box one cell thick takes the way
            // it is dragged.
            var sign = new Vector3I(Sign(dragged.X - kept.X, offset.X), Sign(dragged.Y - kept.Y, offset.Y),
                Sign(dragged.Z - kept.Z, offset.Z));
            Vector3I extent = Vector3I.Abs(dragged - kept) + Vector3I.One;
            int both = centred ? 2 : 1;
            Vector3I grown = extent + offset * sign * both;

            Vector3I size;
            if (proportional)
            {
                // Every way scales as the way dragged furthest, for its size.
                double scale = 1;
                double furthest = 0;
                for (int axis = 0; axis < 3; axis++)
                {
                    if (offset[axis] == 0)
                        continue;
                    double ratio = (double)grown[axis] / extent[axis];
                    if (Math.Abs(ratio - 1) > furthest)
                    {
                        furthest = Math.Abs(ratio - 1);
                        scale = ratio;
                    }
                }
                size = new Vector3I(Scaled(extent.X, scale), Scaled(extent.Y, scale), Scaled(extent.Z, scale));
            }
            else
                size = Vector3I.Max(grown, Vector3I.One);

            if (!centred)
            {
                newKept = kept;
                newDragged = kept + sign * (size - Vector3I.One);
                return;
            }
            // About the centre a size changes by twos, so both ends move alike.
            for (int axis = 0; axis < 3; axis++)
                if ((size[axis] - extent[axis]) % 2 != 0)
                    size[axis] += 1;
            Vector3I twice = kept + dragged;
            Vector3I reach = sign * (size - Vector3I.One);
            newKept = Half(twice - reach);
            newDragged = Half(twice + reach);
        }

        /// <summary>
        /// From the box's centre, the faces on the <paramref name="facing"/> side of each axis the drag goes along move
        /// <paramref name="offset"/> cells, no further than the face across; the box as a kept and a dragged corner.
        /// </summary>
        public static void MoveFaces(Vector3I min, Vector3I max, Vector3I offset, Vector3I facing, out Vector3I kept,
            out Vector3I dragged)
        {
            kept = min;
            dragged = max;
            for (int axis = 0; axis < 3; axis++)
            {
                if (offset[axis] == 0)
                    continue;
                if (facing[axis] > 0)
                    dragged[axis] = Math.Max(min[axis], max[axis] + offset[axis]);
                else
                {
                    kept[axis] = max[axis];
                    dragged[axis] = Math.Min(max[axis], min[axis] + offset[axis]);
                }
            }
        }

        static int Sign(int difference, int drag)
        {
            if (difference != 0)
                return difference > 0 ? 1 : -1;
            return drag >= 0 ? 1 : -1;
        }

        static int Scaled(int extent, double scale)
        {
            return Math.Max(1, (int)Math.Round(extent * scale));
        }

        static Vector3I Half(Vector3I twice)
        {
            return new Vector3I(twice.X / 2, twice.Y / 2, twice.Z / 2);
        }
    }
}
