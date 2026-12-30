using System;
using VRageMath;

namespace BuildersToolkit.Common.Editing
{
    /// <summary>How a colour goes over the one below, as in Photoshop.</summary>
    public enum BlendMode
    {
        Normal,
        Dissolve,
        Darken,
        Multiply,
        ColorBurn,
        LinearBurn,
        DarkerColor,
        Lighten,
        Screen,
        ColorDodge,
        LinearDodge,
        LighterColor,
        Overlay,
        SoftLight,
        HardLight,
        VividLight,
        LinearLight,
        PinLight,
        HardMix,
        Difference,
        Exclusion,
        Subtract,
        Divide,
        Hue,
        Saturation,
        Color,
        Luminosity
    }

    public static class ColorBlending
    {
        /// <summary>From one colour to another, by the way a gradient does it.</summary>
        public static Color Mix(Color from, Color to, float amount, GradientMethod method)
        {
            if (amount <= 0f)
                return from;
            if (amount >= 1f)
                return to;
            switch (method)
            {
                case GradientMethod.Perceptual:
                    return FromLinear(FromLab(Vector3.Lerp(ToLab(ToLinear(from)), ToLab(ToLinear(to)), amount)));
                case GradientMethod.Linear:
                    return FromLinear(Vector3.Lerp(ToLinear(from), ToLinear(to), amount));
                default:
                    return Color.Lerp(from, to, amount);
            }
        }

        /// <param name="chance">From 0 up to 1, for Dissolve: under the opacity, the colour covers the one below.</param>
        public static Color Blend(Color below, Color over, BlendMode mode, float opacity, float chance)
        {
            if (mode == BlendMode.Dissolve)
                return chance < opacity ? over : below;
            Vector3 b = below.ToVector3(), s = over.ToVector3();
            Vector3 blended = Blend(b, s, mode);
            return new Color(Clamp(Vector3.Lerp(b, blended, opacity)));
        }

        static Vector3 Blend(Vector3 b, Vector3 s, BlendMode mode)
        {
            switch (mode)
            {
                case BlendMode.Normal:
                    return s;
                case BlendMode.DarkerColor:
                    return Luminosity(s) < Luminosity(b) ? s : b;
                case BlendMode.LighterColor:
                    return Luminosity(s) > Luminosity(b) ? s : b;
                case BlendMode.Hue:
                    return WithLuminosity(WithSaturation(s, Saturation(b)), Luminosity(b));
                case BlendMode.Saturation:
                    return WithLuminosity(WithSaturation(b, Saturation(s)), Luminosity(b));
                case BlendMode.Color:
                    return WithLuminosity(s, Luminosity(b));
                case BlendMode.Luminosity:
                    return WithLuminosity(b, Luminosity(s));
                default:
                    return new Vector3(Channel(b.X, s.X, mode), Channel(b.Y, s.Y, mode), Channel(b.Z, s.Z, mode));
            }
        }

        static float Channel(float b, float s, BlendMode mode)
        {
            switch (mode)
            {
                case BlendMode.Darken:
                    return Math.Min(b, s);
                case BlendMode.Multiply:
                    return b * s;
                case BlendMode.ColorBurn:
                    return Burn(b, s);
                case BlendMode.LinearBurn:
                    return b + s - 1f;
                case BlendMode.Lighten:
                    return Math.Max(b, s);
                case BlendMode.Screen:
                    return b + s - b * s;
                case BlendMode.ColorDodge:
                    return Dodge(b, s);
                case BlendMode.LinearDodge:
                    return b + s;
                case BlendMode.Overlay:
                    return HardLight(s, b);
                case BlendMode.SoftLight:
                    if (s <= 0.5f)
                        return b - (1f - 2f * s) * b * (1f - b);
                    float lit = b <= 0.25f ? ((16f * b - 12f) * b + 4f) * b : (float)Math.Sqrt(b);
                    return b + (2f * s - 1f) * (lit - b);
                case BlendMode.HardLight:
                    return HardLight(b, s);
                case BlendMode.VividLight:
                    return s <= 0.5f ? Burn(b, 2f * s) : Dodge(b, 2f * s - 1f);
                case BlendMode.LinearLight:
                    return b + 2f * s - 1f;
                case BlendMode.PinLight:
                    return s <= 0.5f ? Math.Min(b, 2f * s) : Math.Max(b, 2f * s - 1f);
                case BlendMode.HardMix:
                    return b + s >= 0.999f ? 1f : 0f;
                case BlendMode.Difference:
                    return Math.Abs(b - s);
                case BlendMode.Exclusion:
                    return b + s - 2f * b * s;
                case BlendMode.Subtract:
                    return b - s;
                case BlendMode.Divide:
                    return b <= 0f ? 0f : s <= 0f ? 1f : Math.Min(1f, b / s);
                default:
                    return s;
            }
        }

