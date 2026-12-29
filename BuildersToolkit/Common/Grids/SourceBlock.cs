using Sandbox.Definitions;
using VRage.Game;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Common.Grids
{
    /// <summary>
    /// A block as read from its grid on the main thread: everything <see cref="BlockTransform"/> needs, so copies can
    /// be built on a worker thread without touching the grid.
    /// </summary>
    public sealed class SourceBlock
    {
        public IMySlimBlock Block;
        public MyObjectBuilder_CubeBlock Builder;
        public Vector3I Min;
        public Vector3I Max;
        public MyBlockOrientation Orientation;
        public MyCubeBlockDefinition Definition;

        /// <summary>A block not on any grid yet; its definition is null when the game has none.</summary>
        public static SourceBlock From(MyObjectBuilder_CubeBlock builder)
        {
            MyCubeBlockDefinition definition;
            MyDefinitionManager.Static.TryGetCubeBlockDefinition(builder.GetId(), out definition);
            var orientation = new MyBlockOrientation(builder.BlockOrientation.Forward, builder.BlockOrientation.Up);
            Vector3I min = builder.Min;
            return new SourceBlock
            {
                Builder = builder,
                Min = min,
                Max = definition != null ? BlockFootprint.Max(min, orientation, definition) : min,
                Orientation = orientation,
                Definition = definition
            };
        }

        public static SourceBlock Capture(IMySlimBlock block)
        {
            return new SourceBlock
            {
                Block = block,
                Builder = GridBlocks.Capture(block),
                Min = block.Min,
                Max = block.Max,
                Orientation = block.Orientation,
                Definition = block.BlockDefinition as MyCubeBlockDefinition
            };
        }
    }
}
