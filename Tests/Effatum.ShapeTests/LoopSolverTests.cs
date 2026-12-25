using System;
using BuildersToolkit.Server.Editing;
using VRageMath;
using Xunit;

namespace Effatum.ShapeTests
{
    public class LoopSolverTests
    {
        const double FREE = 1e9;

        static MatrixD Frame(Vector3D point, Vector3D up)
        {
            return MatrixD.CreateWorld(point, Vector3D.CalculatePerpendicularVector(up), up);
        }

        // An arm along +X of 5 m links turning about Z, its free end to meet a pin at target.
        static LoopSolver Arm(int links, double limit, Vector3D target)
        {
            var solver = new LoopSolver();
            int root = solver.AddRoot(), body = root;
            for (int i = 0; i < links; i++)
                body = solver.AddTurn(body, solver.AddVariable(-limit, limit), new Vector3D(5 * i, 0, 0), Vector3D.UnitZ, false);
            solver.AddClosure(root, body, Frame(target, Vector3D.UnitZ), Frame(new Vector3D(5 * links, 0, 0), Vector3D.UnitZ),
                true, LoopSolver.NONE);
            return solver;
        }

        static void AssertClosed(LoopSolver solver, double[] values)
        {
            double distance, angle;
            solver.Gap(values, out distance, out angle);
            Assert.True(distance < 0.003 && angle < 0.003, distance + " m, " + angle + " rad");
        }

        [Theory]
        [InlineData(2, 6, 4)]
        [InlineData(2, -5, 5)]
        [InlineData(3, 2, -9)]
        [InlineData(5, -10, 0)]
        public void RotorArmReachesPin(int links, double x, double y)
        {
            LoopSolver solver = Arm(links, FREE, new Vector3D(x, y, 0));
            Assert.True(solver.Solve(out double[] values));
            AssertClosed(solver, values);
        }

        [Fact]
        public void StraightArmFoldsTowardsItsBase()
        {
            LoopSolver solver = Arm(2, FREE, new Vector3D(7, 0, 0));
            Assert.True(solver.Solve(out double[] values));
            AssertClosed(solver, values);
        }

        [Fact]
        public void OutOfReachIsRefusedAtTheNearest()
        {
            LoopSolver solver = Arm(2, FREE, new Vector3D(0, 13, 0));
            Assert.False(solver.Solve(out double[] values));
            solver.Gap(values, out double distance, out _);
            Assert.InRange(distance, 2.99, 3.05);
        }

        [Fact]
        public void OffAxisIsRefused()
        {
            Assert.False(Arm(3, FREE, new Vector3D(6, 4, 1)).Solve(out _));
        }

        // Measured in game: a hinge arm hung from two rotors that sag 0.0009 rad misses its rotor by 13 mm.
        [Fact]
        public void SaggingHingeArmReachesItsRotor()
        {
            var solver = new LoopSolver();
            int root = solver.AddRoot();
            var up = new Vector3D(0.0009, 1, 0);
            int held = solver.AddTurn(root, solver.AddVariable(-FREE, FREE), new Vector3D(0.0015, 2.9209, -5), up, false);
            int arm = solver.AddTurn(held, solver.AddVariable(-2.27, 0.875), new Vector3D(-0.0036, 5.4207, 7.5), up, false);
            MatrixD second = Frame(new Vector3D(-0.0043, 2.9209, 5), up);
            solver.AddClosure(root, held, second, second, true, LoopSolver.NONE);
            solver.AddClosure(root, arm, Frame(new Vector3D(12.5, 2.9209, 7.5), Vector3D.Up),
                Frame(new Vector3D(8.0014, 2.9127, 17.0984), up), true, LoopSolver.NONE);
            Assert.True(solver.Solve(out double[] values));
            solver.Gap(values, out double distance, out _);
            Assert.InRange(distance, 0.003, 0.02);
            Assert.InRange(Math.Abs(values[0]), 0, 0.01);
            Assert.Equal(0.875, Math.Abs(values[1]), 1);
        }

        [Fact]
        public void BeyondTheSlackIsRefused()
        {
            foreach (double slack in new[] { 0.075, 0.375 })
            {
                LoopSolver within = Arm(2, FREE, new Vector3D(0, 10 + slack * 0.9, 0));
                LoopSolver beyond = Arm(2, FREE, new Vector3D(0, 10 + slack * 1.1, 0));
                within.Slack = slack;
                beyond.Slack = slack;
                Assert.True(within.Solve(out _));
                Assert.False(beyond.Solve(out _));
            }
        }

