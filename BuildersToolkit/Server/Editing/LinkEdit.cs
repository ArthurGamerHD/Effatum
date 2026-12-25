using System.Collections.Generic;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Server.Jobs;
using Sandbox.ModAPI;
using Sandbox.ModAPI.Ingame;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;
using IMyMechanicalConnectionBlock = Sandbox.ModAPI.IMyMechanicalConnectionBlock;
using IMyMotorBase = Sandbox.ModAPI.IMyMotorBase;
using IMyMotorRotor = Sandbox.ModAPI.IMyMotorRotor;
using IMyPistonBase = Sandbox.ModAPI.IMyPistonBase;
using IMyMotorSuspension = Sandbox.ModAPI.IMyMotorSuspension;
using IMyShipConnector = Sandbox.ModAPI.IMyShipConnector;
using IMyAttachableTopBlock = Sandbox.ModAPI.IMyAttachableTopBlock;

namespace BuildersToolkit.Server.Editing
{
    /// <summary>
    /// Link, the editor's and the toolbar's: joins a rotor, hinge or suspension base to a head or wheel, a piston base
    /// to its head, or two connectors. Parts already joined to something else are let go first, except a head
    /// when forced. The grid free to move
    /// (with every grid joined to it) is brought to the other part. Parts joined another way, or both held in place,
    /// are refused unless loops are allowed or the link is forced. Undo parts the link, puts every grid joined to
    /// either part back where it was, and joins again what the link let go.
    /// </summary>
    public static class LinkEdit
    {
        // A connector looks for another every 40 frames (MyShipConnector.UpdateAfterSimulation10, each 4th call).
        const int MAX_CONNECT_FRAMES = 120;
        internal const int MAX_PART_FRAMES = 10;
        const int SETTLE_FRAMES = 10;
        const string LABEL = "Link";
        const string UNLINK_LABEL = "Unlink";
        const string LINKED = "Linked";

        static readonly List<IMyCubeGrid> BaseGroup = new List<IMyCubeGrid>();
        static readonly List<IMyCubeGrid> TopGroup = new List<IMyCubeGrid>();
        static readonly Dictionary<string, IMyModelDummy> Dummies = new Dictionary<string, IMyModelDummy>();

