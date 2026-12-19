using VRageMath;

namespace BuildersToolkit.Common.Grids
{
    /// <summary>
    /// The editor's Move as a world transform: the picked grid turns about its own origin (its pivot) by a rotation in
    /// its own frame (a matrix with no translation: rows are where its unit axes go), then shifts by an offset in the
    /// world; the grids joined to it follow. The client's preview and the server's move use the same one.
    /// </summary>
    public static class MoveTransform
    {
        /// <summary>The transform that takes the picked grid, now at <paramref name="world"/>, where the move puts it.</summary>
        public static MatrixD Of(MatrixD world, MatrixD rotation, Vector3D offset)
        {
            return MatrixD.Invert(world) * Target(world, rotation, offset);
        }

        /// <summary>Where the move puts the picked grid, now at <paramref name="world"/>.</summary>
        public static MatrixD Target(MatrixD world, MatrixD rotation, Vector3D offset)
        {
            MatrixD target = rotation * world;
            target.Translation = world.Translation + offset;
            return target;
        }

        /// <summary>A quarter-turn rotation as a matrix for <see cref="Of"/>.</summary>
        public static MatrixD ToMatrix(GridRotation turn)
        {
            var matrix = MatrixD.Identity;
            matrix.Right = (Vector3D)turn.X;
            matrix.Up = (Vector3D)turn.Y;
            matrix.Backward = (Vector3D)turn.Z;
            return matrix;
        }
    }
}
