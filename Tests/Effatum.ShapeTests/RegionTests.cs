using System.Collections.Generic;
using System.Linq;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Grids;
using VRage.Game;
using VRageMath;
using Xunit;

namespace Effatum.ShapeTests
{
    /// <summary>The editor's operations on a selection: which cells they take, and what they paint.</summary>
    public sealed class RegionTests
    {
        static BoundingBoxI Box(int x0, int y0, int z0, int x1, int y1, int z1) =>
            new BoundingBoxI(new Vector3I(x0, y0, z0), new Vector3I(x1, y1, z1));

        static IEnumerable<Vector3I> Cells(BoundingBoxI box) =>
            RegionCells.Fill(new[] { box }, FillMode.All);

        static GridCells Solid(BoundingBoxI box, IEnumerable<Vector3I> taken)
        {
            var grid = new GridCells(box);
            foreach (Vector3I cell in taken)
                grid.Set(cell, true, GridCells.ALL_SIDES);
            return grid;
        }

        static IEnumerable<Vector3I> Shell(BoundingBoxI box) =>
            RegionCells.Fill(new[] { box }, FillMode.Outline);

        [Fact]
        public void DirectionsPairWithTheirOpposites()
        {
            for (int i = 0; i < 6; i++)
                Assert.Equal(-Base6Directions.IntDirections[i], Base6Directions.IntDirections[i ^ 1]);
        }

        [Fact]
        public void MergeKeepsEveryCellOnce()
        {
            List<Vector3I> cells = Cells(Box(-2, 0, 1, 3, 4, 5)).ToList();
            Assert.Single(CellBoxes.Merge(cells));
            cells.RemoveAll(cell => RegionPaint.Hash(cell.X, cell.Y, cell.Z, 1) < 0.3f);
            List<Vector3I> merged = CellBoxes.Merge(cells).SelectMany(Cells).ToList();
            Assert.Equal(cells.Count, merged.Count);
            Assert.True(new HashSet<Vector3I>(cells).SetEquals(merged));
        }

        [Fact]
        public void FillModes()
        {
            var regions = new[] { Box(0, 0, 0, 4, 1, 4), Box(0, 2, 0, 4, 4, 4) };
            Assert.Equal(125, RegionCells.Fill(regions, FillMode.All).Count);
            Assert.Equal(125 - 27, RegionCells.Fill(regions, FillMode.Outline).Count);
            Assert.Equal(16 * 5, RegionCells.Fill(regions, FillMode.Walls).Count);
            Assert.All(RegionCells.Fill(regions, FillMode.Top), cell => Assert.Equal(4, cell.Y));
            Assert.Equal(25, RegionCells.Fill(regions, FillMode.Bottom).Count(cell => cell.Y == 0));
        }

        [Fact]
        public void UnionDoesNotRepeatCells()
        {
            // c' = 2 - c on X: cells 0..3 become -1..2.
            var mirror = new CellTransform(GridRotation.Mirror(Vector3I.UnitX), new Vector3I(2, 0, 0));
            List<BoundingBoxI> union = RegionCells.Union(new[] { Box(0, 0, 0, 3, 1, 1) }, new[] { mirror });
            Assert.Equal(5 * 4, CellBoxes.Volume(union));
            Assert.True(new HashSet<Vector3I>(union.SelectMany(Cells)).SetEquals(Cells(Box(-1, 0, 0, 3, 1, 1))));
        }

        [Fact]
        public void UnreachableIsTheInsideOfAClosedRoom()
        {
            BoundingBoxI room = Box(0, 0, 0, 4, 4, 4);
            List<Vector3I> shell = Shell(room).ToList();
            GridCells closed = Solid(Box(-1, -1, -1, 5, 5, 5), shell);
            Assert.Equal(27, RegionCells.Unreachable(closed, new[] { room }).Count);
            shell.Remove(new Vector3I(2, 4, 2));
            GridCells open = Solid(Box(-1, -1, -1, 5, 5, 5), shell);
            Assert.Empty(RegionCells.Unreachable(open, new[] { room }));
        }