        /// <param name="force">
        /// Links whatever would be refused: parts joined another way or held in place join where they stand, however
        /// far apart. A head also keeps the bases it hangs from, which the game allows; a base holds one head and a
        /// connector one other, so those still let go.
        /// </param>
        /// <param name="allowLoops">
        /// Parts joined another way, or both held in place, are brought together by the joints between
        /// (<see cref="LoopMotion"/>).
        /// </param>
        public static IEnumerable<JobStep> Run(JobContext context, IMyCubeBlock first, IMyCubeBlock second,
            bool force, bool allowLoops)
        {
            LinkPart firstKind = LinkParts.KindOf(first), secondKind = LinkParts.KindOf(second);
            if (first == second || !LinkParts.Matches(firstKind, secondKind))
            {
                context.Outcome = JobOutcome.Failed("These parts do not link together");
                yield break;
            }
            if (first.CubeGrid == second.CubeGrid)
            {
                context.Outcome = JobOutcome.Failed("Both parts are on the same grid: nothing could move between them");
                yield break;
            }
            if (AreLinked(first, second))
            {
                context.Outcome = JobOutcome.Nothing(firstKind == LinkPart.Connector
                    ? "Already connected"
                    : "Already linked");
                yield break;
            }

            // The base first: its frame is the one a piston slides.
            if (!LinkParts.IsBase(firstKind) && firstKind != LinkPart.Connector)
            {
                IMyCubeBlock swapped = first;
                first = second;
                second = swapped;
            }

            LinkFrames frames;
            string refused = FindFrames(first, second, out frames);
            if (refused != null)
            {
                context.Outcome = JobOutcome.Failed(refused);
                yield break;
            }

            var motion = new LoopMotion(first, second, force);
            bool joined = motion.AreJoined, constrained = joined || motion.AreHeld;
            if (constrained && allowLoops)
            {
                motion.Prepare(frames);
                yield return JobStep.InBackground(motion.Solve);
                if (first.MarkedForClose || second.MarkedForClose)
                {
                    context.Outcome = JobOutcome.Failed("A part is gone");
                    yield break;
                }
                if (!motion.Solved && !force)
                {
                    context.Outcome = JobOutcome.Failed("The joints between cannot bring the parts together: " +
                                                        GapText(motion) + " at best");
                    yield break;
                }
            }
            else if (constrained && !force)
            {
                context.Outcome = JobOutcome.Failed(joined
                    ? "The two parts are already joined another way: turn on Allow loops to link them"
                    : "Both parts are held in place: one must be free to move, or Allow loops on");
                yield break;
            }

            Snapshot(context, first, second, LABEL);
            if (force)
                context.History.RecordKeepsBases();
            foreach (var step in LetGo(context, first, second, force))
                yield return step;

            if (constrained && allowLoops)
            {
                motion.Record(context.History);
                foreach (var step in motion.Drive())
                    yield return step;
                if (!motion.IsClosed() && !force)
                {
                    motion.Release();
                    context.Outcome = JobOutcome.DoneWithError("Not linked: the joints stopped " + GapText(motion) +
                                                               ". Undo puts the grids back");
                    yield break;
                }
            }
            else if (!constrained)
            {
                CollectGroups(first.CubeGrid, second.CubeGrid);
                // The frames are taken again: letting go may have let the grids drift.
                if (FindFrames(first, second, out frames) == null && !BaseGroup.Contains(second.CubeGrid))
                    Bring(frames, second is IMyMotorRotor && !(first is IMyMotorSuspension));
                BaseGroup.Clear();
                TopGroup.Clear();
            }

            foreach (var step in firstKind == LinkPart.Connector
                         ? Connect(context, (IMyShipConnector)first, (IMyShipConnector)second, motion)
                         : Attach(context, (IMyMechanicalConnectionBlock)first, (IMyAttachableTopBlock)second))
                yield return step;
            motion.Release();
            if (motion.StoppedPistons > 0 && !context.Outcome.IsError)
                context.Outcome = JobOutcome.Done(LINKED + ". Pistons left stopped: " + motion.StoppedPistons);
        }

        /// <summary>
        /// Parts <paramref name="part"/> from what it is joined to. Undo puts the grids back and joins the two again.
        /// </summary>
        public static IEnumerable<JobStep> Unlink(JobContext context, IMyCubeBlock part)
        {
            if (LinkParts.KindOf(part) == LinkPart.None)
            {
                context.Outcome = JobOutcome.Failed("This block does not link to anything");
                yield break;
            }
            // Of a head's several bases, one at a time: the last attached first.
            List<IMyCubeBlock> holders = Holders(part);
            if (holders.Count == 0)
            {
                context.Outcome = JobOutcome.Nothing("Nothing is linked to this part");
                yield break;
            }

            IMyCubeBlock held = holders[0];
            Snapshot(context, part, held, UNLINK_LABEL);
            // Undo must not take the head from another base it still hangs from.
            if (Holders(part is IMyAttachableTopBlock ? part : held).Count > 1)
                context.History.RecordKeepsBases();
            var link = new KeyValuePair<IMyCubeBlock, IMyCubeBlock>(part, held);
            foreach (var step in LetGo(context, new List<KeyValuePair<IMyCubeBlock, IMyCubeBlock>> { link }))
                yield return step;
            context.Outcome = AreLinked(part, held)
                ? JobOutcome.DoneWithError("The game did not let the link go")
                : JobOutcome.Done("Unlinked");
        }

