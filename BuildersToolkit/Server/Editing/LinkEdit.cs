using System.Collections.Generic;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Server.Jobs;
using Sandbox.ModAPI;
using Sandbox.ModAPI.Ingame;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;
using IMyMechanicalConnectionBlock = Sandbox.ModAPI.IMyMechanicalConnectionBlock;
using IMyPistonBase = Sandbox.ModAPI.IMyPistonBase;
using IMyMotorSuspension = Sandbox.ModAPI.IMyMotorSuspension;
using IMyShipConnector = Sandbox.ModAPI.IMyShipConnector;
using IMyAttachableTopBlock = Sandbox.ModAPI.IMyAttachableTopBlock;

namespace BuildersToolkit.Server.Editing
{
    /// <summary>
    /// The editor's Link: joins a rotor, hinge or suspension base to a head or wheel, a piston base to its head, or two
    /// connectors. Parts already joined to something else are let go first. The grid free to move (with every grid
    /// joined to it) is brought to the other part; when both are held in place by a station, nothing moves and nothing
    /// joins. Undo parts the link, puts every grid joined to either part back where it was, and joins again what the
    /// link let go.
    /// </summary>
    public static class LinkEdit
    {
        // A connector looks for another every 40 frames (MyShipConnector.UpdateAfterSimulation10, each 4th call).
        const int MAX_CONNECT_FRAMES = 120;
        const string LABEL = "Link";

        static readonly List<IMyCubeGrid> BaseGroup = new List<IMyCubeGrid>();
        static readonly List<IMyCubeGrid> TopGroup = new List<IMyCubeGrid>();
        static readonly Dictionary<string, IMyModelDummy> Dummies = new Dictionary<string, IMyModelDummy>();

        public static IEnumerable<JobStep> Run(JobContext context, IMyCubeBlock first, IMyCubeBlock second)
        {
            LinkPart firstKind = LinkParts.KindOf(first), secondKind = LinkParts.KindOf(second);
            if (first == second || !LinkParts.Matches(firstKind, secondKind))
            {
                context.Outcome = JobOutcome.Failed("These parts do not link together");
                yield break;
            }

            if (firstKind == LinkPart.Connector)
            {
                foreach (var step in Connect(context, (IMyShipConnector)first, (IMyShipConnector)second))
                    yield return step;
                yield break;
            }

            bool firstIsBase = LinkParts.IsBase(firstKind);
            var mechanical = (IMyMechanicalConnectionBlock)(firstIsBase ? first : second);
            var top = (IMyAttachableTopBlock)(firstIsBase ? second : first);
            if (mechanical.IsAttached && mechanical.Top == top)
            {
                context.Outcome = JobOutcome.Nothing("Already linked");
                yield break;
            }

            Snapshot(context, first, second);
            if (mechanical.IsAttached)
            {
                context.History.RecordUnlinked(mechanical, mechanical.Top);
                mechanical.Detach();
            }
            if (top.Base != null)
            {
                context.History.RecordUnlinked(top.Base, top);
                top.Base.Detach();
            }

            string refused = CollectGroups(mechanical.CubeGrid, top.CubeGrid);
            if (refused != null)
            {
                context.Outcome = JobOutcome.Failed(refused);
                yield break;
            }

            // A rotor or hinge base lines the grids up itself as it attaches (MyMotorStator.AlignGridsForAttach); a
            // piston or suspension does not, and joins whatever offset the head is at.
            if (mechanical is IMyMotorSuspension)
            {
                Vector3D pivot = SuspensionPivot((IMyMotorSuspension)mechanical);
                Bring(WheelPoint(top), pivot, Rotation(top.WorldMatrix, mechanical.WorldMatrix));
            }
            else if (mechanical is IMyPistonBase)
            {
                Vector3D pivot;
                if (!TryPistonPivot((IMyPistonBase)mechanical, out pivot))
                {
                    context.Outcome = JobOutcome.Failed("The piston's head position could not be found");
                    yield break;
                }

                Vector3D head = Vector3D.Transform((Vector3D)top.Position * top.CubeGrid.GridSize,
                    top.CubeGrid.WorldMatrix);
                MatrixD turn = Rotation(top.WorldMatrix, mechanical.WorldMatrix);
                Bring(head, pivot, turn);
            }

            mechanical.Attach(top);
            BaseGroup.Clear();
            TopGroup.Clear();
            if (mechanical.IsAttached && mechanical.Top == top)
            {
                context.History.RecordLinked(mechanical, top);
                context.Outcome = JobOutcome.Done("Linked");
            }
            else
                context.Outcome = JobOutcome.Failed("The game refused to attach this head to this base");
        }

