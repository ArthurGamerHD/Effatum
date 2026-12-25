using Sandbox.ModAPI;
using VRage;

namespace BuildersToolkit.Client.Keybinding
{
    /// <summary>
    /// Keeps the wheel from changing the spectator camera's speed when the mod takes it. The game reads the raw wheel
    /// with Alt, Shift or Ctrl held (MySpectatorCameraController.MoveAndRotate) and mods cannot stop it, but its
    /// screens take input before the session components do, so the change is undone in the same frame.
    /// </summary>
    public static class SpectatorSpeedHold
    {
        static float _linear;
        static float _angular;
        static bool _known;

        /// <summary>The wheel is the mod's this frame: back to the last frame's speed.</summary>
        public static void Hold()
        {
            var session = MyAPIGateway.Session;
            var spectator = MySpectator.Static;
            if (!_known || session == null || spectator == null || !session.IsCameraUserControlledSpectator)
                return;
            spectator.SpeedModeLinear = _linear;
            spectator.SpeedModeAngular = _angular;
        }

        /// <summary>At the end of every frame's input, after any <see cref="Hold"/>.</summary>
        public static void Remember()
        {
            var session = MyAPIGateway.Session;
            var spectator = MySpectator.Static;
            _known = session != null && spectator != null && session.IsCameraUserControlledSpectator;
            if (!_known)
                return;
            _linear = spectator.SpeedModeLinear;
            _angular = spectator.SpeedModeAngular;
        }
    }
}
