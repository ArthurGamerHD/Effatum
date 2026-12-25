using System;
using System.Collections.Generic;
using VRageMath;

namespace BuildersToolkit.Server.Editing
{
    /// <summary>
    /// Finds how far each joint of a mechanism must go for two of its parts to meet: the bodies hang from fixed roots by
    /// joints that only turn or slide within limits, and closures are the pairs of frames that must coincide (joints
    /// that close a loop, and the pair being joined). Touches no game state, so it can run on a worker thread.
    /// Every point and axis is given in world space as the bodies stand at the start; each variable starts at zero.
    /// </summary>
    public sealed class LoopSolver
    {
        public const int NONE = -1;

        /// <summary>How far from parallel, in radians, still counts as met when nothing closer is found.</summary>
        public const double SLACK_ANGLE = 0.035;

        const double POSITION_TOLERANCE = 0.002;
        const double ANGLE_TOLERANCE = 0.002;
        const int MAX_ITERATIONS = 200;
        const int RESTARTS = 32;
        const double MAX_STEP = 0.5;
        const double MAX_DAMPING = 1e6;

        enum Motion
        {
            Fixed,
            Turn,
            Slide
        }

        enum Fit
        {
            Apart,
            Slack,
            Exact
        }

        struct Body
        {
            public int Parent;
            public Motion Motion;
            public int Variable;
            // -1 when the tree reaches the joint from its moving side.
            public double Sign;
            public Vector3D Pivot;
            public Vector3D Axis;
        }

        struct Closure
        {
            public int First;
            public int Second;
            public MatrixD FirstFrame;
            public MatrixD SecondFrame;
            public bool FreeTurn;
            public int SlideVariable;
        }

        readonly List<Body> _bodies = new List<Body>();
        readonly List<Closure> _closures = new List<Closure>();
        readonly List<double> _min = new List<double>();
        readonly List<double> _max = new List<double>();
        MatrixD[] _transforms;
        double[] _errors;
        double[,] _jacobian;
        uint _random = 2463534242;

        /// <summary>
        /// How far from meeting, in meters, still counts as met when nothing closer is found: joints under load sag at
        /// the end of a long arm, and the game's constraints take that up.
        /// </summary>
        public double Slack { get; set; } = 0.05;

        public int VariableCount => _min.Count;

        /// <summary>A joint's travel from where it stands; the limits are widened to hold zero.</summary>
        public int AddVariable(double min, double max)
        {
            _min.Add(Math.Min(min, 0));
            _max.Add(Math.Max(max, 0));
            return _min.Count - 1;
        }

        public int AddRoot()
        {
            return AddFixed(NONE);
        }

        public int AddFixed(int parent)
        {
            _bodies.Add(new Body { Parent = parent, Motion = Motion.Fixed, Variable = NONE });
            return _bodies.Count - 1;
        }

        /// <param name="inverted">The variable moves the parent relative to the new body, not the other way.</param>
        public int AddTurn(int parent, int variable, Vector3D pivot, Vector3D axis, bool inverted)
        {
            return AddMoving(parent, Motion.Turn, variable, pivot, axis, inverted);
        }

        /// <param name="inverted">The variable moves the parent relative to the new body, not the other way.</param>
        public int AddSlide(int parent, int variable, Vector3D axis, bool inverted)
        {
            return AddMoving(parent, Motion.Slide, variable, Vector3D.Zero, axis, inverted);
        }

        int AddMoving(int parent, Motion motion, int variable, Vector3D pivot, Vector3D axis, bool inverted)
        {
            _bodies.Add(new Body
            {
                Parent = parent, Motion = motion, Variable = variable, Sign = inverted ? -1 : 1, Pivot = pivot,
                Axis = Vector3D.Normalize(axis)
            });
            return _bodies.Count - 1;
        }

        /// <summary>
        /// The frame carried by the first body must meet the one carried by the second. The last closure added is the
        /// one <see cref="Gap"/> measures and <see cref="Path"/> closes gradually.
        /// </summary>
        /// <param name="freeTurn">Only the frames' points and Up axes must meet.</param>
        /// <param name="slideVariable">A variable that slides the first frame along its Up, or NONE.</param>
        public void AddClosure(int first, int second, MatrixD firstFrame, MatrixD secondFrame, bool freeTurn,
            int slideVariable)
        {
            _closures.Add(new Closure
            {
                First = first, Second = second, FirstFrame = firstFrame, SecondFrame = secondFrame,
                FreeTurn = freeTurn, SlideVariable = slideVariable
            });
        }