        static float Burn(float b, float s)
        {
            return b >= 1f ? 1f : s <= 0f ? 0f : 1f - Math.Min(1f, (1f - b) / s);
        }

        static float Dodge(float b, float s)
        {
            return b <= 0f ? 0f : s >= 1f ? 1f : Math.Min(1f, b / (1f - s));
        }

        static float HardLight(float b, float s)
        {
            return s <= 0.5f ? 2f * b * s : 1f - 2f * (1f - b) * (1f - s);
        }

        static float Luminosity(Vector3 color)
        {
            return 0.3f * color.X + 0.59f * color.Y + 0.11f * color.Z;
        }

        static float Saturation(Vector3 color)
        {
            return color.Max() - color.Min();
        }

        static Vector3 WithSaturation(Vector3 color, float saturation)
        {
            float min = color.Min(), range = color.Max() - min;
            return range <= 0f ? Vector3.Zero : (color - min) * (saturation / range);
        }

        static Vector3 WithLuminosity(Vector3 color, float luminosity)
        {
            color += luminosity - Luminosity(color);
            // What leaves the range is drawn towards the grey as light.
            float min = color.Min(), max = color.Max();
            var grey = new Vector3(luminosity);
            if (min < 0f)
                color = grey + (color - grey) * (luminosity / (luminosity - min));
            if (max > 1f)
                color = grey + (color - grey) * ((1f - luminosity) / (max - luminosity));
            return color;
        }

        static Vector3 Clamp(Vector3 color)
        {
            return Vector3.Clamp(color, Vector3.Zero, Vector3.One);
        }

        static Vector3 ToLinear(Color color)
        {
            Vector3 c = color.ToVector3();
            return new Vector3(ToLinear(c.X), ToLinear(c.Y), ToLinear(c.Z));
        }

        static float ToLinear(float c)
        {
            return c <= 0.04045f ? c / 12.92f : (float)Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        static Color FromLinear(Vector3 c)
        {
            c = Clamp(c);
            return new Color(new Vector3(FromLinear(c.X), FromLinear(c.Y), FromLinear(c.Z)));
        }

        static float FromLinear(float c)
        {
            return c <= 0.0031308f ? c * 12.92f : (float)(1.055 * Math.Pow(c, 1.0 / 2.4) - 0.055);
        }

        // Oklab, Bjorn Ottosson.
        static Vector3 ToLab(Vector3 c)
        {
            double l = Math.Pow(0.4122214708 * c.X + 0.5363325363 * c.Y + 0.0514459929 * c.Z, 1.0 / 3.0);
            double m = Math.Pow(0.2119034982 * c.X + 0.6806995451 * c.Y + 0.1073969566 * c.Z, 1.0 / 3.0);
            double s = Math.Pow(0.0883024619 * c.X + 0.2817188376 * c.Y + 0.6299787005 * c.Z, 1.0 / 3.0);
            return new Vector3((float)(0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s),
                (float)(1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s),
                (float)(0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s));
        }

        static Vector3 FromLab(Vector3 c)
        {
            double l = c.X + 0.3963377774 * c.Y + 0.2158037573 * c.Z;
            double m = c.X - 0.1055613458 * c.Y - 0.0638541728 * c.Z;
            double s = c.X - 0.0894841775 * c.Y - 1.2914855480 * c.Z;
            l = l * l * l;
            m = m * m * m;
            s = s * s * s;
            return new Vector3((float)(4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s),
                (float)(-1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s),
                (float)(-0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s));
        }
    }
}
