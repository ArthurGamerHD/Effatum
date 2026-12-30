using System;
using Adk.Image;
using Adk.Image.Dds;
using VRageMath;

namespace BuildersToolkit.Client.Editor
{
    enum SkyboxPattern
    {
        None,
        Cross,
        Grid
    }

    enum SkyboxAxis
    {
        None,
        Gray,
        Colored
    }

    /// <summary>
    /// A drawn skybox: a plain background, with a pattern over it and the world axis each side faces named in its
    /// middle.
    /// </summary>
    struct SkyboxDesign : IEquatable<SkyboxDesign>
    {
        const int PLAIN_SIZE = 4;
        const int FACE_SIZE = 1024;
        // The lines are centred on the faces' edges, so the pattern runs on from one face to the next.
        const int SPACING = 64;
        const float LINE_HALF_WIDTH = 1f;
        const float CROSS_HALF_LENGTH = 11f;
        // How far the gray labels are from the background towards white, or black on a light one.
        const float LABEL_CONTRAST = 0.5f;

        // In the face's pixels: the labels' font size, and the room added after the sign.
        const float LABEL_SIZE = 150f;
        const float LABEL_SPACING = 4f;
        // The font's units: its em, and the signs' advances.
        const float FONT_EM = 1000f;
        const float PLUS_ADVANCE = 600f;
        const float MINUS_ADVANCE = 333f;

        static readonly Color Red = new Color(246, 98, 110);
        static readonly Color Green = new Color(149, 214, 84);
        static readonly Color Blue = new Color(98, 155, 247);

        // The outlines of the game's font (Space Engineers), in its units with Y up. Its glyph sheet is too small here.
        static readonly Vector2[] X =
        {
            new Vector2(24, 557), new Vector2(26, 670), new Vector2(145, 720), new Vector2(145, 591),
            new Vector2(319, 450), new Vector2(496, 588), new Vector2(495, 720), new Vector2(615, 670),
            new Vector2(614, 558), new Vector2(389, 364), new Vector2(616, 140), new Vector2(615, 0),
            new Vector2(495, 0), new Vector2(495, 108), new Vector2(319, 280), new Vector2(139, 111),
            new Vector2(137, 0), new Vector2(15, 0), new Vector2(15, 146), new Vector2(249, 364)
        };

        static readonly Vector2[] Y =
        {
            new Vector2(138, 720), new Vector2(140, 574), new Vector2(328, 406), new Vector2(513, 572),
            new Vector2(516, 720), new Vector2(622, 670), new Vector2(621, 542), new Vector2(380, 312),
            new Vector2(380, 0), new Vector2(278, 0), new Vector2(278, 312), new Vector2(32, 532),
            new Vector2(31, 670)
        };

        static readonly Vector2[] Z =
        {
            new Vector2(20, 97), new Vector2(472, 612), new Vector2(132, 612), new Vector2(32, 708),
            new Vector2(616, 708), new Vector2(615, 612), new Vector2(159, 96), new Vector2(508, 96),
            new Vector2(604, 0), new Vector2(20, 0)
        };

        static readonly Vector2[] Plus =
        {
            new Vector2(93, 299), new Vector2(258, 299), new Vector2(258, 464), new Vector2(342, 514),
            new Vector2(342, 299), new Vector2(557, 299), new Vector2(507, 215), new Vector2(342, 215),
            new Vector2(342, 50), new Vector2(258, 0), new Vector2(258, 215), new Vector2(43, 215)
        };

        static readonly Vector2[] Minus =
        {
            new Vector2(92, 302), new Vector2(292, 302), new Vector2(242, 212), new Vector2(42, 212)
        };

        public Color Background;
        public Color PatternColor;
        public SkyboxPattern Pattern;
        public SkyboxAxis Axis;
        public bool HasAmbient;
        public Color AmbientColor;

        public string Name => Hex(Background) + "-" + Hex(PatternColor) + "-" + (int)Pattern + (int)Axis +
                              (HasAmbient ? "-" + Hex(AmbientColor) : "");

