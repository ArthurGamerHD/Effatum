using System.Collections.Generic;
using System.Linq;
using BuildersToolkit.Common.Editing;
using VRage.Game;
using VRageMath;
using Xunit;

namespace Effatum.ShapeTests
{
    /// <summary>What must hold for every shape, whatever the weights: same result everywhere, rules obeyed.</summary>
    public sealed class ShapeInvariantTests
    {
        public static IEnumerable<object[]> Battery() => ShapeCase.Battery();

        // The client previews what the server builds from the same spec.
        [Theory]
        [MemberData(nameof(Battery))]
        public void SameEveryRun(string name)
        {
            ShapeCase shape = ShapeCase.Named(name);
            if (shape.Spec.Size.X * shape.Spec.Size.Y * shape.Spec.Size.Z > 20000)
                return;
            var first = new ShapeRun(shape.Spec);
            var second = new ShapeRun(shape.Spec);
            Assert.Equal(first.Blocks.Select(Key), second.Blocks.Select(Key));
        }

        [Theory]
        [MemberData(nameof(Battery))]
        public void UsesOnlyAllowedPieces(string name)
        {
            ShapeCase shape = ShapeCase.Named(name);
            var run = new ShapeRun(shape.Spec);
            var usable = new HashSet<(MyCubeTopology, MyBlockOrientation)>(
                run.Rules.Usable(ShapeRun.AllPieces, shape.Spec.Face).Select(p => (p.Topology, p.Orientation)));
            foreach (ShapeBlock block in run.Blocks.Where(b => !b.Column && b.Topology != MyCubeTopology.RoundSlope))
                Assert.True(usable.Contains((block.Topology, block.Orientation)),
                    shape.Name + ": " + block.Topology + " " + block.Orientation + " is not allowed by " + run.Rules.GetType().Name);
        }

        [Fact]
        public void ProfileShapesUseOnlyBlocksHalvesAndStraightSlopes()
        {
            var allowed = new[]
            {
                MyCubeTopology.Box, MyCubeTopology.HalfBox, MyCubeTopology.Slope, MyCubeTopology.Slope2Base,
                MyCubeTopology.Slope2Tip
            };
            foreach (ShapeCase shape in ShapeCase.All.Where(s => SmoothRules.For(s.Spec) is ProfileRules))
                foreach (ShapeBlock block in new ShapeRun(shape.Spec).Blocks)
                    if (!block.Column && block.Topology != MyCubeTopology.RoundSlope)
                        Assert.Contains(block.Topology, allowed);
        }

        [Theory]
        [MemberData(nameof(ShapeCase.Turned), MemberType = typeof(ShapeCase))]
        public void SameOnEveryFace(string first, string second)
        {
            ShapeCase a = ShapeCase.Named(first), b = ShapeCase.Named(second);
            ShapeMetrics one = new ShapeRun(a.Spec).Metrics, other = new ShapeRun(b.Spec).Metrics;
            Assert.Equal(one.Blocks, other.Blocks);
            Assert.Equal(one.Spikes, other.Spikes);
            Assert.Equal(one.Overfill, other.Overfill);
            Assert.Equal(one.Underfill, other.Underfill);
        }

        // However thin the wall, nothing shows through it.
        [Theory]
        [MemberData(nameof(Battery))]
        public void WallsAreClosed(string name)
        {
            ShapeCase shape = ShapeCase.Named(name);
            if (!shape.Spec.Hollow && shape.Spec.Kind != ShapeKind.Tube)
                return;
            Assert.Equal(0, new ShapeRun(shape.Spec).SeeThrough());
        }

        [Fact]
        public void ThinCylindersAreColumnsAndRoundSlopes()
        {
            var one = new ShapeRun(ShapeCase.Named("cylinder-1x4").Spec);
            Assert.Equal(4, one.Blocks.Count);
            Assert.All(one.Blocks, b => Assert.True(b.Column));
            foreach (string name in new[] { "cylinder-2x4", "disk-2", "cylinder-2x3-sideways" })
            {
                var two = new ShapeRun(ShapeCase.Named(name).Spec);
                Assert.Equal(4 * two.Box.Y, two.Blocks.Count);
                Assert.All(two.Blocks, b => Assert.Equal(MyCubeTopology.RoundSlope, b.Topology));
                // Each quarter's curve faces out: the slope it stands for leaves the outer corner empty.
                Assert.Equal(0, two.Metrics.Overfill);
            }
        }

        [Fact]
        public void CuboidIsExact()
        {
            ShapeMetrics metrics = new ShapeRun(ShapeCase.All.First(s => s.Name == "cuboid-10x6x8").Spec).Metrics;
            Assert.Equal(0, metrics.Overfill);
            Assert.Equal(0, metrics.Underfill);
            Assert.Equal(10 * 6 * 8, metrics.Blocks);
        }

        [Fact]
        public void UnsmoothedIsOneBlockPerCell()
        {
            ShapeSpec spec = ShapeCase.All.First(s => s.Name == "sphere-16").Spec;
            spec.Smooth = false;
            var blocks = new List<ShapeBlock>();
            ShapeCells.GetBlocks(spec, ShapeRun.AllPieces, blocks);
            var cells = new List<Vector3I>();
            ShapeCells.GetCells(spec, cells);
            Assert.Equal(cells, blocks.Select(b => b.Cell));
            Assert.All(blocks, b => Assert.Equal(MyCubeTopology.Box, b.Topology));
        }

        static string Key(ShapeBlock block) => block.Cell + " " + block.Topology + " " + block.Orientation;
    }
}
