using System;
using System.Collections.Generic;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Server.Jobs;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;
using IMyLandingGear = SpaceEngineers.Game.ModAPI.IMyLandingGear;

namespace BuildersToolkit.Server.Editing
{
    /// <summary>Where two parts meet: a frame on each one's grid, in world space, which must coincide.</summary>
    public struct LinkFrames
    {
        public MatrixD First;
        public MatrixD Second;

        /// <summary>Only the frames' points and Up axes must meet: the joint turns about Up.</summary>
        public bool FreeTurn;

        /// <summary>A piston whose head goes on the first frame, which slides along Up with it; or null.</summary>
        public IMyPistonBase Piston;
    }

    /// <summary>
    /// Brings two parts of a mechanism together as its joints let it (Link's Allow loops): rotors and hinges turn,
    /// working pistons slide, all within their limits; locked rotors, pistons that are off, connectors and landing gear
    /// hold. Stations, and grids clamped to the terrain, stay put; with none, the heaviest grid does.
    /// The grids are posed each frame rather than driven by the rotors' motors, so rotors need no power, and the moving
    /// ones are out of the physics meanwhile: they pass through whatever is in the way.
    /// </summary>
    public sealed class LoopMotion
    {
        const double TURN_SPEED = 3.0;
        const double SLIDE_SPEED = 5.0;
        // How much faster than its average the eased motion is halfway.
        const double EASE_PEAK = 1.5;
        // A rotor's constraint, made again, takes the turn nearest the angle it had, so a rotor with limits must make
        // it again before half a turn, or it would count from the wrong side of them.
        const double LEG_TURN = 2.6;
        const int REJOIN_FRAMES = 3;
        const int MIN_FRAMES = 20;
        const int GRACE_FRAMES = 120;
        const int PATH_STEPS = 24;
        // Of a block's size: 0.375 m on a large grid, 0.075 m on a small one.
        const double SLACK = 0.15;
        const float AT_LIMIT = 0.002f;

        sealed class Link
        {
            public int First;
            public int Second;
            public IMyMechanicalConnectionBlock Joint;
        }

        struct Piston
        {
            public IMyPistonBase Block;
            public int Variable;
            public float Start;
            public float Velocity;
        }

        readonly IMyCubeBlock _first;
        readonly IMyCubeBlock _second;
        readonly bool _keepBases;
        readonly List<IMyCubeGrid> _grids = new List<IMyCubeGrid>();
        readonly Dictionary<IMyCubeGrid, int> _index = new Dictionary<IMyCubeGrid, int>();
        readonly List<Link> _links = new List<Link>();
        readonly List<bool> _anchored = new List<bool>();
        readonly List<Piston> _pistons = new List<Piston>();
        readonly List<bool> _slides = new List<bool>();
        readonly List<bool> _limited = new List<bool>();
        readonly LoopSolver _solver = new LoopSolver();
        // The solver's bodies are the grids in the order the joints reach them.
        readonly List<int> _order = new List<int>();
        int[] _group;
        MatrixD[] _start;
        Vector3D _origin;
        MatrixD _drift = MatrixD.Identity;
        List<double[]> _path;
        double[] _target;
        double[] _held;
        int _posedFrame = -1;
        List<IMyCubeGrid> _moving;

        /// <summary>
        /// The grids joined to either part, leaving out what the two parts hold now: linking them lets that go.
        /// </summary>
        /// <param name="keepBases">A head stays on the bases it hangs from, so those count.</param>
        public LoopMotion(IMyCubeBlock first, IMyCubeBlock second, bool keepBases)
        {
            _keepBases = keepBases;
            _first = first;
            _second = second;
            _solver.Slack = SLACK * Math.Min(first.CubeGrid.GridSize, second.CubeGrid.GridSize);
            AddGroup(first.CubeGrid);
            AddGroup(second.CubeGrid);
            for (int i = 0; i < _grids.Count; i++)
                FindLinks(i);
            _group = new int[_grids.Count];
            for (int i = 0; i < _group.Length; i++)
                _group[i] = i;
            foreach (Link link in _links)
            {
                int from = _group[link.Second], to = _group[link.First];
                for (int i = 0; from != to && i < _group.Length; i++)
                    if (_group[i] == from)
                        _group[i] = to;
            }
        }

        /// <summary>The two parts are joined another way: linking them closes a loop.</summary>
        public bool AreJoined => _group[_index[_first.CubeGrid]] == _group[_index[_second.CubeGrid]];

        /// <summary>Both parts are held in place, by a station or the terrain.</summary>
        public bool AreHeld => IsHeld(_first.CubeGrid) && IsHeld(_second.CubeGrid);