        [Fact]
        public void ExactIsPreferredToTheSlack()
        {
            LoopSolver solver = Arm(2, FREE, new Vector3D(9.8, 0, 0));
            solver.Slack = 0.375;
            Assert.True(solver.Solve(out double[] values));
            AssertClosed(solver, values);
        }

        [Fact]
        public void LimitsHold()
        {
            const double LIMIT = 0.6;
            Assert.False(Arm(2, LIMIT, new Vector3D(0, 5, 0)).Solve(out double[] blocked));
            LoopSolver solver = Arm(4, LIMIT, new Vector3D(15, 8, 0));
            Assert.True(solver.Solve(out double[] values));
            foreach (double value in blocked)
                Assert.InRange(value, -LIMIT, LIMIT);
            foreach (double value in values)
                Assert.InRange(value, -LIMIT, LIMIT);
        }

        [Fact]
        public void PistonOnlySlidesAlongItsAxis()
        {
            foreach (bool aligned in new[] { true, false })
            {
                var solver = new LoopSolver();
                int root = solver.AddRoot();
                int head = solver.AddSlide(root, solver.AddVariable(0, 10), Vector3D.Up, false);
                solver.AddClosure(root, head, Frame(new Vector3D(aligned ? 0 : 1, 4, 0), Vector3D.Up), Frame(Vector3D.Zero, Vector3D.Up),
                    false, LoopSolver.NONE);
                Assert.Equal(aligned, solver.Solve(out double[] values));
                Assert.Equal(4, values[0], 2);
            }
        }

        [Fact]
        public void LinkedPistonExtendsToItsHead()
        {
            var solver = new LoopSolver();
            int root = solver.AddRoot();
            solver.AddClosure(root, root, Frame(Vector3D.Zero, Vector3D.Up), Frame(new Vector3D(0, 3, 0), Vector3D.Up), false,
                solver.AddVariable(0, 10));
            Assert.True(solver.Solve(out double[] values));
            Assert.Equal(3, values[0], 2);
        }

        [Fact]
        public void InvertedJointMovesTheOtherWay()
        {
            var solver = new LoopSolver();
            int root = solver.AddRoot();
            int body = solver.AddTurn(root, solver.AddVariable(-0.1, FREE), Vector3D.Zero, Vector3D.Up, true);
            Vector3D end = Vector3D.TransformNormal(Vector3D.Right, MatrixD.CreateFromAxisAngle(Vector3D.Up, -1));
            solver.AddClosure(root, body, Frame(end * 5, Vector3D.Up), Frame(Vector3D.Right * 5, Vector3D.Up), true, LoopSolver.NONE);
            Assert.True(solver.Solve(out double[] values));
            Assert.Equal(1, values[0], 2);
        }

        // Two arms of a parallelogram, already joined by a bar, must stay joined while the bar's end goes to a pin.
        [Fact]
        public void PathKeepsClosedLoopsClosed()
        {
            var solver = new LoopSolver();
            int root = solver.AddRoot();
            int left = solver.AddTurn(root, solver.AddVariable(-FREE, FREE), Vector3D.Zero, Vector3D.UnitZ, false);
            int right = solver.AddTurn(root, solver.AddVariable(-FREE, FREE), new Vector3D(10, 0, 0), Vector3D.UnitZ, false);
            int bar = solver.AddTurn(left, solver.AddVariable(-FREE, FREE), new Vector3D(0, 5, 0), Vector3D.UnitZ, false);
            MatrixD joint = Frame(new Vector3D(10, 5, 0), Vector3D.UnitZ);
            solver.AddClosure(right, bar, joint, joint, true, LoopSolver.NONE);
            var target = new Vector3D(12 + 5 * Math.Sin(0.9), 5 * Math.Cos(0.9), 0);
            solver.AddClosure(root, bar, Frame(target, Vector3D.UnitZ), Frame(new Vector3D(12, 5, 0), Vector3D.UnitZ), true, LoopSolver.NONE);
            Assert.True(solver.Solve(out double[] values));
            var path = solver.Path(values, 10);
            Assert.Equal(11, path.Count);
            foreach (double[] step in path)
            {
                MatrixD[] bodies = solver.Transforms(step);
                Assert.True(Vector3D.Distance(Vector3D.Transform(joint.Translation, bodies[right]),
                    Vector3D.Transform(joint.Translation, bodies[bar])) < 0.003);
            }
        }
    }
}
