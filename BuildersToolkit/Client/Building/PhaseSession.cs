using Sandbox.ModAPI;
using VRage.Game.Components;

namespace BuildersToolkit.Client.Building
{
    /// <summary>
    /// Runs <see cref="NoClip"/> as the last update of the frame: after the physics step (MyPhysics, Simulate, 1000),
    /// after the entities' own updates (MySector, AfterSimulation, 800) and after every other session component's
    /// (lowest priority first), so nothing moves the character again before the frame is sent and drawn.
    /// </summary>
    [MySessionComponentDescriptor(MyUpdateOrder.AfterSimulation, int.MaxValue)]
    public sealed class PhaseSession : MySessionComponentBase
    {
        public override void UpdateAfterSimulation()
        {
            if (!MyAPIGateway.Utilities.IsDedicated)
                NoClip.UpdateAfterSimulation();
        }

        public override void HandleInput()
        {
            if (!MyAPIGateway.Utilities.IsDedicated)
                NoClip.HandleInput();
        }

        protected override void UnloadData()
        {
            NoClip.Unload();
        }
    }
}

namespace BuildersToolkit.Client.Building
{
    /// <summary>
    /// Runs <see cref="NoClip.UpdateBeforeSimulation"/> after the HUD has read the speed (MyHud, BeforeSimulation, 10)
    /// and before the entities' own updates (MySector, BeforeSimulation, 800) and the physics step.
    /// </summary>
    [MySessionComponentDescriptor(MyUpdateOrder.BeforeSimulation, 799)]
    public sealed class PhaseStartSession : MySessionComponentBase
    {
        public override void UpdateBeforeSimulation()
        {
            if (!MyAPIGateway.Utilities.IsDedicated)
                NoClip.UpdateBeforeSimulation();
        }
    }
}
