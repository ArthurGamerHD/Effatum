using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using VRageMath;

namespace Effatum.ShapeTests
{
    /// <summary>
    /// Pictures of a run, looking down the shape's axis, 8 samples a cell. The slice through the middle layer: grey
    /// where blocks fill the shape, red where they fill outside it, blue where they leave it empty, cell lines darker.
    /// The relief: the blocks' upper surface lit from the top left, so spikes and pyramids stand out, spikes marked
    /// red; the cut: the same of the lower half; the side: from +X, the axis up.
    /// </summary>
    public static class ShapeImages
    {
        const int F = 8;

        public static void Write(ShapeRun run, string directory, string name, int scale = 0)
        {
            // About 400 pixels across.
            if (scale <= 0)
                scale = Math.Max(2, 400 / (F * Math.Max(run.Box.X, Math.Max(run.Box.Y, run.Box.Z))));
            Directory.CreateDirectory(directory);
            WriteSlice(run, Path.Combine(directory, name + ".slice.png"), run.Box.Y / 2, scale);
            WriteRelief(run, Path.Combine(directory, name + ".relief.png"), scale, run.Box.Y);
            // The lower half seen from its cut: a hollow's inner surface, a torus's or tube's hole.
            if (run.Box.Y > 2)
            {
                WriteRelief(run, Path.Combine(directory, name + ".cut.png"), scale, run.Box.Y / 2);
                WriteSide(run, Path.Combine(directory, name + ".side.png"), scale);
            }
        }

        public static void WriteSlice(ShapeRun run, string path, int layer, int scale)
        {
            Vector3I box = run.Box;
            int w = box.X * F * scale, h = box.Z * F * scale;
            var rgb = new byte[w * h * 3];
            double y = layer + (F / 2 - 0.5) / F - 0.5;
            for (int sz = 0; sz < box.Z * F; sz++)
            for (int sx = 0; sx < box.X * F; sx++)
            {
                double x = (sx + 0.5) / F - 0.5, z = (sz + 0.5) / F - 0.5;
                bool filled = run.Filled(x, y, z), inside = run.Inside(x, y, z);
                byte r, g, b;
                if (filled && inside) { r = 170; g = 170; b = 170; }
                else if (filled) { r = 230; g = 40; b = 40; }
                else if (inside) { r = 40; g = 90; b = 230; }
                else { r = 20; g = 20; b = 20; }
                for (int j = 0; j < scale; j++)
                for (int i = 0; i < scale; i++)
                {
                    int px = sx * scale + i, pz = sz * scale + j;
                    bool line = px % (F * scale) == 0 || pz % (F * scale) == 0;
                    int o = (pz * w + px) * 3;
                    rgb[o] = line ? (byte)(r * 0.7) : r;
                    rgb[o + 1] = line ? (byte)(g * 0.7) : g;
                    rgb[o + 2] = line ? (byte)(b * 0.7) : b;
                }
            }
            WritePng(path, w, h, rgb);
        }

        public static void WriteRelief(ShapeRun run, string path, int scale, int layers)
        {
            Vector3I box = run.Box;
            Render(run, path, scale, box.X * F, box.Z * F, layers * F,
                (u, v, d) => new Vector3D(u, layers * F - 1 - d, v), p => new Vector2I(p.X, p.Z) * F / 2);
        }

        // From +X, up the image along the shape's axis: the side, where a round shape's bands meet.
        public static void WriteSide(ShapeRun run, string path, int scale)
        {
            Vector3I box = run.Box;
            Render(run, path, scale, box.Z * F, box.Y * F, box.X * F,
                (u, v, d) => new Vector3D(box.X * F - 1 - d, box.Y * F - 1 - v, u),
                p => new Vector2I(p.Z * F / 2, (box.Y * 2 - p.Y) * F / 2));
        }