        static IEnumerable<JobStep> Connect(JobContext context, IMyShipConnector first, IMyShipConnector second)
        {
            if (first.Status == MyShipConnectorStatus.Connected && first.OtherConnector == second)
            {
                context.Outcome = JobOutcome.Nothing("Already connected");
                yield break;
            }

            Snapshot(context, first, second);
            if (first.Status == MyShipConnectorStatus.Connected)
            {
                context.History.RecordUnlinked(first, first.OtherConnector);
                first.Disconnect();
            }
            if (second.Status == MyShipConnectorStatus.Connected)
            {
                context.History.RecordUnlinked(second, second.OtherConnector);
                second.Disconnect();
            }

            Vector3D firstPoint, firstAxis, secondPoint, secondAxis;
            if (!TryConnectorFace(first, out firstPoint, out firstAxis) ||
                !TryConnectorFace(second, out secondPoint, out secondAxis))
            {
                context.Outcome = JobOutcome.Failed("The connector's face could not be found");
                yield break;
            }

            string refused = CollectGroups(first.CubeGrid, second.CubeGrid);
            if (refused != null)
            {
                context.Outcome = JobOutcome.Failed(refused);
                yield break;
            }

            // The second connector faces the first, its point on the first's; it turns the least way to get there.
            Vector3D from = secondAxis, to = -firstAxis;
            QuaternionD rotation;
            QuaternionD.CreateFromTwoVectors(ref from, ref to, out rotation);
            Bring(secondPoint, firstPoint, MatrixD.CreateFromQuaternion(rotation));
            BaseGroup.Clear();
            TopGroup.Clear();

            // The connector finds the other on its own, then locks once asked (it needs power and to be on).
            int start = MyAPIGateway.Session.GameplayFrameCounter;
            while (MyAPIGateway.Session.GameplayFrameCounter - start < MAX_CONNECT_FRAMES)
            {
                if (first.Closed || second.Closed)
                    break;
                if (first.Status == MyShipConnectorStatus.Connectable && first.OtherConnector == second)
                    first.Connect();
                if (first.Status == MyShipConnectorStatus.Connected)
                {
                    context.History.RecordLinked(first, second);
                    context.Outcome = JobOutcome.Done("Connected");
                    yield break;
                }
                yield return JobStep.Next;
            }
            context.Outcome = JobOutcome.DoneWithError(
                "Lined up but not locked: both connectors must be on, powered and of the same size");
        }

        // Before anything parts or moves: every grid joined to either part may move, here or as a rotor aligns them.
        static void Snapshot(JobContext context, IMyCubeBlock first, IMyCubeBlock second)
        {
            var grids = new HashSet<IMyCubeGrid>();
            var group = new List<IMyCubeGrid>();
            MyAPIGateway.GridGroups.GetGroup(first.CubeGrid, GridLinkTypeEnum.Physical, group);
            grids.UnionWith(group);
            group.Clear();
            MyAPIGateway.GridGroups.GetGroup(second.CubeGrid, GridLinkTypeEnum.Physical, group);
            grids.UnionWith(group);
            context.History.SnapshotEntities(first.CubeGrid, LABEL);
            foreach (IMyCubeGrid grid in grids)
                context.History.RecordMoved(grid, grid.WorldMatrix);
        }

