using System;
using VRageMath;

namespace BuildersToolkit.Client.Editing
{
    /// <summary>
    /// The selection's colours, shared by every highlight: the first corner blue, the second red, the selection box's
    /// walls cycling between the two and the selected blocks' highlight purple, or cycling too with
    /// <see cref="UserSettings.MultiColorHighlight"/> (a highlight cannot change colour cheaply, see
    /// BlockHighlight.Recolor).
    /// </summary>
    public static class SelectionColors
    {
        public static readonly Color First = new Color(70, 140, 255);
        public static readonly Color Second = new Color(255, 70, 70);
        /// <summary>The selected blocks' highlight: the two corners' colours together.</summary>
        public static readonly Color Selected = new Color(170, 80, 255);

        const double CYCLE_SECONDS = 4.0;

        public static Color Cycle()
        {
            double t = DateTime.UtcNow.TimeOfDay.TotalSeconds / CYCLE_SECONDS;
            float blend = (float)(0.5 - 0.5 * Math.Cos(t * 2.0 * Math.PI));
            return Color.Lerp(First, Second, blend);
        }
    }
}