        [Fact]
        public void UnreachableGoesThroughOpenSidesOnly()
        {
            BoundingBoxI room = Box(0, 0, 0, 2, 2, 2);
            GridCells grid = Solid(Box(-1, -1, -1, 3, 3, 3), Shell(room));
            int up = System.Array.IndexOf(Base6Directions.IntDirections, Vector3I.Up);
            grid.Set(new Vector3I(1, 2, 1), true, GridCells.ALL_SIDES & ~(1 << up));
            Assert.Single(RegionCells.Unreachable(grid, new[] { room }));
            grid.Set(new Vector3I(1, 2, 1), true, GridCells.ALL_SIDES & ~(1 << up) & ~(1 << (up ^ 1)));
            Assert.Empty(RegionCells.Unreachable(grid, new[] { room }));
        }

        [Fact]
        public void GapsCloseHolesAndSlitsButNotCorners()
        {
            // A floor three deep with a 1x1 hole and a two-wide trench, and a wall on it.
            List<Vector3I> cells = Cells(Box(0, 0, 0, 15, 2, 15)).ToList();
            cells.RemoveAll(cell => cell.X == 3 && cell.Z == 3 && cell.Y > 0);
            cells.RemoveAll(cell => (cell.X == 8 || cell.X == 9) && cell.Y > 0);
            cells.AddRange(Cells(Box(0, 3, 15, 15, 8, 15)));
            GridCells grid = Solid(Box(-4, -4, -4, 19, 12, 19), cells);
            var selection = new[] { Box(0, 0, 0, 15, 8, 15) };
            List<Vector3I> one = RegionCells.Gaps(grid, selection, 1);
            Assert.True(new HashSet<Vector3I>(one).SetEquals(new[] { new Vector3I(3, 1, 3), new Vector3I(3, 2, 3) }));
            List<Vector3I> two = RegionCells.Gaps(grid, selection, 2);
            Assert.Equal(2 + 2 * 2 * 16, two.Count);
            Assert.All(two, cell => Assert.True(cell.Y < 3));
        }

        [Fact]
        public void NearestFillsTowardsEachSource()
        {
            var sources = new[] { new Vector3I(0, 0, 0), new Vector3I(9, 0, 0) };
            GridCells grid = Solid(Box(0, 0, 0, 9, 0, 0), sources);
            var nearest = RegionCells.Nearest(grid, new[] { Box(0, 0, 0, 9, 0, 0) }, sources);
            Assert.Equal(8, nearest.Count);
            Assert.All(nearest, pair => Assert.Equal(pair.Key.X < 5 ? 0 : 9, pair.Value.X));
        }

        [Theory]
        [InlineData(1, 5 * 5 * 5)]
        [InlineData(2, 3 * 3 * 3)]
        public void DepthsLeaveTheWall(int wall, int inside)
        {
            BoundingBoxI cube = Box(0, 0, 0, 6, 6, 6);
            GridCells grid = Solid(Box(-1, -1, -1, 7, 7, 7), Cells(cube));
            byte[] depths = RegionCells.Depths(grid, wall, true);
            Assert.Equal(inside, Cells(cube).Count(cell => depths[grid.Index(cell)] == 0));
        }

        [Theory]
        [InlineData(true, 7 * 7 * 7 - 7)]
        [InlineData(false, 7 * 7 * 7)]
        public void ArmorOnlyKeepsArmorAroundAMachine(bool armorOnly, int inside)
        {
            BoundingBoxI cube = Box(0, 0, 0, 8, 8, 8);
            GridCells grid = Solid(Box(-1, -1, -1, 9, 9, 9), Cells(cube));
            var machine = new Vector3I(4, 4, 4);
            grid.Set(machine, false, 0);
            byte[] depths = RegionCells.Depths(grid, 1, armorOnly);
            Assert.Equal(inside, Cells(cube).Count(cell => (!armorOnly || cell != machine) &&
                                                           depths[grid.Index(cell)] == 0));
        }

        [Fact]
        public void StrutsHoldWhatWouldComeLoose()
        {
            BoundingBoxI cube = Box(0, 0, 0, 8, 8, 8);
            GridCells grid = Solid(Box(-1, -1, -1, 9, 9, 9), Cells(cube));
            var kept = new HashSet<Vector3I>(Shell(cube)) { new Vector3I(4, 5, 4) };
            var removed = new bool[grid.Count];
            foreach (Vector3I cell in Cells(cube).Where(cell => !kept.Contains(cell)))
                removed[grid.Index(cell)] = true;
            HashSet<Vector3I> struts = RegionCells.Struts(grid, removed);
            Assert.Equal(2, struts.Count);
            foreach (Vector3I cell in struts)
                removed[grid.Index(cell)] = false;
            Assert.Empty(RegionCells.Struts(grid, removed));
        }