        /// <summary>Parts two linked parts, either first: a base and its head, or two connectors.</summary>
        public static void Part(IMyCubeBlock first, IMyCubeBlock second)
        {
            var connector = first as IMyShipConnector;
            if (connector != null)
            {
                if (connector.Status == MyShipConnectorStatus.Connected && connector.OtherConnector == second)
                    connector.Disconnect();
                return;
            }
            var mechanical = (first as IMyMechanicalConnectionBlock) ?? (second as IMyMechanicalConnectionBlock);
            IMyCubeBlock top = mechanical == first ? second : first;
            if (mechanical != null && mechanical.IsAttached && mechanical.Top == top)
                mechanical.Detach();
        }

        /// <summary>
        /// Joins two parts where they stand, either first, letting go what each holds now: what undo does with a
        /// link an edit let go, once the grids are back where they were linked.
        /// </summary>
        public static IEnumerable<JobStep> Join(IMyCubeBlock first, IMyCubeBlock second)
        {
            var connector = first as IMyShipConnector;
            var other = second as IMyShipConnector;
            if (connector != null && other != null)
            {
                if (connector.Status == MyShipConnectorStatus.Connected)
                {
                    if (connector.OtherConnector == other)
                        yield break;
                    connector.Disconnect();
                }
                if (other.Status == MyShipConnectorStatus.Connected)
                    other.Disconnect();
                int start = MyAPIGateway.Session.GameplayFrameCounter;
                while (MyAPIGateway.Session.GameplayFrameCounter - start < MAX_CONNECT_FRAMES)
                {
                    if (connector.Closed || other.Closed)
                        yield break;
                    if (connector.Status == MyShipConnectorStatus.Connectable && connector.OtherConnector == other)
                        connector.Connect();
                    if (connector.Status == MyShipConnectorStatus.Connected)
                        yield break;
                    yield return JobStep.Next;
                }
                yield break;
            }

            var mechanical = (first as IMyMechanicalConnectionBlock) ?? (second as IMyMechanicalConnectionBlock);
            var top = (mechanical == first ? second : first) as IMyAttachableTopBlock;
            if (mechanical == null || top == null || mechanical.IsAttached && mechanical.Top == top)
                yield break;
            if (mechanical.IsAttached)
                mechanical.Detach();
            if (top.Base != null)
                top.Base.Detach();
            mechanical.Attach(top);
        }

        // The grids joined to each part, in BaseGroup and TopGroup; a reason when nothing may move.
        static string CollectGroups(IMyCubeGrid baseGrid, IMyCubeGrid topGrid)
        {
            BaseGroup.Clear();
            TopGroup.Clear();
            MyAPIGateway.GridGroups.GetGroup(baseGrid, GridLinkTypeEnum.Physical, BaseGroup);
            MyAPIGateway.GridGroups.GetGroup(topGrid, GridLinkTypeEnum.Physical, TopGroup);
            if (BaseGroup.Contains(topGrid))
                return "The two parts are already joined another way";
            if (GridMoveEdits.IsAnchored(BaseGroup) && GridMoveEdits.IsAnchored(TopGroup))
                return "Both parts are held in place by a station: one must be free to move";
            return null;
        }

        // Moves the top's group so that point, turned by turn, lands on target; or, when the top's group is held in
        // place, the base's group the opposite way.
        static void Bring(Vector3D point, Vector3D target, MatrixD turn)
        {
            if (!GridMoveEdits.IsAnchored(TopGroup))
                GridMoveEdits.Transform(TopGroup,
                    MatrixD.CreateTranslation(-point) * turn * MatrixD.CreateTranslation(target));
            else
                GridMoveEdits.Transform(BaseGroup,
                    MatrixD.CreateTranslation(-target) * MatrixD.Transpose(turn) * MatrixD.CreateTranslation(point));
        }

