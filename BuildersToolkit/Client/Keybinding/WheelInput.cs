using VRage.ModAPI;

namespace BuildersToolkit.Client.Keybinding
{
    /// <summary>
    /// The mouse wheel's motion this frame, with the game's bogus reading dropped. When the window loses focus
    /// (MyVRageInput.ClearStates) the game zeroes the wheel's running total, so that frame's delta is the whole history
    /// scrolled back, thousands at once; it also marks that frame by putting the cursor at (-1, -1).
    /// </summary>
    public static class WheelInput
    {
        public static int Delta(IMyInput input)
        {
            if (input == null)
                return 0;
            VRageMath.Vector2 cursor = input.GetMousePosition();
            if (cursor.X < 0f && cursor.Y < 0f)
                return 0;
            return input.DeltaMouseScrollWheelValue();
        }
    }
}