        // A height map lit from the top left: for each pixel (u, v) of the picture the first filled sample along d,
        // spikes (half-cell lattice points) marked red where they show.
        static void Render(ShapeRun run, string path, int scale, int n, int m, int depth,
            Func<int, int, int, Vector3D> sample, Func<Vector3I, Vector2I> mark)
        {
            var near = new int[n, m];
            for (int v = 0; v < m; v++)
            for (int u = 0; u < n; u++)
            {
                near[u, v] = -1;
                for (int d = 0; d < depth; d++)
                {
                    Vector3D at = sample(u, v, d);
                    if (run.Filled((at.X + 0.5) / F - 0.5, (at.Y + 0.5) / F - 0.5, (at.Z + 0.5) / F - 0.5))
                    {
                        near[u, v] = depth - d;
                        break;
                    }
                }
            }
            int w = n * scale, h = m * scale;
            var rgb = new byte[w * h * 3];
            var light = Vector3D.Normalize(new Vector3D(-0.6, 0.7, -0.4));
            for (int v = 0; v < m; v++)
            for (int u = 0; u < n; u++)
            {
                byte r = 10, g = 10, b = 30;
                if (near[u, v] >= 0)
                {
                    double du = (near[Math.Min(n - 1, u + 1), v] - near[Math.Max(0, u - 1), v]) * 0.5;
                    double dv = (near[u, Math.Min(m - 1, v + 1)] - near[u, Math.Max(0, v - 1)]) * 0.5;
                    var normal = Vector3D.Normalize(new Vector3D(-du, 1, -dv));
                    double tone = 0.25 + 0.75 * Math.Max(0, Vector3D.Dot(normal, light));
                    double height = near[u, v] / (double)depth;
                    r = (byte)(255 * tone * (0.6 + 0.4 * height));
                    g = (byte)(255 * tone * 0.85);
                    b = (byte)(255 * tone * (1 - 0.4 * height));
                }
                for (int j = 0; j < scale; j++)
                for (int i = 0; i < scale; i++)
                {
                    int o = ((v * scale + j) * w + u * scale + i) * 3;
                    rgb[o] = r;
                    rgb[o + 1] = g;
                    rgb[o + 2] = b;
                }
            }
            foreach (Vector3I point in run.SpikePoints)
            {
                Vector2I at = mark(point);
                // Only where the point is on the surface seen.
                Vector2I sampleAt = new Vector2I(Math.Min(n - 1, at.X), Math.Min(m - 1, at.Y));
                if (near[sampleAt.X, sampleAt.Y] < 0)
                    continue;
                int cx = at.X * scale, cy = at.Y * scale;
                for (int j = -3; j <= 3; j++)
                for (int i = -3; i <= 3; i++)
                {
                    int px = cx + i, py = cy + j;
                    if (px < 0 || py < 0 || px >= w || py >= h || Math.Abs(i) + Math.Abs(j) > 4)
                        continue;
                    int o = (py * w + px) * 3;
                    rgb[o] = 255;
                    rgb[o + 1] = 0;
                    rgb[o + 2] = 0;
                }
            }
            WritePng(path, w, h, rgb);
        }

        static void WritePng(string path, int w, int h, byte[] rgb)
        {
            using var file = new MemoryStream();
            file.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            var header = new byte[13];
            BigEndian(header, 0, w);
            BigEndian(header, 4, h);
            header[8] = 8;
            header[9] = 2;
            Chunk(file, "IHDR", header);
            using var raw = new MemoryStream();
            for (int y = 0; y < h; y++)
            {
                raw.WriteByte(0);
                raw.Write(rgb, y * w * 3, w * 3);
            }
            using var packed = new MemoryStream();
            using (var zlib = new ZLibStream(packed, CompressionLevel.Optimal, true))
            {
                raw.Position = 0;
                raw.CopyTo(zlib);
            }
            Chunk(file, "IDAT", packed.ToArray());
            Chunk(file, "IEND", Array.Empty<byte>());
            File.WriteAllBytes(path, file.ToArray());
        }

        static void Chunk(Stream file, string type, byte[] data)
        {
            var length = new byte[4];
            BigEndian(length, 0, data.Length);
            file.Write(length);
            byte[] typed = Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
            file.Write(typed);
            var crc = new byte[4];
            BigEndian(crc, 0, (int)Crc(typed));
            file.Write(crc);
        }

        static void BigEndian(byte[] buffer, int at, int value)
        {
            buffer[at] = (byte)(value >> 24);
            buffer[at + 1] = (byte)(value >> 16);
            buffer[at + 2] = (byte)(value >> 8);
            buffer[at + 3] = (byte)value;
        }

        static uint Crc(byte[] data)
        {
            uint c = 0xFFFFFFFF;
            foreach (byte b in data)
            {
                c ^= b;
                for (int k = 0; k < 8; k++)
                    c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            }
            return ~c;
        }
    }
}
