using Sandbox.ModAPI;
using VRageMath;

namespace BuildersToolkit.Client.Hud
{
    /// <summary>
    /// How far the mouse moves with the button down before a press becomes a drag, so a plain click shows nothing.
    /// </summary>
    public static class DragThreshold
    {
        const float DRAG_START_PX = 6f;
        const float REFERENCE_HEIGHT = 1080f;

        public static bool Passed(Vector2 pressedAt, Vector2 cursor)
        {
            var camera = MyAPIGateway.Session != null ? MyAPIGateway.Session.Camera : null;
            float threshold = DRAG_START_PX * (camera != null ? camera.ViewportSize.Y / REFERENCE_HEIGHT : 1f);
            return Vector2.DistanceSquared(cursor, pressedAt) >= threshold * threshold;
        }
    }
}