        /// <summary>
        /// The joint values that close every closure, exactly or else within <see cref="Slack"/>, or those that come
        /// nearest when none do.
        /// </summary>
        /// <returns>Whether every closure is closed, exactly or within the slack.</returns>
        public bool Solve(out double[] solution)
        {
            solution = new double[VariableCount];
            double bestCost;
            if (Descend(solution, _closures.Count, out bestCost))
                return true;

            // Stuck: against a limit, or lined up so that no joint brings the parts nearer at first (a straight arm).
            // Other starts, ever farther from where the joints stand; of those that close, the least motion wins.
            Fit bestFit = FitOf(_closures.Count);
            double bestTravel = Travel(solution);
            for (int attempt = 1; attempt <= RESTARTS; attempt++)
            {
                double reach = (double)attempt / RESTARTS;
                var start = new double[VariableCount];
                for (int i = 0; i < start.Length; i++)
                {
                    double low = Math.Max(_min[i], -Math.PI), high = Math.Min(_max[i], Math.PI);
                    start[i] = reach * (low + (high - low) * NextRandom());
                }
                double cost;
                Descend(start, _closures.Count, out cost);
                Fit fit = FitOf(_closures.Count);
                double travel = Travel(start);
                if (fit < bestFit || fit == bestFit && (fit == Fit.Apart ? cost >= bestCost : travel >= bestTravel))
                    continue;
                bestFit = fit;
                bestTravel = travel;
                bestCost = cost;
                solution = start;
            }
            return bestFit != Fit.Apart;
        }

        static double Travel(double[] values)
        {
            double travel = 0;
            foreach (double value in values)
                travel += value * value;
            return travel;
        }

        // Of the values last evaluated.
        Fit FitOf(int closures)
        {
            return IsClosed(closures) ? Fit.Exact
                : IsClosed(closures, Slack, SLACK_ANGLE) ? Fit.Slack
                : Fit.Apart;
        }

        /// <summary>
        /// The joint values on the way from the start to <paramref name="solution"/>, ending with it. The loops closed
        /// already stay closed all along, which a straight line between the two would not do.
        /// </summary>
        public List<double[]> Path(double[] solution, int steps)
        {
            var path = new List<double[]> { new double[VariableCount] };
            bool loops = _closures.Count > 1;
            for (int step = 1; loops && step < steps; step++)
            {
                var values = new double[VariableCount];
                for (int i = 0; i < values.Length; i++)
                    values[i] = solution[i] * step / steps;
                double cost;
                Descend(values, _closures.Count - 1, out cost);
                path.Add(values);
            }
            path.Add(solution);
            return path;
        }

        /// <summary>How far apart the last closure's frames are: in meters and radians.</summary>
        public void Gap(double[] values, out double distance, out double angle)
        {
            Evaluate(values, _closures.Count);
            int row = (_closures.Count - 1) * 6;
            distance = Length(_errors, row);
            angle = Length(_errors, row + 3);
        }

        /// <summary>Each body's world transform from where it stood at the start.</summary>
        public MatrixD[] Transforms(double[] values)
        {
            Place(values);
            return (MatrixD[])_transforms.Clone();
        }

        // Damped least squares (Levenberg-Marquardt), the joints at a limit and pushing on it left out of each step.
        bool Descend(double[] values, int closures, out double cost)
        {
            cost = Evaluate(values, closures);
            double damping = 1e-3;
            for (int iteration = 0; iteration < MAX_ITERATIONS; iteration++)
            {
                if (IsClosed(closures))
                    return true;
                double[] step = FindStep(values, closures, damping);
                if (step == null)
                    return false;
                var trial = new double[values.Length];
                for (int i = 0; i < trial.Length; i++)
                    trial[i] = Math.Max(_min[i], Math.Min(_max[i], values[i] + step[i]));
                double trialCost = Evaluate(trial, closures);
                if (trialCost < cost)
                {
                    bool stalled = cost - trialCost < cost * 1e-9;
                    Array.Copy(trial, values, values.Length);
                    cost = trialCost;
                    if (stalled)
                        return IsClosed(closures);
                    damping = Math.Max(damping * 0.3, 1e-9);
                    continue;
                }
                damping *= 4;
                Evaluate(values, closures);
                if (damping > MAX_DAMPING)
                    return false;
            }
            return IsClosed(closures);
        }