        public bool Solved { get; private set; }

        /// <summary>How far apart the parts still are at the best the joints can do, in meters and radians.</summary>
        public double Gap { get; private set; }

        public double GapAngle { get; private set; }

        /// <summary>Pistons left stopped, which would otherwise have gone on pushing against the new link.</summary>
        public int StoppedPistons { get; private set; }

        bool IsHeld(IMyCubeGrid grid)
        {
            int group = _group[_index[grid]];
            for (int i = 0; i < _group.Length; i++)
                if (_group[i] == group && _anchored[i])
                    return true;
            return false;
        }

        void AddGroup(IMyCubeGrid grid)
        {
            var group = new List<IMyCubeGrid>();
            MyAPIGateway.GridGroups.GetGroup(grid, GridLinkTypeEnum.Physical, group);
            if (!group.Contains(grid))
                group.Add(grid);
            foreach (IMyCubeGrid member in group)
            {
                if (_index.ContainsKey(member) || member.MarkedForClose)
                    continue;
                _index.Add(member, _grids.Count);
                _grids.Add(member);
                _anchored.Add(member.IsStatic);
            }
        }

        void FindLinks(int index)
        {
            foreach (IMyCubeBlock block in GridLinks.FatBlocks(_grids[index]))
            {
                int other;
                var joint = block as IMyMechanicalConnectionBlock;
                if (joint != null)
                {
                    if (joint.IsAttached && joint.Top != null && !IsPart(joint) && (_keepBases || !IsPart(joint.Top)) &&
                        joint.Top.CubeGrid != _grids[index] && _index.TryGetValue(joint.Top.CubeGrid, out other))
                        _links.Add(new Link { First = index, Second = other, Joint = joint });
                    continue;
                }
                IMyEntity lockedTo = GridLinks.LockedTo(block);
                if (lockedTo == null)
                    continue;
                var connector = block as IMyShipConnector;
                if (connector != null && (IsPart(connector) || IsPart(connector.OtherConnector) ||
                                          connector.EntityId > connector.OtherConnector.EntityId))
                    continue;
                var grid = lockedTo as IMyCubeGrid;
                if (grid == null)
                    _anchored[index] |= block is IMyLandingGear && !(lockedTo is IMyCharacter);
                else if (grid != _grids[index] && _index.TryGetValue(grid, out other))
                    _links.Add(new Link { First = index, Second = other });
            }
        }

        bool IsPart(IMyCubeBlock block)
        {
            return block == _first || block == _second;
        }

        /// <summary>
        /// Takes the mechanism as it stands. <see cref="Solve"/> then runs on a worker thread, and
        /// <see cref="Drive"/> moves the grids.
        /// </summary>
        public void Prepare(LinkFrames frames)
        {
            // World coordinates run to millions of meters: the solver works near the parts.
            _origin = frames.First.Translation;
            _start = new MatrixD[_grids.Count];
            for (int i = 0; i < _grids.Count; i++)
                _start[i] = Local(_grids[i].WorldMatrix);

            var variables = new Dictionary<Link, int>();
            var bodies = new int[_grids.Count];
            for (int i = 0; i < bodies.Length; i++)
                bodies[i] = LoopSolver.NONE;
            var used = new HashSet<Link>();
            var open = new Queue<int>();
            for (int i = 0; i < _grids.Count; i++)
                if (_anchored[i])
                    AddRoot(i, bodies, open);
            Reach(bodies, open, used, variables);
            for (int root = Heaviest(bodies); root >= 0; root = Heaviest(bodies))
            {
                AddRoot(root, bodies, open);
                Reach(bodies, open, used, variables);
            }

            foreach (Link link in _links)
            {
                if (used.Contains(link) || _anchored[link.First] && _anchored[link.Second])
                    continue;
                bool turns = Turns(link);
                MatrixD frame = link.Joint != null ? JointFrame(link) : _start[link.First];
                int variable = turns ? LoopSolver.NONE : VariableOf(link, variables);
                _solver.AddClosure(bodies[link.First], bodies[link.Second], frame, frame, turns, variable);
            }

            int slide = LoopSolver.NONE;
            if (frames.Piston != null && frames.Piston.IsWorking)
                slide = AddPiston(frames.Piston);
            _solver.AddClosure(bodies[_index[_first.CubeGrid]], bodies[_index[_second.CubeGrid]], Local(frames.First),
                Local(frames.Second), frames.FreeTurn, slide);
        }

