using VRage.Game;
using VRageMath;

namespace BuildersToolkit.Common.Editing
{
    /// <summary>Between the colours a player sees and the masks the game paints blocks with.</summary>
    public static class PaintColors
    {
        public static Vector3 ToMask(Color color)
        {
            return MyColorPickerConstants.HSVToHSVOffset(color.ColorToHSV());
        }

        public static Color ToColor(Vector3 colorMaskHsv)
        {
            return MyColorPickerConstants.HSVOffsetToHSV(colorMaskHsv).HSVtoColor();
        }

        /// <summary>From one mask to another through the colours seen: mixed by hue, red to blue would pass green.</summary>
        public static Vector3 Mix(Vector3 from, Vector3 to, float amount)
        {
            if (amount <= 0f)
                return from;
            return amount >= 1f ? to : ToMask(Color.Lerp(ToColor(from), ToColor(to), amount));
        }
    }
}
