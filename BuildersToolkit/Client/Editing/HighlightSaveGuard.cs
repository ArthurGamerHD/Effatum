using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.Components;

namespace BuildersToolkit.Client.Editing
{
    /// <summary>
    /// Keeps <see cref="BlockHighlight"/>'s highlights out of world saves. A save gathers every session component's
    /// builder (MySession.GetCheckpoint) before the components save their data (SaveDataComponents), where
    /// MyHighlightSystem takes the highlights that are on: off here, they are not taken. They come back next tick.
    /// </summary>
    [MySessionComponentDescriptor(MyUpdateOrder.NoUpdate)]
    public sealed class HighlightSaveGuard : MySessionComponentBase
    {
        public override MyObjectBuilder_SessionComponent GetObjectBuilder()
        {
            if (MyAPIGateway.Utilities.IsDedicated)
                return null;
            BlockHighlight.SuspendAll();
            MyAPIGateway.Utilities.InvokeOnGameThread(BlockHighlight.ResumeAll);
            return null;
        }
    }
}