        [Fact]
        public void RanksAreEven()
        {
            float[] values = Cells(Box(0, 0, 0, 9, 9, 9))
                .Select(cell => RegionPaint.Noise(cell, NoiseKind.Smooth, 4f, 3, 7)).ToArray();
            Assert.All(values, value => Assert.InRange(value, 0f, 1f));
            Assert.Equal(300, RegionPaint.Ranks(values).Count(rank => rank < 0.3f));
        }

        [Fact]
        public void GradientRunsAcrossTheBounds()
        {
            BoundingBoxI box = Box(0, 0, 0, 10, 4, 4);
            Assert.Equal(new[] { 0f, 0.5f, 1f }, new[] { 0, 5, 10 }.Select(x => At(box, new Vector3(x, 2, 1),
                GradientShape.Linear, 90, 0)));
            Assert.Equal(1f, At(box, new Vector3(7, 4, 3), GradientShape.Linear, 0, 90));
            // Forward is -Z.
            Assert.Equal(1f, At(box, new Vector3(7, 4, 0), GradientShape.Linear, 0, 0));
            Assert.Equal(0f, At(box, new Vector3(5, 2, 2), GradientShape.RadialSphere, 0, 0));
            Assert.Equal(new[] { 0f, 0.5f, 1f }, new[] { 0f, 0.5f, 1f }
                .Select(t => RegionPaint.Progress(t, GradientMethod.Stripes, 3)));
        }

        [Fact]
        public void TheSunLightsTheTopAndIsBlocked()
        {
            List<Vector3I> cells = Cells(Box(0, 0, 0, 8, 0, 8)).ToList();
            cells.Add(new Vector3I(4, 5, 4));
            ShapedCells grid = Whole(Box(-3, -3, -3, 11, 8, 11), cells);
            var sun = new ShadeSettings { Sun = true, Light = Vector3.Up, Ambient = 0f };
            var open = new Vector3I(2, 0, 2);
            var shaded = new Vector3I(4, 0, 4);
            Assert.True(RegionShade.Light(grid, open, open, sun) > 0.4f);
            Assert.Equal(0f, RegionShade.Light(grid, shaded, shaded, sun));
            var occlusion = new ShadeSettings { Occlusion = 1f };
            Assert.True(RegionShade.Light(grid, open, open, occlusion) <= 1f);
        }

        [Fact]
        public void BuriedBlocksHaveNoLight()
        {
            ShapedCells grid = Whole(Box(-1, -1, -1, 3, 3, 3), Cells(Box(0, 0, 0, 2, 2, 2)));
            Assert.True(RegionShade.Light(grid, Vector3I.One, Vector3I.One, new ShadeSettings()) < 0f);
        }

        static ShapedCells Whole(BoundingBoxI box, IEnumerable<Vector3I> cells)
        {
            var shaped = new ShapedCells(box);
            foreach (Vector3I cell in cells)
                shaped.Set(cell, ArmorShapes.Piece(MyCubeTopology.Box, MyBlockOrientation.Identity));
            return shaped;
        }

        static readonly ShadeSettings Slanting = new ShadeSettings
            { Sun = true, Light = Vector3.Normalize(new Vector3(0.3f, 1f, 0.6f)), Ambient = 0.4f, Occlusion = 0.6f };

