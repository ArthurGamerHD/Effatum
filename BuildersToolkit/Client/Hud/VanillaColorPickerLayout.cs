using Sandbox.ModAPI;
using VRageMath;

namespace BuildersToolkit.Client.Hud
{
    /// <summary>
    /// Where the vanilla colour picker screen (MyGuiScreenColorPicker, the COLOR_PICKER key) draws its palette,
    /// recomputed from the constants it lays its swatches out with (mods cannot read the live screen). Normalized
    /// GUI space as <see cref="VanillaToolbarLayout"/>, converted to pixels last.
    /// </summary>
    public static class VanillaColorPickerLayout
    {
        /// <summary>The name the game gives the open screen (its GetFriendlyName), as IMyGui.ActiveGamePlayScreen.</summary>
        public const string SCREEN_NAME = "ColorPick";

        public const int SWATCH_COUNT = 14;
        const int COLUMNS = 7;

        // The screen is centered at (max mouse x - its width / 2 + HIDDEN_PART_RIGHT, 0.5); each swatch is a
        // centered panel offset from that by FIRST + (column, row) * STEP.
        static readonly Vector2 ScreenSize = new Vector2(0.37f, 1.2f);
        const float HIDDEN_PART_RIGHT = 0.04f;
        static readonly Vector2 First = new Vector2(-0.1325f, -0.375f);
        static readonly Vector2 Step = new Vector2(0.038f, 0.035f);
        static readonly Vector2 SwatchSize = new Vector2(0.034f, 0.03f);

        public static bool IsOpen => MyAPIGateway.Gui != null && MyAPIGateway.Gui.ActiveGamePlayScreen == SCREEN_NAME;

        /// <summary>The pixel rectangle of the whole screen (its right part runs off the window). False when closed.</summary>
        public static bool TryGetScreen(out RectangleF screen)
        {
            screen = default(RectangleF);
            Vector2 center;
            if (!TryGetCenter(out center))
                return false;
            Vector2 size = MyScreenSpace.NormalizedSizeToPixels(ScreenSize);
            screen = new RectangleF(MyScreenSpace.NormalizedToPixels(center) - size / 2f, size);
            return true;
        }

        /// <summary>The pixel rectangles of the palette's swatches, slot 0 to 13. False when the screen is closed.</summary>
        public static bool TryGetSwatches(RectangleF[] swatches)
        {
            Vector2 center;
            if (!TryGetCenter(out center))
                return false;
            Vector2 size = MyScreenSpace.NormalizedSizeToPixels(SwatchSize);
            for (int i = 0; i < swatches.Length && i < SWATCH_COUNT; i++)
            {
                Vector2 swatchCenter = center + First + new Vector2(i % COLUMNS, i / COLUMNS) * Step;
                Vector2 position = MyScreenSpace.NormalizedToPixels(swatchCenter) - size / 2f;
                swatches[i] = new RectangleF(position, size);
            }
            return true;
        }

        static bool TryGetCenter(out Vector2 center)
        {
            center = Vector2.Zero;
            var camera = MyAPIGateway.Session != null ? MyAPIGateway.Session.Camera : null;
            if (!IsOpen || camera == null)
                return false;
            // MyGuiManager.GetMaxMouseCoord: the right edge of the window in normalized space.
            float maxX = MyScreenSpace.PixelsToNormalized(new Vector2(camera.ViewportSize.X, 0f)).X;
            center = new Vector2(maxX - ScreenSize.X / 2f + HIDDEN_PART_RIGHT, 0.5f);
            return true;
        }
    }
}