        static string GapText(LoopMotion motion)
        {
            return motion.Gap.ToString("0.00") + " m and " +
                   MathHelper.ToDegrees(motion.GapAngle).ToString("0.0") + " degrees apart";
        }

        internal static bool AreLinked(IMyCubeBlock first, IMyCubeBlock second)
        {
            var connector = first as IMyShipConnector;
            if (connector != null)
                return connector.Status == MyShipConnectorStatus.Connected && connector.OtherConnector == second;
            var mechanical = (first as IMyMechanicalConnectionBlock) ?? (second as IMyMechanicalConnectionBlock);
            return mechanical != null && mechanical.IsAttached &&
                   mechanical.Top == (mechanical == first ? second : first);
        }

        static IEnumerable<JobStep> Attach(JobContext context, IMyMechanicalConnectionBlock mechanical,
            IMyAttachableTopBlock top)
        {
            if (mechanical.MarkedForClose || top.MarkedForClose)
            {
                context.Outcome = JobOutcome.DoneWithError("A part is gone");
                yield break;
            }
            mechanical.Attach(top);
            if (!mechanical.IsAttached || mechanical.Top != top)
            {
                context.Outcome = JobOutcome.DoneWithError("The game refused to attach this head to this base");
                yield break;
            }
            context.History.RecordLinked(mechanical, top);

            // A link stretched past the base's Safety Detach is let go by the game in the next frames.
            int start = MyAPIGateway.Session.GameplayFrameCounter;
            while (MyAPIGateway.Session.GameplayFrameCounter - start < SETTLE_FRAMES)
                yield return JobStep.Next;
            context.Outcome = mechanical.IsAttached && mechanical.Top == top
                ? JobOutcome.Done(LINKED)
                : JobOutcome.DoneWithError("The game let the link go at once: the parts are too far apart " +
                                           "(see the base's Safety Detach)");
        }

        // The connector finds the other on its own, then locks once asked (it needs power and to be on).
        static IEnumerable<JobStep> Connect(JobContext context, IMyShipConnector first, IMyShipConnector second,
            LoopMotion motion)
        {
            int start = MyAPIGateway.Session.GameplayFrameCounter;
            while (MyAPIGateway.Session.GameplayFrameCounter - start < MAX_CONNECT_FRAMES)
            {
                if (first.Closed || second.Closed)
                    break;
                motion.Hold();
                if (first.Status == MyShipConnectorStatus.Connectable && first.OtherConnector == second)
                    first.Connect();
                if (AreLinked(first, second))
                {
                    context.History.RecordLinked(first, second);
                    context.Outcome = JobOutcome.Done(LINKED);
                    yield break;
                }
                yield return JobStep.Next;
            }
            context.Outcome = JobOutcome.DoneWithError(
                "Not locked: both connectors must meet, be on, powered and of the same size");
        }

        // Parts what either part holds now, the head's bases left alone if asked. The game parts a base and its head at
        // its next update, not when asked, and until then the grids still count as joined and a new head would leave
        // the old constraint behind.
        static IEnumerable<JobStep> LetGo(JobContext context, IMyCubeBlock first, IMyCubeBlock second, bool keepBases)
        {
            var links = new List<KeyValuePair<IMyCubeBlock, IMyCubeBlock>>();
            foreach (IMyCubeBlock part in new[] { first, second })
            {
                if (keepBases && part is IMyAttachableTopBlock)
                    continue;
                List<IMyCubeBlock> holders = Holders(part);
                if (holders.Count > 1 && context != null)
                    context.History.RecordKeepsBases();
                foreach (IMyCubeBlock held in holders)
                    links.Add(new KeyValuePair<IMyCubeBlock, IMyCubeBlock>(part, held));
            }
            return LetGo(context, links);
        }

