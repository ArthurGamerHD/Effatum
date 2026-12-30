using System;
using System.Collections.Generic;
using VRageMath;

namespace BuildersToolkit.Common.Editing
{
    /// <summary>A colour of a <see cref="ColorRamp"/> and where along it it lies, 0 to 1.</summary>
    public struct ColorStop
    {
        public readonly float Position;
        public readonly Color Color;

        public ColorStop(float position, Color color)
        {
            Position = position;
            Color = color;
        }
    }

    /// <summary>
    /// The colours of a gradient, in order along it. It never changes: each edit gives a new one, so whoever shows it
    /// sees by reference that it did.
    /// </summary>
    public sealed class ColorRamp
    {
        public const int MIN_STOPS = 2;
        public const int MAX_STOPS = 16;

        readonly ColorStop[] _stops;
        readonly float[] _positions;

        /// <param name="stops">In order of their positions, <see cref="MIN_STOPS"/> at least.</param>
        public ColorRamp(params ColorStop[] stops)
        {
            _stops = stops;
            _positions = new float[stops.Length];
            for (int i = 0; i < stops.Length; i++)
                _positions[i] = stops[i].Position;
        }

        public int Count => _stops.Length;

        public ColorStop this[int index] => _stops[index];

        /// <summary>The colour at <paramref name="t"/>, 0 to 1, as the server paints it.</summary>
        public Color At(float t, GradientMethod method, int steps)
        {
            int index;
            float amount;
            RegionPaint.Locate(_positions, t, method, steps, out index, out amount);
            return ColorBlending.Mix(_stops[index].Color, _stops[index + 1].Color, amount, method);
        }

        /// <param name="moved">The stop's index after it, as it may pass others.</param>
        public ColorRamp Move(int index, float position, out int moved)
        {
            position = MathHelper.Clamp(position, 0f, 1f);
            var stops = new List<ColorStop>(_stops);
            stops.RemoveAt(index);
            // Among stops at the same place it keeps its side.
            moved = 0;
            while (moved < stops.Count && (stops[moved].Position < position ||
                                           stops[moved].Position == position && moved < index))
                moved++;
            stops.Insert(moved, new ColorStop(position, _stops[index].Color));
            return new ColorRamp(stops.ToArray());
        }

        public ColorRamp Paint(int index, Color color)
        {
            var stops = (ColorStop[])_stops.Clone();
            stops[index] = new ColorStop(stops[index].Position, color);
            return new ColorRamp(stops);
        }

        /// <summary>A stop of the colour the ramp has there already, so nothing looks different until it is edited.</summary>
        public ColorRamp Add(float position, GradientMethod method, out int index)
        {
            if (method == GradientMethod.Stripes)
                method = GradientMethod.Classic;
            position = MathHelper.Clamp(position, 0f, 1f);
            var stops = new List<ColorStop>(_stops);
            index = 0;
            while (index < stops.Count && stops[index].Position <= position)
                index++;
            stops.Insert(index, new ColorStop(position, At(position, method, 0)));
            return new ColorRamp(stops.ToArray());
        }

        public ColorRamp Remove(int index)
        {
            var stops = new List<ColorStop>(_stops);
            stops.RemoveAt(index);
            return new ColorRamp(stops.ToArray());
        }

        public ColorRamp Reverse()
        {
            var stops = new ColorStop[_stops.Length];
            for (int i = 0; i < stops.Length; i++)
            {
                ColorStop stop = _stops[_stops.Length - 1 - i];
                stops[i] = new ColorStop(1f - stop.Position, stop.Color);
            }
            return new ColorRamp(stops);
        }

        /// <summary>The middle of the widest gap between two stops.</summary>
        public float WidestGap()
        {
            int widest = 0;
            for (int i = 1; i < _positions.Length - 1; i++)
                if (_positions[i + 1] - _positions[i] > _positions[widest + 1] - _positions[widest])
                    widest = i;
            return (_positions[widest] + _positions[widest + 1]) * 0.5f;
        }
    }
}
