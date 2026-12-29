using Sandbox.Definitions;
using VRage.Game;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Common.Grids
{
    /// <summary>
    /// Builds the block a tool puts down for a block moved by a <see cref="CellTransform"/>: its cells, orientation
    /// and, for mirrors, the vanilla mirrored variant (the definition's <c>MirroringBlock</c> and Symmetry X/Y/Z
    /// options, as the vanilla symmetry mode uses them).
    /// </summary>
    public static class BlockTransform
    {
        const float HALF_PI = MathHelper.PiOver2;
        const float PI = MathHelper.Pi;

        public static MyObjectBuilder_CubeBlock Apply(IMySlimBlock block, CellTransform transform)
        {
            return Apply(SourceBlock.Capture(block), transform, false);
        }

        /// <summary>A copy of the block <paramref name="builder"/> makes, in a symmetry mirror.</summary>
        public static MyObjectBuilder_CubeBlock Mirrored(MyObjectBuilder_CubeBlock builder, CellTransform mirror)
        {
            return Apply(SourceBlock.From(builder), mirror, true);
        }

        /// <param name="clone">
        /// Build on a copy of the source's builder, so one capture serves many copies; else the builder is changed.
        /// </param>
        /// <param name="text">The texts to keep readable in a mirror, among the blocks mirrored together.</param>
        public static MyObjectBuilder_CubeBlock Apply(SourceBlock block, CellTransform transform, bool clone,
            MirroredText text = null)
        {
            var builder = clone ? (MyObjectBuilder_CubeBlock)block.Builder.Clone() : block.Builder;
            BoundingBoxI cells = text != null
                ? text.Place(transform, block.Min, block.Max)
                : transform.Transform(block.Min, block.Max);
            builder.Min = cells.Min;

            GridRotation rotation = transform.Rotation;
            if (rotation.IsIdentity)
                return builder;

            MyBlockOrientation orientation = block.Orientation;
            Vector3I forward = Base6Directions.GetIntVector(orientation.Forward);
            Vector3I up = Base6Directions.GetIntVector(orientation.Up);

            // A character stays itself in a mirror, its top and face where the mirror puts them; the definitions' own
            // options would turn some of them on their side.
            if (rotation.Determinant < 0 && (text == null || !MirroredText.IsSymbol(builder.GetId())))
            {
                // A mirror is the vanilla mirror across the X plane, then a rotation: rotation = rest * mirrorX.
                var mirrorX = GridRotation.Mirror(Vector3I.UnitX);
                MirrorAcrossX(block, builder, ref forward, ref up);
                rotation = mirrorX.Then(rotation);
            }

            forward = rotation.Transform(forward);
            up = rotation.Transform(up);
            builder.BlockOrientation = new SerializableBlockOrientation(Base6Directions.GetDirection(forward),
                Base6Directions.GetDirection(up));
            return builder;
        }

        // The vanilla symmetry mode's mirror of a block across the grid's X plane (MyCubeBuilderGizmo.MirrorGizmoSpace):
        // the block axis lying along X picks the definition's Symmetry option, which turns the block; the definition's
        // MirroringBlock, if any, replaces its subtype.
        static void MirrorAcrossX(SourceBlock block, MyObjectBuilder_CubeBlock builder, ref Vector3I forward,
            ref Vector3I up)
        {
            var definition = block.Definition;
            Matrix matrix = Matrix.CreateWorld(Vector3.Zero, forward, up);
            if (definition != null)
            {
                MySymmetryAxisEnum option = MySymmetryAxisEnum.None;
                if (IsAlongX(matrix.Right))
                    option = definition.SymmetryX;
                else if (IsAlongX(matrix.Up))
                    option = definition.SymmetryY;
                else if (IsAlongX(matrix.Forward))
                    option = definition.SymmetryZ;
                matrix = ApplyOption(option, matrix);

                if (!string.IsNullOrEmpty(definition.MirroringBlock))
                    builder.SubtypeName = definition.MirroringBlock;
            }

            forward = Vector3I.Round(matrix.Forward);
            up = Vector3I.Round(matrix.Up);
        }

        static bool IsAlongX(Vector3 v)
        {
            return System.Math.Abs(System.Math.Abs(v.X) - 1f) < 0.01f;
        }

        // The block-local turns of each Symmetry option, as MirrorGizmoSpace applies them.
        static Matrix ApplyOption(MySymmetryAxisEnum option, Matrix m)
        {
            switch (option)
            {
                case MySymmetryAxisEnum.X: return Matrix.CreateRotationX(PI) * m;
                case MySymmetryAxisEnum.Y:
                case MySymmetryAxisEnum.YThenOffsetX:
                case MySymmetryAxisEnum.YThenOffsetXOdd: return Matrix.CreateRotationY(PI) * m;
                case MySymmetryAxisEnum.Z:
                case MySymmetryAxisEnum.ZThenOffsetX:
                case MySymmetryAxisEnum.ZThenOffsetXOdd: return Matrix.CreateRotationZ(PI) * m;
                case MySymmetryAxisEnum.HalfX: return Matrix.CreateRotationX(-HALF_PI) * m;
                case MySymmetryAxisEnum.HalfY: return Matrix.CreateRotationY(-HALF_PI) * m;
                case MySymmetryAxisEnum.HalfZ: return Matrix.CreateRotationZ(-HALF_PI) * m;
                case MySymmetryAxisEnum.XHalfY: return Matrix.CreateRotationY(HALF_PI) * (Matrix.CreateRotationX(PI) * m);
                case MySymmetryAxisEnum.YHalfY: return Matrix.CreateRotationY(HALF_PI) * (Matrix.CreateRotationY(PI) * m);
                case MySymmetryAxisEnum.ZHalfY: return Matrix.CreateRotationY(HALF_PI) * (Matrix.CreateRotationZ(PI) * m);
                case MySymmetryAxisEnum.XHalfX: return Matrix.CreateRotationX(-HALF_PI) * (Matrix.CreateRotationX(PI) * m);
                case MySymmetryAxisEnum.YHalfX: return Matrix.CreateRotationX(-HALF_PI) * (Matrix.CreateRotationY(PI) * m);
                case MySymmetryAxisEnum.ZHalfX: return Matrix.CreateRotationX(-HALF_PI) * (Matrix.CreateRotationZ(PI) * m);
                case MySymmetryAxisEnum.XHalfZ: return Matrix.CreateRotationZ(-HALF_PI) * (Matrix.CreateRotationX(PI) * m);
                case MySymmetryAxisEnum.YHalfZ: return Matrix.CreateRotationZ(-HALF_PI) * (Matrix.CreateRotationY(PI) * m);
                case MySymmetryAxisEnum.ZHalfZ: return Matrix.CreateRotationZ(-HALF_PI) * (Matrix.CreateRotationZ(PI) * m);
                case MySymmetryAxisEnum.XMinusHalfZ: return Matrix.CreateRotationZ(HALF_PI) * (Matrix.CreateRotationX(PI) * m);
                case MySymmetryAxisEnum.YMinusHalfZ: return Matrix.CreateRotationZ(HALF_PI) * (Matrix.CreateRotationY(PI) * m);
                case MySymmetryAxisEnum.ZMinusHalfZ: return Matrix.CreateRotationZ(HALF_PI) * (Matrix.CreateRotationZ(PI) * m);
                case MySymmetryAxisEnum.XMinusHalfX: return Matrix.CreateRotationX(HALF_PI) * (Matrix.CreateRotationX(PI) * m);
                case MySymmetryAxisEnum.YMinusHalfX: return Matrix.CreateRotationX(HALF_PI) * (Matrix.CreateRotationY(PI) * m);
                case MySymmetryAxisEnum.ZMinusHalfX: return Matrix.CreateRotationX(HALF_PI) * (Matrix.CreateRotationZ(PI) * m);
                case MySymmetryAxisEnum.MinusHalfX: return Matrix.CreateRotationX(HALF_PI) * m;
                case MySymmetryAxisEnum.MinusHalfY: return Matrix.CreateRotationY(HALF_PI) * m;
                case MySymmetryAxisEnum.MinusHalfZ: return Matrix.CreateRotationZ(HALF_PI) * m;
                default: return m;
            }
        }
    }
}