        // A 1:1 and a 1:2 ramp, wide enough that the middle does not see the ends.
        [Fact]
        public void EveryPieceOfARampIsAsBright()
        {
            var steep = new ShapedCells(Box(-4, -4, -4, 12, 12, 12));
            var shallow = new ShapedCells(Box(-4, -4, -4, 12, 12, 20));
            ArmorPiece box = ArmorShapes.Piece(MyCubeTopology.Box, MyBlockOrientation.Identity);
            ArmorPiece slope = Turned(MyCubeTopology.Slope, new Vector3(0f, 1f, 1f));
            ArmorPiece slopeBase = Turned(MyCubeTopology.Slope2Base, new Vector3(0f, 2f, 1f));
            ArmorPiece slopeTip = Turned(MyCubeTopology.Slope2Tip, new Vector3(0f, 2f, 1f));
            for (int x = 0; x < 9; x++)
            for (int y = 0; y < 8; y++)
            {
                for (int z = 0; z < 8 - y; z++)
                    steep.Set(new Vector3I(x, y, z), z == 7 - y ? slope : box);
                for (int z = 0; z < 2 * (8 - y); z++)
                    shallow.Set(new Vector3I(x, y, z), z == 15 - 2 * y ? slopeTip : z == 14 - 2 * y ? slopeBase : box);
            }
            AssertAlike(Enumerable.Range(1, 6).Select(y => Light(steep, new Vector3I(4, y, 7 - y))));
            AssertAlike(Enumerable.Range(1, 6).SelectMany(y => new[]
                { Light(shallow, new Vector3I(4, y, 15 - 2 * y)), Light(shallow, new Vector3I(4, y, 14 - 2 * y)) }));
        }

        [Fact]
        public void ABlockSeenOnlyPastASlopeHasLight()
        {
            var cells = new ShapedCells(Box(-4, -4, -4, 6, 6, 6));
            ArmorPiece slope = Turned(MyCubeTopology.Slope, new Vector3(0f, 1f, 1f));
            foreach (Vector3I cell in Cells(Box(0, 0, 0, 2, 2, 2)))
                cells.Set(cell, ArmorShapes.Piece(MyCubeTopology.Box, MyBlockOrientation.Identity));
            cells.Set(new Vector3I(1, 1, 2), slope);
            Assert.True(Light(cells, Vector3I.One) >= 0f);
        }

        [Fact]
        public void ABlockBehindAMachineIsSeenButNotItsBuriedNeighbour()
        {
            ShapedCells cells = Whole(Box(-4, -4, -4, 8, 8, 8), Cells(Box(0, 0, 0, 4, 4, 4)));
            cells.SetWhole(new Vector3I(2, 4, 2), true);
            Assert.True(Light(cells, new Vector3I(2, 3, 2)) > 0f);
            Assert.True(Light(cells, new Vector3I(2, 2, 2)) < 0f);
        }

        static float Light(ShapedCells cells, Vector3I cell)
        {
            return RegionShade.Light(cells, cell, cell, Slanting);
        }

        static void AssertAlike(IEnumerable<float> lights)
        {
            List<float> all = lights.ToList();
            Assert.True(all.Min() > 0f && all.Max() - all.Min() < 0.02f, string.Join(" ", all));
        }

        static ArmorPiece Turned(MyCubeTopology topology, Vector3 normal)
        {
            return ArmorShapes.Pieces(new[] { topology }).First(piece =>
                Vector3.Dot(piece.Faces[0].Normal, Vector3.Normalize(normal)) > 0.999f);
        }

        static ColorRamp RedGreenBlue() => new ColorRamp(new ColorStop(0f, Color.Red), new ColorStop(0.5f, Color.Lime),
            new ColorStop(1f, Color.Blue));

        [Theory]
        [InlineData(GradientMethod.Classic)]
        [InlineData(GradientMethod.Smooth)]
        public void ARampHasEachColorAtItsPlace(GradientMethod method)
        {
            ColorRamp ramp = RedGreenBlue();
            Assert.Equal(Color.Red, ramp.At(0f, method, 0));
            Assert.Equal(Color.Lime, ramp.At(0.5f, method, 0));
            Assert.Equal(Color.Blue, ramp.At(1f, method, 0));
            Assert.Equal(Color.Lerp(Color.Red, Color.Lime, 0.5f), ramp.At(0.25f, method, 0));
        }

        [Fact]
        public void ARampInStepsHasThatManyColors()
        {
            ColorRamp ramp = RedGreenBlue();
            Assert.Equal(new[] { Color.Red, Color.Lime, Color.Blue },
                Enumerable.Range(0, 30).Select(i => ramp.At((i + 0.5f) / 30, GradientMethod.Stripes, 3)).Distinct());
        }

