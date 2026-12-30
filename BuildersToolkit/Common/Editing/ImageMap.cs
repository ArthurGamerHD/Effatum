using System;
using VRageMath;

namespace BuildersToolkit.Common.Editing
{
    /// <summary>A picture to paint with: RGBA8, rows top to bottom. It is not changed once made.</summary>
    public sealed class ImageMap
    {
        public readonly int Width;
        public readonly int Height;
        public readonly byte[] Pixels;

        public ImageMap(int width, int height, byte[] pixels)
        {
            Width = width;
            Height = height;
            Pixels = pixels;
        }

        public float Aspect => (float)Width / Height;

        /// <summary>The pixel at a place in the picture, each 0 up to 1, from its top left.</summary>
        public Color At(float u, float v)
        {
            return Pixel(Math.Min(Width - 1, (int)(u * Width)), Math.Min(Height - 1, (int)(v * Height)));
        }

        Color Pixel(int x, int y)
        {
            int i = (y * Width + x) * 4;
            return new Color(Pixels[i], Pixels[i + 1], Pixels[i + 2], Pixels[i + 3]);
        }

        /// <summary>The picture in at most that many pixels, each the average of those it stands for.</summary>
        public ImageMap Reduce(int width, int height)
        {
            width = Math.Max(1, Math.Min(Width, width));
            height = Math.Max(1, Math.Min(Height, height));
            if (width == Width && height == Height)
                return this;
            var pixels = new byte[width * height * 4];
            for (int y = 0; y < height; y++)
            {
                int top = (int)((long)y * Height / height), bottom = (int)((y + 1L) * Height / height);
                for (int x = 0; x < width; x++)
                {
                    int left = (int)((long)x * Width / width), right = (int)((x + 1L) * Width / width);
                    Average(left, top, right, bottom, pixels, (y * width + x) * 4);
                }
            }
            return new ImageMap(width, height, pixels);
        }

        void Average(int left, int top, int right, int bottom, byte[] to, int at)
        {
            long r = 0, g = 0, b = 0, a = 0;
            for (int y = top; y < bottom; y++)
            for (int x = left; x < right; x++)
            {
                int i = (y * Width + x) * 4;
                // The colour of a clear pixel must not show in its neighbours.
                int alpha = Pixels[i + 3];
                r += Pixels[i] * alpha;
                g += Pixels[i + 1] * alpha;
                b += Pixels[i + 2] * alpha;
                a += alpha;
            }
            if (a == 0)
                return;
            int count = (right - left) * (bottom - top);
            to[at] = (byte)((r + a / 2) / a);
            to[at + 1] = (byte)((g + a / 2) / a);
            to[at + 2] = (byte)((b + a / 2) / a);
            to[at + 3] = (byte)((a + count / 2) / count);
        }

        /// <summary>The whole picture in the middle of one of that size, clear around it.</summary>
        public PatternImage Preview(int width, int height)
        {
            float scale = Math.Min((float)width / Width, (float)height / Height);
            int shownWidth = Math.Max(1, (int)(Width * scale)), shownHeight = Math.Max(1, (int)(Height * scale));
            ImageMap shown = Reduce(shownWidth, shownHeight);
            int left = (width - shownWidth) / 2, top = (height - shownHeight) / 2;
            var colors = new Color[width * height];
            for (int i = 0; i < colors.Length; i++)
                colors[i] = Color.Transparent;
            for (int y = 0; y < shownHeight; y++)
            for (int x = 0; x < shownWidth; x++)
                colors[left + x + (top + y) * width] =
                    shown.At((x + 0.5f) / shownWidth, (y + 0.5f) / shownHeight);
            return new PatternImage(width, height, colors);
        }
    }
}