        MatrixD Local(MatrixD world)
        {
            world.Translation -= _origin;
            return world;
        }

        void AddRoot(int grid, int[] bodies, Queue<int> open)
        {
            bodies[grid] = _solver.AddRoot();
            _order.Add(grid);
            open.Enqueue(grid);
        }

        int Heaviest(int[] bodies)
        {
            int heaviest = -1;
            float most = -1;
            for (int i = 0; i < _grids.Count; i++)
            {
                float mass = _grids[i].Physics != null ? _grids[i].Physics.Mass : 0;
                if (bodies[i] != LoopSolver.NONE || mass <= most)
                    continue;
                heaviest = i;
                most = mass;
            }
            return heaviest;
        }

        void Reach(int[] bodies, Queue<int> open, HashSet<Link> used, Dictionary<Link, int> variables)
        {
            while (open.Count > 0)
            {
                int grid = open.Dequeue();
                foreach (Link link in _links)
                {
                    bool inverted = link.Second == grid;
                    if (!inverted && link.First != grid)
                        continue;
                    int next = inverted ? link.First : link.Second;
                    if (bodies[next] != LoopSolver.NONE)
                        continue;
                    used.Add(link);
                    int variable = VariableOf(link, variables);
                    if (variable == LoopSolver.NONE)
                        bodies[next] = _solver.AddFixed(bodies[grid]);
                    else
                    {
                        MatrixD frame = JointFrame(link);
                        bodies[next] = link.Joint is IMyPistonBase
                            ? _solver.AddSlide(bodies[grid], variable, frame.Up, inverted)
                            : _solver.AddTurn(bodies[grid], variable, frame.Translation, frame.Up, inverted);
                    }
                    _order.Add(next);
                    open.Enqueue(next);
                }
            }
        }

        static bool Turns(Link link)
        {
            if (!(link.Joint is IMyMotorBase))
                return false;
            var stator = link.Joint as IMyMotorStator;
            return stator == null || !stator.RotorLock;
        }

        // The joint's variable: the head's turn about the base's Up, or its travel along it; NONE for a rigid link.
        int VariableOf(Link link, Dictionary<Link, int> variables)
        {
            int variable;
            if (variables.TryGetValue(link, out variable))
                return variable;
            variable = LoopSolver.NONE;
            var piston = link.Joint as IMyPistonBase;
            if (piston != null)
            {
                if (piston.IsWorking)
                    variable = AddPiston(piston);
            }
            else if (Turns(link))
            {
                double min = double.MinValue, max = double.MaxValue;
                var stator = link.Joint as IMyMotorStator;
                if (stator != null)
                {
                    // A stator's angle grows clockwise about its Up (MyMotorStator.ComputeCurrentAngle); with no limit
                    // the game gives float's extremes.
                    if (stator.UpperLimitRad < float.MaxValue)
                        min = stator.Angle - stator.UpperLimitRad;
                    if (stator.LowerLimitRad > float.MinValue)
                        max = stator.Angle - stator.LowerLimitRad;
                }
                variable = _solver.AddVariable(min, max);
                _slides.Add(false);
                _limited.Add(min > double.MinValue || max < double.MaxValue);
            }
            variables.Add(link, variable);
            return variable;
        }

        int AddPiston(IMyPistonBase piston)
        {
            float position = piston.CurrentPosition;
            int variable = _solver.AddVariable(piston.MinLimit - position, piston.MaxLimit - position);
            _slides.Add(true);
            _limited.Add(true);
            _pistons.Add(new Piston
            {
                Block = piston, Variable = variable, Start = position, Velocity = piston.Velocity
            });
            return variable;
        }

        // On the head as it stands, not on the base: a joint under load is never exactly where it should be, and
        // starting from the head's own place keeps it from jumping there.
        MatrixD JointFrame(Link link)
        {
            IMyAttachableTopBlock top = link.Joint.Top;
            Vector3D point = link.Joint is IMyMotorSuspension
                ? LinkEdit.WheelPoint(top)
                : LinkEdit.HeadPoint(top);
            MatrixD world = link.Joint.WorldMatrix;
            return Local(MatrixD.CreateWorld(point, world.Forward, world.Up));
        }

        /// <summary>Touches no game state: for a worker thread.</summary>
        public void Solve()
        {
            Solved = _solver.Solve(out _target);
            _path = _solver.Path(_target, PATH_STEPS);
            double gap, angle;
            _solver.Gap(_target, out gap, out angle);
            Gap = gap;
            GapAngle = angle;
        }