        [Fact]
        public void OutsideItsStopsARampKeepsTheOuterColors()
        {
            var ramp = new ColorRamp(new ColorStop(0.3f, Color.Red), new ColorStop(0.3f, Color.Lime),
                new ColorStop(0.6f, Color.Blue));
            Assert.Equal(Color.Red, ramp.At(0.1f, GradientMethod.Linear, 0));
            Assert.Equal(Color.Lime, ramp.At(0.3f, GradientMethod.Linear, 0));
            Assert.Equal(Color.Blue, ramp.At(0.9f, GradientMethod.Linear, 0));
        }

        [Fact]
        public void AStopCanPassAnother()
        {
            int moved;
            ColorRamp ramp = RedGreenBlue().Move(0, 0.7f, out moved);
            Assert.Equal(1, moved);
            Assert.Equal(new[] { Color.Lime, Color.Red, Color.Blue }, Enumerable.Range(0, 3).Select(i => ramp[i].Color));
            Assert.Equal(0.7f, ramp[1].Position);
            // Onto another it stays on its side.
            RedGreenBlue().Move(0, 0.5f, out moved);
            Assert.Equal(0, moved);
            RedGreenBlue().Move(2, 0.5f, out moved);
            Assert.Equal(2, moved);
        }

        [Fact]
        public void AnAddedStopChangesNothingUntilEdited()
        {
            int index;
            ColorRamp ramp = RedGreenBlue().Add(0.25f, GradientMethod.Linear, out index);
            Assert.Equal(1, index);
            Assert.Equal(RedGreenBlue().At(0.25f, GradientMethod.Linear, 0), ramp[1].Color);
            Assert.Equal(3, ramp.Remove(1).Count);
            Assert.Equal(Color.Blue, ramp.Reverse()[0].Color);
            Assert.Equal(0.75f, ramp.WidestGap());
        }

        [Fact]
        public void TheNoisePictureIsWhatIsPainted()
        {
            var settings = new NoiseSettings
            {
                Kind = NoiseKind.Smooth, Scale = 4f, Octaves = 2, Seed = 7, Coverage = 0.25f, Color = Color.Red,
                Other = Color.Blue
            };
            PatternImage image = settings.Draw();
            List<Vector3I> cells = Cells(Box(0, 0, 0, image.Width - 1, image.Height - 1, 0)).ToList();
            float[] ranks = RegionPaint.Ranks(cells.Select(cell =>
                RegionPaint.Noise((Vector3)cell, NoiseKind.Smooth, 4f, 2, 7)).ToArray());
            for (int i = 0; i < cells.Count; i++)
                Assert.Equal(ranks[i] < 0.25f ? Color.Red : Color.Blue, image[cells[i].X, image.Height - 1 - cells[i].Y]);
        }

        static float At(BoundingBoxI box, Vector3 point, GradientShape shape, int azimuth, int elevation,
            float scale = 1f, Vector3 offset = default(Vector3))
        {
            return new GradientSpace
            {
                Shape = shape, Direction = new SphereAngles(azimuth, elevation), Scale = scale, Offset = offset
            }.At(box, point);
        }

        [Fact]
        public void GradientShapesLieAroundTheDirection()
        {
            BoundingBoxI box = Box(-10, -10, -10, 10, 10, 10);
            var side = new Vector3(5, 0, 0);
            Assert.Equal(0.5f, At(box, side, GradientShape.RadialSphere, 0, 90));
            Assert.Equal(0.5f, At(box, side + Vector3.Up * 9, GradientShape.RadialCylinder, 0, 90));
            Assert.Equal(0f, At(box, side, GradientShape.RadialCylinder, 90, 0));
            Assert.Equal(0.5f, At(box, -side, GradientShape.Reflected, 90, 0));
            Assert.Equal(0.8f, At(box, new Vector3(5, 9, 3), GradientShape.Diamond2D, 0, 90));
            Assert.Equal(0.9f, At(box, new Vector3(5, 1, 3), GradientShape.Diamond3D, 0, 90));
            Assert.Equal(new[] { 0f, 0.25f, 0.5f, 0.75f }, new[] { Vector3.Up, Vector3.Right, Vector3.Down, Vector3.Left }
                .Select(at => At(box, at * 4, GradientShape.Angle, 0, 0)));
        }