        // The world turn that gives from's orientation the orientation of to.
        static MatrixD Rotation(MatrixD from, MatrixD to)
        {
            MatrixD a = MatrixD.Normalize(from);
            MatrixD b = MatrixD.Normalize(to);
            a.Translation = Vector3D.Zero;
            b.Translation = Vector3D.Zero;
            return MatrixD.Transpose(a) * b;
        }

        // Where a new head would sit (MyPistonBase.GetTopGridMatrix): the TopBlock dummy of the innermost subpart.
        static bool TryPistonPivot(IMyPistonBase piston, out Vector3D pivot)
        {
            pivot = Vector3D.Zero;
            MyEntitySubpart first, second, third;
            if (!piston.TryGetSubpart("PistonSubpart1", out first) ||
                !first.TryGetSubpart("PistonSubpart2", out second) ||
                !second.TryGetSubpart("PistonSubpart3", out third) || third.Model == null)
                return false;
            Dummies.Clear();
            ((IMyEntity)third).Model.GetDummies(Dummies);
            IMyModelDummy dummy;
            bool found = Dummies.TryGetValue("TopBlock", out dummy);
            Dummies.Clear();
            if (!found)
                return false;
            pivot = Vector3D.Transform(dummy.Matrix.Translation, third.WorldMatrix);
            return true;
        }

        // Where a new wheel would sit (MyMotorSuspension.GetTopGridMatrix): the motor dummy, out along the block's
        // forward by the suspension's height. Without the dummy, the block's centre (MyMotorBase.DummyPosition).
        static Vector3D SuspensionPivot(IMyMotorSuspension suspension)
        {
            MatrixD world = suspension.WorldMatrix;
            Vector3D local = Vector3D.Zero;
            if (suspension.Model != null)
            {
                Dummies.Clear();
                suspension.Model.GetDummies(Dummies);
                foreach (var pair in Dummies)
                    if (pair.Key.StartsWith("electric_motor", System.StringComparison.OrdinalIgnoreCase))
                    {
                        local = pair.Value.Matrix.Translation;
                        break;
                    }
                Dummies.Clear();
            }
            return Vector3D.Transform(local, world) + world.Forward * suspension.Height;
        }

        // The head's end of a suspension's constraint (MyAttachableTopBlockBase.WheelDummy): its wheel dummy, or its
        // centre when it has none.
        static Vector3D WheelPoint(IMyAttachableTopBlock top)
        {
            MatrixD world = top.WorldMatrix;
            if (top.Model == null)
                return world.Translation;
            Dummies.Clear();
            top.Model.GetDummies(Dummies);
            Vector3D local = Vector3D.Zero;
            foreach (var pair in Dummies)
                if (pair.Key.ToLowerInvariant().Contains("wheel"))
                {
                    local = pair.Value.Matrix.Translation;
                    break;
                }
            Dummies.Clear();
            return Vector3D.Transform(local, world);
        }

        // The point and outward axis connectors meet on (MyShipConnector.ConstraintPositionInGridSpace): the
        // connector dummy's offset from the block's centre, along its main axis.
        static bool TryConnectorFace(IMyShipConnector connector, out Vector3D point, out Vector3D axis)
        {
            point = Vector3D.Zero;
            axis = Vector3D.Zero;
            if (connector.Model == null)
                return false;
            Dummies.Clear();
            connector.Model.GetDummies(Dummies);
            Vector3 offset = Vector3.Zero;
            bool found = false;
            foreach (var pair in Dummies)
            {
                if (!pair.Key.ToLowerInvariant().Contains("connector"))
                    continue;
                offset = Vector3.DominantAxisProjection(Matrix.Normalize(pair.Value.Matrix).Translation);
                found = offset != Vector3.Zero;
                break;
            }
            Dummies.Clear();
            if (!found)
                return false;
            MatrixD world = connector.WorldMatrix;
            point = Vector3D.Transform((Vector3D)offset, world);
            axis = Vector3D.Normalize(Vector3D.TransformNormal((Vector3D)offset, world));
            return true;
        }
    }
}