        public void Record(UndoHistory history)
        {
            history.RecordMotion(this);
            foreach (Piston piston in _pistons)
                history.RecordPiston(PistonDrive.Capture(piston.Block));
        }

        /// <summary>
        /// Moves the joints to where <see cref="Solve"/> found the parts to meet, over as many frames as it takes; then
        /// <see cref="IsClosed"/> tells whether they made it (a piston may be too weak).
        /// </summary>
        /// <param name="back">From there to where the joints stood before, for undo.</param>
        public IEnumerable<JobStep> Drive(bool back = false)
        {
            if (IsBroken())
                yield break;
            // Solving took a few frames: a moving ship is somewhere else by now. A held one is not.
            int root = _order[0];
            if (!_anchored[root])
                _drift = MatrixD.Invert(_start[root]) * Local(_grids[root].WorldMatrix);

            _moving = FindMoving();
            bool loose = CanLeavePhysics();
            int legs = loose ? Legs() : 1, leg = 0, frames = Math.Max(MIN_FRAMES, Frames());
            int start = MyAPIGateway.Session.GameplayFrameCounter, last = start - 1, rejoined = 0;
            try
            {
                if (loose)
                    SetPhysics(false);
                while (last - start < frames + GRACE_FRAMES)
                {
                    int frame = MyAPIGateway.Session.GameplayFrameCounter;
                    if (frame != last)
                    {
                        last = frame;
                        if (IsBroken())
                            yield break;
                        double time = Math.Min(1, (double)(frame - start) / frames);
                        double progress = time * time * (3 - 2 * time);
                        // Between legs the grids are back in the physics for a few frames, without slowing down.
                        if (progress < 1 && progress * legs >= leg + 1)
                        {
                            leg++;
                            rejoined = frame;
                            SetPhysics(true);
                            WakeRotors();
                        }
                        else if (rejoined > 0 && frame - rejoined >= REJOIN_FRAMES)
                        {
                            rejoined = 0;
                            SetPhysics(false);
                        }
                        _held = At(back ? 1 - progress : progress);
                        if (Hold() && time >= 1)
                            break;
                    }
                    yield return JobStep.Next;
                }
                if (!loose)
                    yield break;
                SetPhysics(true);
                foreach (var step in Rejoin())
                    yield return step;
            }
            finally
            {
                if (loose)
                    SetPhysics(true);
            }
        }

        // Lets the joints make their constraints again before anything pulls on them.
        IEnumerable<JobStep> Rejoin()
        {
            WakeRotors();
            int start = MyAPIGateway.Session.GameplayFrameCounter;
            while (MyAPIGateway.Session.GameplayFrameCounter - start < REJOIN_FRAMES)
            {
                Hold();
                yield return JobStep.Next;
            }
        }

        // A rotor whose constraint is gone no longer updates, and only makes it again when it does.
        void WakeRotors()
        {
            foreach (Link link in _links)
                if (link.Joint is IMyMotorStator && !link.Joint.MarkedForClose && IsMoving(link))
                    link.Joint.NeedsUpdate |= MyEntityUpdateEnum.EACH_FRAME;
        }

        List<IMyCubeGrid> FindMoving()
        {
            var moves = new bool[_order.Count];
            foreach (double[] values in _path)
            {
                MatrixD[] transforms = _solver.Transforms(values);
                for (int body = 0; body < moves.Length; body++)
                    moves[body] |= !IsIdentity(transforms[body]);
            }
            var moving = new List<IMyCubeGrid>();
            for (int body = 0; body < moves.Length; body++)
                if (moves[body])
                    moving.Add(_grids[_order[body]]);
            return moving;
        }

        static bool IsIdentity(MatrixD matrix)
        {
            return matrix.Translation.LengthSquared() < 1e-10 && matrix.Right.X + matrix.Up.Y + matrix.Backward.Z > 3 - 1e-10;
        }

        bool IsMoving(Link link)
        {
            return _moving.Contains(_grids[link.First]) || _moving.Contains(_grids[link.Second]);
        }

        // A grid out of the physics loses its constraints. Rotors, hinges and pistons make theirs again; connectors,
        // landing gear and suspensions do not, and would hold nothing while still showing as locked.
        bool CanLeavePhysics()
        {
            // As they are now: an undo may come long after the links were found.
            foreach (IMyCubeGrid grid in _moving)
            foreach (IMyCubeBlock block in GridLinks.FatBlocks(grid))
            {
                var suspension = block as IMyMotorSuspension;
                var top = block as IMyAttachableTopBlock;
                if (GridLinks.LockedTo(block) != null || suspension != null && suspension.IsAttached ||
                    top != null && top.Base is IMyMotorSuspension)
                    return false;
            }
            return true;
        }

