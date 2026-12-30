using System;
using VRageMath;

namespace BuildersToolkit.Common.Editing
{
    /// <summary>A small picture in squares of one colour, rows top to bottom. It is not changed once made.</summary>
    public sealed class PatternImage
    {
        public readonly int Width;
        public readonly int Height;
        readonly Color[] _colors;

        public PatternImage(int width, int height, Color[] colors)
        {
            Width = width;
            Height = height;
            _colors = colors;
        }

        public Color this[int x, int y] => _colors[x + Width * y];
    }

    /// <summary>The Noise operation's settings, for a picture of what they make.</summary>
    public struct NoiseSettings : IEquatable<NoiseSettings>
    {
        public const int WIDTH = 64;
        public const int HEIGHT = 32;

        public NoiseKind Kind;
        public float Scale;
        public int Octaves;
        public int Seed;
        public float Coverage;
        public bool Mix;
        public Color Color;
        public Color Other;

        public bool Equals(NoiseSettings other)
        {
            return Kind == other.Kind && Scale == other.Scale && Octaves == other.Octaves && Seed == other.Seed &&
                   Coverage == other.Coverage && Mix == other.Mix && Color == other.Color && Other == other.Other;
        }

        public override bool Equals(object obj)
        {
            return obj is NoiseSettings && Equals((NoiseSettings)obj);
        }

        public override int GetHashCode()
        {
            return Seed ^ Color.GetHashCode() ^ Other.GetHashCode();
        }

        /// <summary>A flat piece of the noise, a square per block.</summary>
        public PatternImage Draw()
        {
            var noise = new float[WIDTH * HEIGHT];
            for (int i = 0; i < noise.Length; i++)
                noise[i] = RegionPaint.Noise(new Vector3(i % WIDTH, HEIGHT - 1 - i / WIDTH, 0f), Kind, Scale, Octaves,
                    Seed);
            float[] ranks = RegionPaint.Ranks(noise);
            var colors = new Color[noise.Length];
            for (int i = 0; i < colors.Length; i++)
                colors[i] = Mix ? Color.Lerp(Color, Other, ranks[i]) : ranks[i] < Coverage ? Color : Other;
            return new PatternImage(WIDTH, HEIGHT, colors);
        }
    }
}
