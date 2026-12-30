using System;
using System.Collections.Generic;
using VRageMath;

namespace BuildersToolkit.Common.Editing
{
    /// <summary>How a gradient goes from one colour to the next.</summary>
    public enum GradientMethod
    {
        /// <summary>Evenly to the eye.</summary>
        Perceptual,
        /// <summary>As light mixes.</summary>
        Linear,
        /// <summary>By the colours' numbers, as old painting programs.</summary>
        Classic,
        /// <summary>As Classic, slow at each colour.</summary>
        Smooth,
        /// <summary>Bands of one colour each.</summary>
        Stripes
    }

    public enum NoiseKind
    {
        /// <summary>Soft patches.</summary>
        Smooth,
        /// <summary>Round patches around scattered points.</summary>
        Cells,
        /// <summary>Every block by itself.</summary>
        White
    }

    /// <summary>
    /// What the editor's painting operations work out for each place of a selection: between which colours of a
    /// gradient, and noise. Every machine gets the same numbers.
    /// </summary>
    public static class RegionPaint
    {
        public static float Progress(float t, GradientMethod method, int steps)
        {
            switch (method)
            {
                case GradientMethod.Smooth:
                    return t * t * (3f - 2f * t);
                case GradientMethod.Stripes:
                    if (steps < 2)
                        return 0f;
                    return Math.Min(steps - 1, (int)(t * steps)) / (float)(steps - 1);
                default:
                    return t;
            }
        }

        /// <summary>Where along a gradient of several colours a place is: between which two, and how far.</summary>
        /// <param name="positions">Where each colour lies, 0 to 1, rising; two at least.</param>
        /// <param name="index">The first of the two colours.</param>
        /// <param name="amount">How much of the second, 0 to 1.</param>
        public static void Locate(IReadOnlyList<float> positions, float t, GradientMethod method, int steps,
            out int index, out float amount)
        {
            if (method == GradientMethod.Stripes)
                t = Progress(t, method, steps);
            int last = positions.Count - 1;
            index = 0;
            while (index < last - 1 && positions[index + 1] <= t)
                index++;
            float from = positions[index], to = positions[index + 1];
            amount = t >= to ? 1f : t <= from ? 0f : (t - from) / (to - from);
            if (method == GradientMethod.Smooth)
                amount = Progress(amount, method, steps);
        }

        /// <summary>Noise at a place, 0 to 1 (not evenly spread: see <see cref="Ranks"/>).</summary>
        /// <param name="scale">How large the patches are, in cells.</param>
        /// <param name="octaves">Finer noise added to the first, each half as large and as strong.</param>
        public static float Noise(Vector3 point, NoiseKind kind, float scale, int octaves, int seed)
        {
            if (kind == NoiseKind.White)
                return Hash(Floor(point.X * 2f), Floor(point.Y * 2f), Floor(point.Z * 2f), seed);
            float sum = 0f, weight = 1f, total = 0f;
            for (int i = 0; i < octaves; i++)
            {
                Vector3 at = point / Math.Max(scale, 0.01f);
                sum += weight * (kind == NoiseKind.Cells ? CellNoise(at, seed + i) : ValueNoise(at, seed + i));
                total += weight;
                weight *= 0.5f;
                scale *= 0.5f;
            }
            return total > 0f ? sum / total : 0f;
        }

        /// <summary>
        /// Each value's place among all of them, 0 to 1: under 0.3 are exactly the lowest 30% of the blocks, whatever
        /// the noise.
        /// </summary>
        public static float[] Ranks(float[] values)
        {
            var order = new int[values.Length];
            for (int i = 0; i < order.Length; i++)
                order[i] = i;
            Array.Sort(order, (a, b) =>
            {
                int byValue = values[a].CompareTo(values[b]);
                return byValue != 0 ? byValue : a.CompareTo(b);
            });
            var ranks = new float[values.Length];
            for (int i = 0; i < order.Length; i++)
                ranks[order[i]] = (i + 0.5f) / order.Length;
            return ranks;
        }

        static float ValueNoise(Vector3 p, int seed)
        {
            int x = Floor(p.X), y = Floor(p.Y), z = Floor(p.Z);
            float fx = Ease(p.X - x), fy = Ease(p.Y - y), fz = Ease(p.Z - z);
            float low = Mix(Mix(Hash(x, y, z, seed), Hash(x + 1, y, z, seed), fx),
                Mix(Hash(x, y + 1, z, seed), Hash(x + 1, y + 1, z, seed), fx), fy);
            float high = Mix(Mix(Hash(x, y, z + 1, seed), Hash(x + 1, y, z + 1, seed), fx),
                Mix(Hash(x, y + 1, z + 1, seed), Hash(x + 1, y + 1, z + 1, seed), fx), fy);
            return Mix(low, high, fz);
        }

        // The distance to the nearest of one scattered point per unit cube.
        static float CellNoise(Vector3 p, int seed)
        {
            int x = Floor(p.X), y = Floor(p.Y), z = Floor(p.Z);
            float nearest = float.MaxValue;
            for (int i = x - 1; i <= x + 1; i++)
            for (int j = y - 1; j <= y + 1; j++)
            for (int k = z - 1; k <= z + 1; k++)
            {
                var at = new Vector3(i + Hash(i, j, k, seed), j + Hash(i, j, k, seed + 7919),
                    k + Hash(i, j, k, seed + 15485863));
                nearest = Math.Min(nearest, Vector3.DistanceSquared(at, p));
            }
            return Clamp((float)Math.Sqrt(nearest));
        }

        /// <summary>A number from 0 up to 1 that looks random, always the same for the same input.</summary>
        public static float Hash(int x, int y, int z, int seed)
        {
            unchecked
            {
                uint h = (uint)seed * 0x9E3779B1u;
                h = (h ^ (uint)x) * 0x85EBCA77u;
                h = (h ^ (h >> 15) ^ (uint)y) * 0xC2B2AE3Du;
                h = (h ^ (h >> 13) ^ (uint)z) * 0x27D4EB2Fu;
                h ^= h >> 16;
                h *= 0x85EBCA77u;
                h ^= h >> 13;
                return (h >> 8) / 16777216f;
            }
        }

        static int Floor(float value)
        {
            return (int)Math.Floor(value);
        }

        static float Ease(float t)
        {
            return t * t * (3f - 2f * t);
        }

        static float Mix(float a, float b, float t)
        {
            return a + (b - a) * t;
        }

        static float Clamp(float value)
        {
            return Math.Max(0f, Math.Min(1f, value));
        }
    }
}