        void SetPhysics(bool enabled)
        {
            foreach (IMyCubeGrid grid in _moving)
                if (!grid.MarkedForClose && grid.Physics != null && grid.Physics.Enabled != enabled)
                    grid.Physics.Enabled = enabled;
        }

        int Legs()
        {
            double most = 0;
            for (int i = 0; i < _target.Length; i++)
                if (!_slides[i] && _limited[i])
                    most = Math.Max(most, Math.Abs(_target[i]));
            return Math.Max(1, (int)Math.Ceiling(most / LEG_TURN));
        }

        bool IsBroken()
        {
            foreach (IMyCubeGrid grid in _grids)
                if (grid.MarkedForClose)
                    return true;
            foreach (Piston piston in _pistons)
                if (piston.Block.MarkedForClose)
                    return true;
            return false;
        }

        int Frames()
        {
            double seconds = 0;
            for (int i = 0; i < _slides.Count; i++)
            {
                double travel = 0;
                for (int step = 1; step < _path.Count; step++)
                    travel += Math.Abs(_path[step][i] - _path[step - 1][i]);
                double speed = _slides[i] ? SLIDE_SPEED : TURN_SPEED;
                foreach (Piston piston in _pistons)
                    if (piston.Variable == i)
                        speed = Math.Max(0.01, Math.Min(speed, piston.Block.MaxVelocity * 0.9 / EASE_PEAK));
                seconds = Math.Max(seconds, travel / speed);
            }
            return (int)Math.Ceiling(seconds * 60);
        }

        double[] At(double progress)
        {
            double place = progress * (_path.Count - 1);
            int step = Math.Min((int)place, _path.Count - 2);
            double part = place - step;
            var values = new double[_target.Length];
            for (int i = 0; i < values.Length; i++)
                values[i] = _path[step][i] + (_path[step + 1][i] - _path[step][i]) * part;
            return values;
        }

        /// <summary>
        /// Keeps the mechanism where <see cref="Drive"/> last put it, against gravity; call it each frame.
        /// </summary>
        /// <returns>Whether every piston is where it should be.</returns>
        public bool Hold()
        {
            int frame = MyAPIGateway.Session.GameplayFrameCounter;
            if (_held == null || frame == _posedFrame || IsBroken())
                return false;
            _posedFrame = frame;
            bool arrived = true;
            foreach (Piston piston in _pistons)
                arrived &= PistonDrive.Steer(piston.Block, piston.Start + _held[piston.Variable]);
            MatrixD[] transforms = _solver.Transforms(Actual());
            for (int body = 0; body < _order.Count; body++)
            {
                int index = _order[body];
                IMyCubeGrid grid = _grids[index];
                if (_anchored[index])
                    continue;
                MatrixD world = MatrixD.Orthogonalize(_start[index] * transforms[body] * _drift);
                world.Translation += _origin;
                grid.WorldMatrix = world;
                if (grid.Physics == null)
                    continue;
                grid.Physics.LinearVelocity = Vector3.Zero;
                grid.Physics.AngularVelocity = Vector3.Zero;
            }
            return arrived;
        }

        // The held values with the pistons where they really are: their heads can be nowhere else.
        double[] Actual()
        {
            var values = (double[])_held.Clone();
            foreach (Piston piston in _pistons)
                values[piston.Variable] = piston.Block.CurrentPosition - piston.Start;
            return values;
        }

        /// <summary>Whether the parts now meet.</summary>
        public bool IsClosed()
        {
            if (_held == null || IsBroken())
                return false;
            double gap, angle;
            _solver.Gap(Actual(), out gap, out angle);
            Gap = gap;
            GapAngle = angle;
            return gap <= _solver.Slack && angle <= LoopSolver.SLACK_ANGLE;
        }

        /// <summary>
        /// Gives the pistons their velocity back where it only holds them at a limit; elsewhere it would push the new
        /// loop apart, so they stay stopped.
        /// </summary>
        public void Release()
        {
            foreach (Piston piston in _pistons)
            {
                IMyPistonBase block = piston.Block;
                if (block.MarkedForClose)
                    continue;
                bool resting = piston.Velocity > 0
                    ? block.CurrentPosition >= block.MaxLimit - AT_LIMIT
                    : block.CurrentPosition <= block.MinLimit + AT_LIMIT;
                block.Velocity = resting ? piston.Velocity : 0f;
                if (!resting && piston.Velocity != 0)
                    StoppedPistons++;
            }
        }
    }
}