        static IEnumerable<JobStep> LetGo(JobContext context, List<KeyValuePair<IMyCubeBlock, IMyCubeBlock>> links)
        {
            foreach (var link in links)
            {
                if (context != null)
                    context.History.RecordUnlinked(link.Key, link.Value);
                Part(link.Key, link.Value);
            }
            int start = MyAPIGateway.Session.GameplayFrameCounter;
            while (links.Exists(link => AreLinked(link.Key, link.Value)) &&
                   MyAPIGateway.Session.GameplayFrameCounter - start < MAX_PART_FRAMES)
                yield return JobStep.Next;
        }

        // Everything joined to a part. A head can hang from several bases, each with a constraint of its own, but only
        // knows the last one attached, and none once that one lets go: the others are found from the bases' side.
        static List<IMyCubeBlock> Holders(IMyCubeBlock part)
        {
            var holders = new List<IMyCubeBlock>();
            IMyCubeBlock held = LinkParts.HeldBy(part);
            if (held != null)
                holders.Add(held);
            if (!(part is IMyAttachableTopBlock))
                return holders;
            var group = new List<IMyCubeGrid>();
            MyAPIGateway.GridGroups.GetGroup(part.CubeGrid, GridLinkTypeEnum.Physical, group);
            foreach (IMyCubeGrid grid in group)
            foreach (IMyCubeBlock block in GridLinks.FatBlocks(grid))
                if (block != held && block is IMyMechanicalConnectionBlock && AreLinked(block, part))
                    holders.Add(block);
            return holders;
        }

        // Where the two parts meet, as they stand; a reason when it cannot be told.
        static string FindFrames(IMyCubeBlock first, IMyCubeBlock second, out LinkFrames frames)
        {
            frames = new LinkFrames { FreeTurn = true };
            var connector = first as IMyShipConnector;
            if (connector != null)
            {
                Vector3D firstPoint, firstAxis, secondPoint, secondAxis;
                if (!TryConnectorFace(connector, out firstPoint, out firstAxis) ||
                    !TryConnectorFace((IMyShipConnector)second, out secondPoint, out secondAxis))
                    return "The connector's face could not be found";
                frames.First = Frame(firstPoint, firstAxis);
                frames.Second = Frame(secondPoint, -secondAxis);
                return null;
            }

            MatrixD world = first.WorldMatrix, head = second.WorldMatrix;
            var top = (IMyAttachableTopBlock)second;
            var suspension = first as IMyMotorSuspension;
            var piston = first as IMyPistonBase;
            if (suspension != null)
            {
                frames.First = MatrixD.CreateWorld(SuspensionPivot(suspension), world.Forward, world.Up);
                frames.Second = MatrixD.CreateWorld(WheelPoint(top), head.Forward, head.Up);
                return null;
            }
            if (piston != null)
            {
                Vector3D pivot;
                if (!TryPistonPivot(piston, out pivot))
                    return "The piston's head position could not be found";
                frames.First = MatrixD.CreateWorld(pivot, world.Forward, world.Up);
                frames.FreeTurn = false;
                frames.Piston = piston;
            }
            else
            {
                // As the game's own MyMotorStator.AlignGridsForAttach: a head already upside down stays so.
                Vector3D up = Vector3D.Dot(world.Up, head.Up) < -0.95 ? -world.Up : world.Up;
                frames.First = MatrixD.CreateWorld(
                    Vector3D.Transform(((IMyMotorBase)first).DummyPosition, first.CubeGrid.WorldMatrix),
                    world.Forward, up);
            }
            frames.Second = MatrixD.CreateWorld(HeadPoint(top), head.Forward, head.Up);
            return null;
        }

        static MatrixD Frame(Vector3D point, Vector3D up)
        {
            return MatrixD.CreateWorld(point, Vector3D.CalculatePerpendicularVector(up), up);
        }

        internal static Vector3D HeadPoint(IMyAttachableTopBlock top)
        {
            return Vector3D.Transform((Vector3D)top.Position * top.CubeGrid.GridSize, top.CubeGrid.WorldMatrix);
        }