        [Fact]
        public void AGradientIsScaledAndMoved()
        {
            BoundingBoxI box = Box(0, 0, 0, 10, 10, 10);
            var end = new Vector3(10, 5, 5);
            Assert.Equal(0.75f, At(box, end, GradientShape.Linear, 90, 0, 2f));
            Assert.Equal(1f, At(box, new Vector3(8, 5, 5), GradientShape.Linear, 90, 0, 0.5f));
            Assert.Equal(0.5f, At(box, end, GradientShape.Linear, 90, 0, 1f, new Vector3(0.5f, 0, 0)));
        }

        [Fact]
        public void ASlantedGradientIsEvenAcross()
        {
            BoundingBoxI box = Box(0, 0, 0, 20, 20, 20);
            for (int sum = 0; sum <= 40; sum++)
                Assert.Single(Enumerable.Range(0, 21).Where(x => sum - x >= 0 && sum - x <= 20)
                    .Select(x => At(box, new Vector3(x, sum - x, 3), GradientShape.Linear, 90, 45)).Distinct());
        }

        [Fact]
        public void SphereAnglesHaveAxesAtRightAngles()
        {
            for (int azimuth = 0; azimuth < 360; azimuth += 7)
            for (int elevation = -90; elevation <= 90; elevation += 6)
            {
                var angles = new SphereAngles(azimuth, elevation);
                Assert.Equal(1f, angles.Forward.Length(), 5);
                Assert.Equal(1f, angles.Up.Length(), 5);
                Assert.Equal(0f, Vector3.Dot(angles.Forward, angles.Up), 5);
                Assert.Equal(0f, Vector3.Distance(angles.Right, Vector3.Cross(angles.Forward, angles.Up)), 5);
            }
        }

        [Fact]
        public void BlendModesGiveWhatPaintingProgramsDo()
        {
            var below = new Color(51, 102, 204);
            var over = new Color(204, 102, 51);
            Assert.Equal(over, Blended(below, over, BlendMode.Normal));
            Assert.Equal(new Color(41, 41, 41), Blended(below, over, BlendMode.Multiply));
            Assert.Equal(new Color(214, 163, 214), Blended(below, over, BlendMode.Screen));
            Assert.Equal(new Color(82, 82, 173), Blended(below, over, BlendMode.Overlay));
            Assert.Equal(new Color(153, 0, 153), Blended(below, over, BlendMode.Difference));
            Assert.Equal(new Color(255, 204, 255), Blended(below, over, BlendMode.LinearDodge));
            Assert.Equal(new Color(0, 0, 153), Blended(below, over, BlendMode.Subtract));
            Assert.Equal(Color.Gray, Blended(Color.Gray, over, BlendMode.Hue));
            foreach (BlendMode mode in System.Enum.GetValues(typeof(BlendMode)))
                Assert.Equal(below, ColorBlending.Blend(below, over, mode, 0f, 0.5f));
        }

        static Color Blended(Color below, Color over, BlendMode mode) => ColorBlending.Blend(below, over, mode, 1f, 0.5f);

        [Fact]
        public void MethodsMixDifferently()
        {
            Assert.Equal(new Color(188, 188, 188), Mid(GradientMethod.Linear));
            Assert.InRange(Mid(GradientMethod.Perceptual).R, 98, 100);
            Assert.InRange(Mid(GradientMethod.Classic).R, 127, 128);
        }

        static Color Mid(GradientMethod method) => ColorBlending.Mix(Color.Black, Color.White, 0.5f, method);

        // Each block's pixel, as x + 10 y from the top left; -1 beside the picture.
        static int Pixel(BoundingBoxI box, Vector3 point, ImageSpace space, int width, int height)
        {
            if (space.Scale == 0f)
                space.Scale = 1f;
            float u, v;
            return space.TryLocate(box, point, (float)width / height, out u, out v)
                ? (int)(u * width) + 10 * (int)(v * height)
                : -1;
        }

        [Fact]
        public void AFlatPictureHasAPixelPerBlock()
        {
            BoundingBoxI box = Box(3, 0, 0, 6, 2, 9);
            var space = new ImageSpace();
            for (int x = 0; x < 4; x++)
            for (int y = 0; y < 3; y++)
                Assert.Equal(x + 10 * (2 - y), Pixel(box, new Vector3(3 + x, y, 5), space, 4, 3));
            // From the other side its left is the grid's right.
            space.Direction = new SphereAngles(180, 0);
            Assert.Equal(0, Pixel(box, new Vector3(6, 2, 5), space, 4, 3));
            space.Mirror = true;
            Assert.Equal(3, Pixel(box, new Vector3(6, 2, 5), space, 4, 3));
        }

