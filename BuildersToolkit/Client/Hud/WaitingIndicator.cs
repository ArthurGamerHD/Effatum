using System;
using Sandbox.ModAPI;
using VRage.Utils;
using VRageMath;

namespace BuildersToolkit.Client.Hud
{
    /// <summary>
    /// "Working..." under the crosshair while a job is unanswered: vanilla's HUD rotating wheel
    /// (MyGuiScreenHudSpace, MyGuiControlRotatingWheel), drawn with our own sprites as MyHud is not whitelisted.
    /// </summary>
    public static class WaitingIndicator
    {
        const string TEXT = "Working...";

        static readonly MyStringId Wheel = MyStringId.GetOrCompute("BuildersToolkit_LoadingWheel");
        static readonly Vector2 Position = new Vector2(0.5f, 0.8f);
        const float LABEL_OFFSET = 0.05f;
        const float LABEL_SCALE = 0.8f;
        const string LABEL_FONT = "Blue";
        const float SCALE = 0.36f;
        const float RADIANS_PER_SECOND = 1.5f;

        static Vector2 _textureSize;

        /// <param name="text">Under the wheel: "Working..." unless given.</param>
        public static void Draw(string text = TEXT)
        {
            if (_textureSize == Vector2.Zero)
                _textureSize = MyScreenSpaceSprite.GetTextureSize(Wheel);
            if (_textureSize == Vector2.Zero)
                return;

            // MyGuiManager.GetNormalizedSize keeps texture pixels at any resolution: the wheel is texture size * scale.
            Vector2 center = MyScreenSpace.NormalizedToPixels(Position);
            // The session's clock (16 ms per simulation tick), wrapped hourly so the float angle keeps its precision.
            double seconds = MyAPIGateway.Session.GameDateTime.Ticks / (double)TimeSpan.TicksPerSecond % 3600.0;
            float angle = (float)(seconds * RADIANS_PER_SECOND);
            DrawWheel(center, SCALE, angle);
            DrawWheel(center, 0.6f * SCALE, -angle * 1.1f);
            DrawWheel(center, 0.36f * SCALE, angle * 1.2f);

            MyScreenSpaceText.Draw(LABEL_FONT, text, Position + new Vector2(0f, LABEL_OFFSET), LABEL_SCALE, Color.White,
                MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER);
        }

        static void DrawWheel(Vector2 center, float scale, float angle)
        {
            Vector2 size = _textureSize * scale;
            var destination = new Rectangle((int)Math.Round(center.X - size.X / 2f), (int)Math.Round(center.Y - size.Y / 2f),
                (int)Math.Round(size.X), (int)Math.Round(size.Y));
            MyScreenSpaceSprite.DrawPixels(Wheel, destination, null, Color.White, angle);
        }
    }
}