        double[] FindStep(double[] values, int closures, double damping)
        {
            FillJacobian(values, closures);
            int rows = closures * 6, columns = values.Length;
            var free = new bool[columns];
            for (int i = 0; i < columns; i++)
                free[i] = _max[i] > _min[i];
            var step = new double[columns];
            for (int round = 0; round <= columns; round++)
            {
                var system = new double[rows, rows + 1];
                double largest = 0;
                for (int r = 0; r < rows; r++)
                {
                    for (int c = r; c < rows; c++)
                    {
                        double sum = 0;
                        for (int i = 0; i < columns; i++)
                            if (free[i])
                                sum += _jacobian[r, i] * _jacobian[c, i];
                        system[r, c] = sum;
                        system[c, r] = sum;
                    }
                    system[r, rows] = _errors[r];
                    largest = Math.Max(largest, system[r, r]);
                }
                if (largest < 1e-12)
                    return null;
                for (int r = 0; r < rows; r++)
                    system[r, r] += damping * largest;
                double[] weights = SolveLinear(system, rows);

                bool blocked = false;
                double longest = 0;
                for (int i = 0; i < columns; i++)
                {
                    step[i] = 0;
                    if (!free[i])
                        continue;
                    for (int r = 0; r < rows; r++)
                        step[i] += _jacobian[r, i] * weights[r];
                    if (step[i] > 0 && values[i] >= _max[i] || step[i] < 0 && values[i] <= _min[i])
                    {
                        free[i] = false;
                        blocked = true;
                    }
                    longest = Math.Max(longest, Math.Abs(step[i]));
                }
                if (blocked)
                    continue;
                if (longest > MAX_STEP)
                    for (int i = 0; i < columns; i++)
                        step[i] *= MAX_STEP / longest;
                return step;
            }
            return null;
        }

        static double[] SolveLinear(double[,] system, int size)
        {
            for (int pivot = 0; pivot < size; pivot++)
            {
                int best = pivot;
                for (int r = pivot + 1; r < size; r++)
                    if (Math.Abs(system[r, pivot]) > Math.Abs(system[best, pivot]))
                        best = r;
                if (best != pivot)
                    for (int c = pivot; c <= size; c++)
                    {
                        double swapped = system[pivot, c];
                        system[pivot, c] = system[best, c];
                        system[best, c] = swapped;
                    }
                for (int r = pivot + 1; r < size; r++)
                {
                    double factor = system[r, pivot] / system[pivot, pivot];
                    for (int c = pivot; c <= size; c++)
                        system[r, c] -= factor * system[pivot, c];
                }
            }
            var result = new double[size];
            for (int r = size - 1; r >= 0; r--)
            {
                double sum = system[r, size];
                for (int c = r + 1; c < size; c++)
                    sum -= system[r, c] * result[c];
                result[r] = sum / system[r, r];
            }
            return result;
        }

        void Place(double[] values)
        {
            if (_transforms == null || _transforms.Length != _bodies.Count)
                _transforms = new MatrixD[_bodies.Count];
            for (int i = 0; i < _bodies.Count; i++)
            {
                Body body = _bodies[i];
                MatrixD parent = body.Parent == NONE ? MatrixD.Identity : _transforms[body.Parent];
                if (body.Motion == Motion.Fixed)
                {
                    _transforms[i] = parent;
                    continue;
                }
                double value = values[body.Variable] * body.Sign;
                MatrixD own = body.Motion == Motion.Slide
                    ? MatrixD.CreateTranslation(body.Axis * value)
                    : MatrixD.CreateTranslation(-body.Pivot) * MatrixD.CreateFromAxisAngle(body.Axis, value) *
                      MatrixD.CreateTranslation(body.Pivot);
                _transforms[i] = own * parent;
            }
        }

        // The motion that takes each second frame to its first: a shift and a turn, six rows a closure.
        double Evaluate(double[] values, int closures)
        {
            Place(values);
            if (_errors == null || _errors.Length != _closures.Count * 6)
                _errors = new double[_closures.Count * 6];
            double cost = 0;
            for (int i = 0; i < closures; i++)
            {
                MatrixD first, second;
                Frames(_closures[i], values, out first, out second);
                Vector3D shift = first.Translation - second.Translation;
                Vector3D turn = _closures[i].FreeTurn ? TurnBetween(second.Up, first.Up) : TurnBetween(second, first);
                Store(_errors, i * 6, shift);
                Store(_errors, i * 6 + 3, turn);
                cost += shift.LengthSquared() + turn.LengthSquared();
            }
            return cost;
        }

