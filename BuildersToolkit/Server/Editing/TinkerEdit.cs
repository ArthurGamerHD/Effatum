using System.Collections.Generic;
using BuildersToolkit.Server.Jobs;
using Sandbox.Common.ObjectBuilders;
using Sandbox.ModAPI;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRageMath;
using IMyAirVent = SpaceEngineers.Game.ModAPI.IMyAirVent;
using IMyBatteryBlock = Sandbox.ModAPI.IMyBatteryBlock;
using IMyDoor = Sandbox.ModAPI.IMyDoor;
using IMyFunctionalBlock = Sandbox.ModAPI.IMyFunctionalBlock;
using IMyGasTank = Sandbox.ModAPI.IMyGasTank;
using IMyLandingGear = SpaceEngineers.Game.ModAPI.IMyLandingGear;
using IMyLargeTurretBase = Sandbox.ModAPI.IMyLargeTurretBase;
using IMyMotorStator = Sandbox.ModAPI.IMyMotorStator;
using IMyPistonBase = Sandbox.ModAPI.IMyPistonBase;
using IMyRadioAntenna = Sandbox.ModAPI.IMyRadioAntenna;
using IMyShipConnector = Sandbox.ModAPI.IMyShipConnector;
using IMyTimerBlock = SpaceEngineers.Game.ModAPI.IMyTimerBlock;

namespace BuildersToolkit.Server.Editing
{
    /// <summary>
    /// Tinker: the one quick action of the aimed block. A door opens or closes at once, a turret faces straight ahead,
    /// a piston or rotor reverses, a landing gear or connector toggles its lock, a battery cycles its charge mode, a
    /// tank its stockpile, a vent its depressurize, an antenna its broadcast, a timer triggers; any other functional block turns on or off.
    /// Only the instant door changes the grid, so only it can be undone.
    /// </summary>
    public static class TinkerEdit
    {
        const string LABEL = "Tinker";
        // MyDoor clamps the saved opening to its own maximum (MaxOpen, not reachable from a mod).
        const float FULLY_OPEN = 1000f;
        // The removed door's entity id is freed at the end of its frame (MyEntities.DeleteRememberedEntities).
        const int MAX_WAIT_FRAMES = 60;
        // Blocks walked while making sure the door does not hold two parts of the grid together.
        const int MAX_BRIDGE_WALK = 50000;

        static readonly HashSet<IMySlimBlock> Neighbours = new HashSet<IMySlimBlock>();
        static readonly HashSet<IMySlimBlock> Visited = new HashSet<IMySlimBlock>();
        static readonly Queue<IMySlimBlock> Open = new Queue<IMySlimBlock>();

        public static IEnumerable<JobStep> Run(JobContext context, IMyCubeGrid grid, Vector3I cell)
        {
            IMySlimBlock slim = grid.GetCubeBlock(cell);
            if (slim == null)
            {
                context.Outcome = JobOutcome.Nothing("No block here");
                yield break;
            }

            var door = slim.FatBlock as IMyDoor;
            if (door != null)
            {
                bool open = door.Status == DoorStatus.Closed || door.Status == DoorStatus.Closing;
                var builder = slim.GetObjectBuilder() as MyObjectBuilder_CubeBlock;
                string[] groups;
                GridMerge.FindGroups(grid).TryGetValue(slim, out groups);
                string reason = WhyNotInstant(grid, slim, builder, groups);
                if (reason == null)
                {
                    foreach (var step in Rebuild(context, grid, slim, builder, open, groups))
                        yield return step;
                    yield break;
                }

                if (open)
                    door.OpenDoor();
                else
                    door.CloseDoor();
                context.Outcome = JobOutcome.Done((open ? "Opening" : "Closing") + " (" + reason + ")");
                yield break;
            }

            string message = Act(slim.FatBlock);
            context.Outcome = message != null ? JobOutcome.Done(message) : JobOutcome.Nothing("Nothing to tinker here");
        }

        static string Act(IMyCubeBlock block)
        {
            var turret = block as IMyLargeTurretBase;
            if (turret != null)
            {
                turret.SetManualAzimuthAndElevation(0f, 0f);
                turret.SyncAzimuth();
                turret.SyncElevation();
                return "Turret faces ahead";
            }

            var piston = block as IMyPistonBase;
            if (piston != null)
            {
                piston.Reverse();
                return "Piston reversed";
            }

            var rotor = block as IMyMotorStator;
            if (rotor != null)
            {
                rotor.TargetVelocityRPM = -rotor.TargetVelocityRPM;
                return "Rotor reversed";
            }

            var gear = block as IMyLandingGear;
            if (gear != null)
            {
                gear.ToggleLock();
                return "Landing gear lock toggled";
            }

            var connector = block as IMyShipConnector;
            if (connector != null)
            {
                connector.ToggleConnect();
                return "Connector toggled";
            }

            var battery = block as IMyBatteryBlock;
            if (battery != null)
            {
                battery.ChargeMode = battery.ChargeMode == ChargeMode.Auto ? ChargeMode.Recharge
                    : battery.ChargeMode == ChargeMode.Recharge ? ChargeMode.Discharge
                    : ChargeMode.Auto;
                return "Battery: " + battery.ChargeMode;
            }

            var tank = block as IMyGasTank;
            if (tank != null)
            {
                tank.Stockpile = !tank.Stockpile;
                return "Stockpile " + (tank.Stockpile ? "on" : "off");
            }

            var vent = block as IMyAirVent;
            if (vent != null)
            {
                vent.Depressurize = !vent.Depressurize;
                return "Depressurize " + (vent.Depressurize ? "on" : "off");
            }

            var antenna = block as IMyRadioAntenna;
            if (antenna != null)
            {
                antenna.EnableBroadcasting = !antenna.EnableBroadcasting;
                return "Broadcast " + (antenna.EnableBroadcasting ? "on" : "off");
            }

            var timer = block as IMyTimerBlock;
            if (timer != null)
            {
                timer.Trigger();
                return "Timer triggered";
            }

            var functional = block as IMyFunctionalBlock;
            if (functional != null)
            {
                functional.Enabled = !functional.Enabled;
                return functional.Enabled ? "Turned on" : "Turned off";
            }

            return null;
        }

