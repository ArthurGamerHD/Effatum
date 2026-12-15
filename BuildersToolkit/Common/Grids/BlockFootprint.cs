using Sandbox.Definitions;
using VRage.Game;
using VRageMath;

namespace BuildersToolkit.Common.Grids
{
    /// <summary>The cells a block of a definition takes at an orientation.</summary>
    public static class BlockFootprint
    {
        /// <summary>The far corner from <paramref name="min"/>, both inclusive.</summary>
        public static Vector3I Max(Vector3I min, MyBlockOrientation orientation, MyCubeBlockDefinition definition)
        {
            return min + Extent(orientation, definition);
        }

        /// <summary>The footprint's size in cells, less one, on the grid's axes.</summary>
        public static Vector3I Extent(MyBlockOrientation orientation, MyCubeBlockDefinition definition)
        {
            Matrix matrix;
            orientation.GetMatrix(out matrix);
            return Vector3I.Abs(Vector3I.Round(Vector3.TransformNormal((Vector3)(definition.Size - Vector3I.One),
                matrix)));
        }
    }
}