        [Fact]
        public void APictureIsTurnedClockwise()
        {
            var space = new ImageSpace { Rotation = 90 };
            BoundingBoxI box = Box(0, 0, 0, 2, 3, 0);
            Assert.Equal(0, Pixel(box, new Vector3(2, 3, 0), space, 4, 3));
            Assert.Equal(3, Pixel(box, new Vector3(2, 0, 0), space, 4, 3));
            Assert.Equal(20, Pixel(box, new Vector3(0, 3, 0), space, 4, 3));
        }

        [Fact]
        public void APictureFitsFillsStretchesOrRepeats()
        {
            BoundingBoxI box = Box(0, 0, 0, 7, 7, 0);
            System.Func<ImageSpace, int> covered = space => Enumerable.Range(0, 64)
                .Count(i => Pixel(box, new Vector3(i % 8, i / 8, 0), space, 8, 4) >= 0);
            Assert.Equal(32, covered(new ImageSpace()));
            Assert.Equal(64, covered(new ImageSpace { Fit = ImageFit.Fill }));
            Assert.Equal(64, covered(new ImageSpace { Fit = ImageFit.Stretch }));
            Assert.Equal(64, covered(new ImageSpace { Repeat = true }));
            Assert.Equal(8, covered(new ImageSpace { Scale = 0.5f }));
            Assert.Equal(16, covered(new ImageSpace { Offset = new Vector2(0.5f, 0f) }));
            Assert.Equal(new Vector2(16, 8), new ImageSpace { Fit = ImageFit.Fill, Scale = 1f }.LargestSize(box, 2f));
        }

        [Fact]
        public void ABoxShowsThePictureUprightOnEachSide()
        {
            BoundingBoxI box = Box(0, 0, 0, 4, 4, 4);
            var space = new ImageSpace { Projection = ImageProjection.Box };
            // The top left block of each side, one in from the edges other sides share.
            foreach (Vector3 point in new[]
                     {
                         new Vector3(1, 3, 4), new Vector3(4, 3, 3), new Vector3(3, 3, 0), new Vector3(0, 3, 1),
                         new Vector3(1, 4, 1), new Vector3(1, 0, 3)
                     })
                Assert.Equal(11, Pixel(box, point, space, 5, 5));
        }

        [Theory]
        [InlineData(ImageProjection.Cylinder)]
        [InlineData(ImageProjection.Sphere)]
        public void APictureWrapsAround(ImageProjection projection)
        {
            BoundingBoxI box = Box(-10, -10, -10, 10, 10, 10);
            var space = new ImageSpace { Projection = projection, Fit = ImageFit.Stretch };
            Assert.Equal(new[] { 22, 23, 20, 21 }, new[]
            {
                new Vector3(1, 0, 10), new Vector3(10, 0, -1), new Vector3(-1, 0, -10), new Vector3(-10, 0, 1)
            }.Select(point => Pixel(box, point, space, 4, 5)));
            for (int i = 0; i < 360; i++)
                Assert.InRange(Pixel(box, new SphereAngles(i, 0).Forward * 10, space, 4, 5), 20, 23);
        }

        [Fact]
        public void AReducedPictureIsAveraged()
        {
            var image = new ImageMap(4, 2, new byte[]
            {
                255, 0, 0, 255, 0, 0, 255, 255, 9, 9, 9, 255, 9, 9, 9, 255,
                255, 0, 0, 255, 0, 0, 255, 255, 200, 200, 200, 0, 200, 200, 200, 0
            });
            ImageMap small = image.Reduce(2, 1);
            Assert.Equal(new Color(128, 0, 128, 255), small.At(0f, 0f));
            // Clear pixels thin it, they do not colour it.
            Assert.Equal(new Color(9, 9, 9, 128), small.At(0.9f, 0.9f));
            Assert.Same(image, image.Reduce(100, 100));
            PatternImage preview = image.Preview(8, 8);
            Assert.Equal(0, preview[0, 0].A);
            Assert.Equal(Color.Red, preview[0, 2]);
        }
    }
}