        // The game has no way for a mod to set a door's opening: the door is built again with it saved. That is
        // not done when the rebuild would lose something: an advanced door saves no opening, a removed block leaves
        // its terminal groups and only a merge puts it back (GridMerge needs two blocks left in the grid), and a door
        // holding two parts together would split the grid in the frame it is gone.
        static string WhyNotInstant(IMyCubeGrid grid, IMySlimBlock slim, MyObjectBuilder_CubeBlock builder,
            string[] groups)
        {
            if (!(builder is MyObjectBuilder_Door) && !(builder is MyObjectBuilder_AirtightDoorGeneric))
                return "this door has no instant mode";
            if (groups != null && PlacementEdit.CountBlocks(grid) < 3)
                return "in a terminal group";
            if (IsBridge(slim))
                return "it holds the grid together";
            return null;
        }

        static IEnumerable<JobStep> Rebuild(JobContext context, IMyCubeGrid grid, IMySlimBlock slim,
            MyObjectBuilder_CubeBlock builder, bool open, string[] groups)
        {
            foreach (var step in context.History.Snapshot(grid, LABEL, new[] { new BoundingBoxI(slim.Min, slim.Max) }))
                yield return step;
            yield return JobStep.InBackground(context.History.OffloadOld);
            if (grid.Closed || grid.GetCubeBlock(slim.Min) != slim)
            {
                context.Outcome = JobOutcome.Failed("The door changed");
                yield break;
            }

            var door = builder as MyObjectBuilder_Door;
            if (door != null)
            {
                door.State = open;
                door.Opening = open ? FULLY_OPEN : 0f;
            }
            var airtight = builder as MyObjectBuilder_AirtightDoorGeneric;
            if (airtight != null)
            {
                airtight.Open = open;
                airtight.CurrOpening = open ? 1f : 0f;
            }

            long id = builder.EntityId;
            int removedAt = MyAPIGateway.Session.GameplayFrameCounter;
            grid.RemoveBlock(slim, true);
            while (MyAPIGateway.Entities.EntityExists(id) &&
                   MyAPIGateway.Session.GameplayFrameCounter - removedAt < MAX_WAIT_FRAMES)
                yield return JobStep.Next;
            if (grid.Closed)
            {
                context.Outcome = JobOutcome.Failed("The grid is gone");
                yield break;
            }

            // Toolbars, timers and event controllers find the door by its id; a new one only if it is still taken.
            if (MyAPIGateway.Entities.EntityExists(id))
                builder.EntityId = 0;
            bool placed, groupsLost = false;
            if (groups == null)
                placed = GridSync.AddBlock(grid, builder) != null;
            else
            {
                // The merge moves the block itself, so the door keeps the id given here.
                int failed;
                GridMerge.Add(grid, new List<MyObjectBuilder_CubeBlock> { builder }, new List<string[]> { groups }, 0,
                    out failed, out groupsLost);
                placed = failed == 0;
            }
            if (placed && groupsLost)
                context.Outcome = JobOutcome.DoneWithError((open ? "Opened " : "Closed ") + GridMerge.GROUPS_LOST);
            else
                context.Outcome = placed
                    ? JobOutcome.Done(open ? "Opened" : "Closed")
                    : JobOutcome.DoneWithError("The door could not be built again: undo puts it back");
        }

        // Every neighbour of the block still reaches the others without it. A grid too big to walk counts as held.
        static bool IsBridge(IMySlimBlock slim)
        {
            Neighbours.Clear();
            slim.GetNeighbours(Neighbours);
            if (Neighbours.Count <= 1)
            {
                Neighbours.Clear();
                return false;
            }

            Visited.Clear();
            Open.Clear();
            Visited.Add(slim);
            IMySlimBlock first = null;
            foreach (var neighbour in Neighbours)
            {
                first = neighbour;
                break;
            }
            Visited.Add(first);
            Open.Enqueue(first);
            int reached = 1;
            var next = new List<IMySlimBlock>();
            while (Open.Count > 0 && reached < Neighbours.Count && Visited.Count < MAX_BRIDGE_WALK)
            {
                next.Clear();
                Open.Dequeue().GetNeighbours(next);
                foreach (var block in next)
                {
                    if (!Visited.Add(block))
                        continue;
                    if (Neighbours.Contains(block))
                        reached++;
                    Open.Enqueue(block);
                }
            }

            bool bridge = reached < Neighbours.Count;
            Neighbours.Clear();
            Visited.Clear();
            Open.Clear();
            return bridge;
        }
    }
}