        // Before anything parts or moves: every grid joined to either part may move, here or as a rotor aligns them.
        static void Snapshot(JobContext context, IMyCubeBlock first, IMyCubeBlock second, string label)
        {
            var grids = new HashSet<IMyCubeGrid>();
            var group = new List<IMyCubeGrid>();
            MyAPIGateway.GridGroups.GetGroup(first.CubeGrid, GridLinkTypeEnum.Physical, group);
            grids.UnionWith(group);
            group.Clear();
            MyAPIGateway.GridGroups.GetGroup(second.CubeGrid, GridLinkTypeEnum.Physical, group);
            grids.UnionWith(group);
            context.History.SnapshotEntities(first.CubeGrid, label);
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
        /// <param name="keepBases">A head stays on the bases it hangs from.</param>
        public static IEnumerable<JobStep> Join(IMyCubeBlock first, IMyCubeBlock second, bool keepBases)
        {
            if (AreLinked(first, second))
                yield break;
            foreach (var step in LetGo(null, first, second, keepBases))
                yield return step;

            var connector = first as IMyShipConnector;
            var other = second as IMyShipConnector;
            if (connector != null && other != null)
            {
                int start = MyAPIGateway.Session.GameplayFrameCounter;
                while (MyAPIGateway.Session.GameplayFrameCounter - start < MAX_CONNECT_FRAMES)
                {
                    if (connector.Closed || other.Closed || AreLinked(connector, other))
                        yield break;
                    if (connector.Status == MyShipConnectorStatus.Connectable && connector.OtherConnector == other)
                        connector.Connect();
                    yield return JobStep.Next;
                }
                yield break;
            }

            var mechanical = (first as IMyMechanicalConnectionBlock) ?? (second as IMyMechanicalConnectionBlock);
            var top = (mechanical == first ? second : first) as IMyAttachableTopBlock;
            if (mechanical != null && top != null && !mechanical.MarkedForClose && !top.MarkedForClose)
                mechanical.Attach(top);
        }

        static void CollectGroups(IMyCubeGrid baseGrid, IMyCubeGrid topGrid)
        {
            BaseGroup.Clear();
            TopGroup.Clear();
            MyAPIGateway.GridGroups.GetGroup(baseGrid, GridLinkTypeEnum.Physical, BaseGroup);
            MyAPIGateway.GridGroups.GetGroup(topGrid, GridLinkTypeEnum.Physical, TopGroup);
        }

        // Moves the top's group so that its frame lands on the base's; or, when the top's group is held in place, the
        // base's group the opposite way. A joint free to turn is only turned as far as its axis asks.
        static void Bring(LinkFrames frames, bool gameAligns)
        {
            // A rotor or hinge base lines the grids up itself as it attaches (MyMotorStator.AlignGridsForAttach); a
            // piston or suspension does not, and joins whatever offset the head is at.
            if (gameAligns)
                return;
            MatrixD turn;
            if (frames.FreeTurn)
            {
                Vector3D from = frames.Second.Up, to = frames.First.Up;
                QuaternionD rotation;
                QuaternionD.CreateFromTwoVectors(ref from, ref to, out rotation);
                turn = MatrixD.CreateFromQuaternion(rotation);
            }
            else
                turn = Rotation(frames.Second, frames.First);
            Vector3D point = frames.Second.Translation, target = frames.First.Translation;
            if (!GridMoveEdits.IsAnchored(TopGroup))
                GridMoveEdits.Transform(TopGroup,
                    MatrixD.CreateTranslation(-point) * turn * MatrixD.CreateTranslation(target));
            else
                GridMoveEdits.Transform(BaseGroup,
                    MatrixD.CreateTranslation(-target) * MatrixD.Transpose(turn) * MatrixD.CreateTranslation(point));
        }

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
        internal static Vector3D WheelPoint(IMyAttachableTopBlock top)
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