        /// <summary>Names the world's own sky lit with <see cref="AmbientColor"/>.</summary>
        public string AmbientName => "original-" + Hex(AmbientColor);

        static string Hex(Color color)
        {
            return color.R.ToString("x2") + color.G.ToString("x2") + color.B.ToString("x2");
        }

        public bool Equals(SkyboxDesign other)
        {
            return HasSameSky(other) && HasAmbient == other.HasAmbient && AmbientColor == other.AmbientColor;
        }

        /// <summary>Whether <see cref="Encode"/> gives the same image for both.</summary>
        public bool HasSameSky(SkyboxDesign other)
        {
            return Background == other.Background && PatternColor == other.PatternColor && Pattern == other.Pattern &&
                   Axis == other.Axis;
        }

        /// <summary>The skybox as a DDS cube map. Takes a while with a pattern or labels: not for the game's thread.</summary>
        public byte[] Encode()
        {
            bool plain = Pattern == SkyboxPattern.None && Axis == SkyboxAxis.None;
            var side = new RawRgbaBitmap(plain ? PLAIN_SIZE : FACE_SIZE, plain ? PLAIN_SIZE : FACE_SIZE);
            DrawPattern(side);
            var faces = new RawRgbaBitmap[6];
            for (int i = 0; i < faces.Length; i++)
                faces[i] = side;
            if (Axis != SkyboxAxis.None)
            {
                // The game's shader mirrors Z (EnvAmbient.hlsli, ApplySkyboxOrientation): the cube map's +Z face, the
                // fifth, is seen towards the world's -Z.
                faces[0] = Labelled(side, X, true, Red);
                faces[1] = Labelled(side, X, false, Red);
                faces[2] = Labelled(side, Y, true, Green);
                faces[3] = Labelled(side, Y, false, Green);
                faces[4] = Labelled(side, Z, false, Blue);
                faces[5] = Labelled(side, Z, true, Blue);
            }
            return DdsEncoder.EncodeCubeMap(faces, new DdsEncodeOptions
            {
                Format = plain ? DdsOutputFormat.LegacyBgra8 : DdsOutputFormat.Bc7UnormSrgb
            });
        }

        /// <summary>The cube map that lights the world in place of the sky: <see cref="AmbientColor"/> from every side.</summary>
        public byte[] EncodeAmbient()
        {
            var side = new RawRgbaBitmap(PLAIN_SIZE, PLAIN_SIZE);
            for (int y = 0; y < side.Height; y++)
                for (int x = 0; x < side.Width; x++)
                    side.SetPixel(x, y, AmbientColor.R, AmbientColor.G, AmbientColor.B, 255);
            return DdsEncoder.EncodeCubeMap(new[] { side, side, side, side, side, side },
                new DdsEncodeOptions { Format = DdsOutputFormat.LegacyBgra8 });
        }

        void DrawPattern(RawRgbaBitmap face)
        {
            Color line = PatternColor;
            for (int y = 0; y < face.Height; y++)
                for (int x = 0; x < face.Width; x++)
                {
                    Color color = IsPattern(ToLine(x), ToLine(y)) ? line : Background;
                    face.SetPixel(x, y, color.R, color.G, color.B, 255);
                }
        }

        bool IsPattern(float toColumn, float toRow)
        {
            float near = Math.Min(toColumn, toRow);
            switch (Pattern)
            {
                case SkyboxPattern.Grid:
                    return near < LINE_HALF_WIDTH;
                case SkyboxPattern.Cross:
                    return near < LINE_HALF_WIDTH && Math.Max(toColumn, toRow) < CROSS_HALF_LENGTH;
                default:
                    return false;
            }
        }

        static float ToLine(int pixel)
        {
            float place = (pixel + 0.5f) % SPACING;
            return Math.Min(place, SPACING - place);
        }

        float Brightness => 0.299f * Background.R + 0.587f * Background.G + 0.114f * Background.B;