        void Frames(Closure closure, double[] values, out MatrixD first, out MatrixD second)
        {
            first = closure.FirstFrame;
            if (closure.SlideVariable != NONE)
                first.Translation += first.Up * values[closure.SlideVariable];
            first = first * _transforms[closure.First];
            second = closure.SecondFrame * _transforms[closure.Second];
        }

        bool IsClosed(int closures, double distance = POSITION_TOLERANCE, double angle = ANGLE_TOLERANCE)
        {
            for (int i = 0; i < closures; i++)
                if (Length(_errors, i * 6) > distance || Length(_errors, i * 6 + 3) > angle)
                    return false;
            return true;
        }

        // How each variable moves the second frame of each closure relative to the first.
        void FillJacobian(double[] values, int closures)
        {
            if (_jacobian == null || _jacobian.GetLength(0) != _errors.Length ||
                _jacobian.GetLength(1) != values.Length)
                _jacobian = new double[_errors.Length, values.Length];
            Array.Clear(_jacobian, 0, _jacobian.Length);
            for (int i = 0; i < closures; i++)
            {
                Closure closure = _closures[i];
                MatrixD first, second;
                Frames(closure, values, out first, out second);
                Vector3D? freeAxis = closure.FreeTurn ? first.Up : (Vector3D?)null;
                AddChain(closure.Second, i * 6, second.Translation, freeAxis, 1);
                AddChain(closure.First, i * 6, first.Translation, freeAxis, -1);
                if (closure.SlideVariable != NONE)
                    AddColumn(i * 6, closure.SlideVariable, -first.Up);
            }
        }

        void AddChain(int body, int row, Vector3D point, Vector3D? freeAxis, double side)
        {
            for (; body != NONE; body = _bodies[body].Parent)
            {
                Body joint = _bodies[body];
                if (joint.Motion == Motion.Fixed)
                    continue;
                MatrixD parent = joint.Parent == NONE ? MatrixD.Identity : _transforms[joint.Parent];
                Vector3D axis = Vector3D.TransformNormal(joint.Axis, parent) * (joint.Sign * side);
                if (joint.Motion == Motion.Slide)
                {
                    AddColumn(row, joint.Variable, axis);
                    continue;
                }
                AddColumn(row, joint.Variable, Vector3D.Cross(axis, point - Vector3D.Transform(joint.Pivot, parent)));
                if (freeAxis.HasValue)
                    axis -= freeAxis.Value * Vector3D.Dot(axis, freeAxis.Value);
                AddColumn(row + 3, joint.Variable, axis);
            }
        }

        void AddColumn(int row, int variable, Vector3D value)
        {
            _jacobian[row, variable] += value.X;
            _jacobian[row + 1, variable] += value.Y;
            _jacobian[row + 2, variable] += value.Z;
        }

        double NextRandom()
        {
            _random ^= _random << 13;
            _random ^= _random >> 17;
            _random ^= _random << 5;
            return _random / (double)uint.MaxValue;
        }

        static Vector3D TurnBetween(Vector3D from, Vector3D to)
        {
            Vector3D cross = Vector3D.Cross(from, to);
            double sine = cross.Length(), cosine = Vector3D.Dot(from, to);
            if (sine > 1e-9)
                return cross * (Math.Atan2(sine, cosine) / sine);
            return cosine > 0 ? Vector3D.Zero : Vector3D.CalculatePerpendicularVector(from) * Math.PI;
        }

        static Vector3D TurnBetween(MatrixD from, MatrixD to)
        {
            from.Translation = Vector3D.Zero;
            to.Translation = Vector3D.Zero;
            QuaternionD turn = QuaternionD.CreateFromRotationMatrix(MatrixD.Transpose(from) * to);
            var axis = new Vector3D(turn.X, turn.Y, turn.Z);
            if (turn.W < 0)
                axis = -axis;
            double sine = axis.Length();
            return sine < 1e-12 ? Vector3D.Zero : axis * (2 * Math.Atan2(sine, Math.Abs(turn.W)) / sine);
        }

        static void Store(double[] rows, int row, Vector3D value)
        {
            rows[row] = value.X;
            rows[row + 1] = value.Y;
            rows[row + 2] = value.Z;
        }

        static double Length(double[] rows, int row)
        {
            return Math.Sqrt(rows[row] * rows[row] + rows[row + 1] * rows[row + 1] + rows[row + 2] * rows[row + 2]);
        }
    }
}