        static Color Mix(Color from, Color to, float amount)
        {
            return new Color(Mix(from.R, to.R, amount), Mix(from.G, to.G, amount), Mix(from.B, to.B, amount));
        }

        static int Mix(int from, int to, float amount)
        {
            return (int)Math.Round(from + (to - from) * amount);
        }

        RawRgbaBitmap Labelled(RawRgbaBitmap side, Vector2[] letter, bool positive, Color color)
        {
            if (Axis == SkyboxAxis.Gray)
            {
                int gray = (int)Brightness;
                color = Mix(new Color(gray, gray, gray), PatternColor, LABEL_CONTRAST);
            }
            var face = new RawRgbaBitmap(side.Width, side.Height);
            Buffer.BlockCopy(side.Pixels, 0, face.Pixels, 0, side.Pixels.Length);

            Vector2[] sign = Place(positive ? Plus : Minus, 0f);
            letter = Place(letter, (positive ? PLUS_ADVANCE : MINUS_ADVANCE) * LABEL_SIZE / FONT_EM + LABEL_SPACING);
            var min = new Vector2(float.MaxValue);
            var max = new Vector2(float.MinValue);
            Bound(sign, ref min, ref max);
            Bound(letter, ref min, ref max);
            Vector2 toMiddle = new Vector2(FACE_SIZE * 0.5f) - (min + max) * 0.5f;
            Fill(face, sign, toMiddle, color);
            Fill(face, letter, toMiddle, color);
            return face;
        }

        // From the font's units to the face's pixels, whose Y goes down.
        static Vector2[] Place(Vector2[] outline, float right)
        {
            const float SCALE = LABEL_SIZE / FONT_EM;
            var placed = new Vector2[outline.Length];
            for (int i = 0; i < outline.Length; i++)
                placed[i] = new Vector2(outline[i].X * SCALE + right, -outline[i].Y * SCALE);
            return placed;
        }

        static void Bound(Vector2[] outline, ref Vector2 min, ref Vector2 max)
        {
            foreach (Vector2 corner in outline)
            {
                min = Vector2.Min(min, corner);
                max = Vector2.Max(max, corner);
            }
        }

        static void Fill(RawRgbaBitmap face, Vector2[] outline, Vector2 offset, Color color)
        {
            var min = new Vector2(float.MaxValue);
            var max = new Vector2(float.MinValue);
            Bound(outline, ref min, ref max);
            min += offset;
            max += offset;
            for (int y = (int)min.Y - 1; y <= (int)max.Y + 1; y++)
                for (int x = (int)min.X - 1; x <= (int)max.X + 1; x++)
                {
                    float cover = Cover(outline, new Vector2(x + 0.5f, y + 0.5f) - offset);
                    if (cover <= 0f)
                        continue;
                    int pixel = y * face.Stride + x * 4;
                    face.Pixels[pixel] = (byte)Mix(face.Pixels[pixel], color.R, cover);
                    face.Pixels[pixel + 1] = (byte)Mix(face.Pixels[pixel + 1], color.G, cover);
                    face.Pixels[pixel + 2] = (byte)Mix(face.Pixels[pixel + 2], color.B, cover);
                }
        }

        // How much of the pixel around the point the outline covers, by the distance to its nearest edge.
        static float Cover(Vector2[] outline, Vector2 point)
        {
            float nearest = float.MaxValue;
            bool inside = false;
            Vector2 from = outline[outline.Length - 1];
            foreach (Vector2 to in outline)
            {
                Vector2 along = to - from;
                float place = MathHelper.Clamp(Vector2.Dot(point - from, along) / along.LengthSquared(), 0f, 1f);
                nearest = Math.Min(nearest, Vector2.Distance(point, from + along * place));
                if (from.Y > point.Y != to.Y > point.Y &&
                    point.X < from.X + along.X * (point.Y - from.Y) / along.Y)
                    inside = !inside;
                from = to;
            }
            return MathHelper.Clamp(0.5f + (inside ? nearest : -nearest), 0f, 1f);
        }
    }
}
