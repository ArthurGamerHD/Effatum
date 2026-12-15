using System.Collections.Generic;
using Sandbox.Definitions;
using VRage.Game;
using VRage.Game.ModAPI;

namespace BuildersToolkit.Server.Editing
{
    public static class JobLimits
    {
        public const int MAX_PLACED_BLOCKS = 8096;

        // Havok's grid shape holds at most ~65k child shapes. Mods cannot read the real count (MyGridShape.ShapeCount,
        // Havok is not whitelisted), so it is estimated from the blocks: armor merges into few boxes (1113 armor blocks
        // measured 40 shapes), so 1 each is an upper bound; other blocks have their model's collision shapes, measured
        // 1 to 7 (under 3 on average), so 4 each.
        const int MAX_ESTIMATED_SHAPES = 60000;
        const int ARMOR_SHAPES = 1;
        const int MODEL_SHAPES = 4;

        public static int EstimateShapes(IMyCubeGrid grid)
        {
            var blocks = new List<IMySlimBlock>();
            grid.GetBlocks(blocks);
            return EstimateShapes(blocks);
        }

        public static int EstimateShapes(ICollection<IMySlimBlock> blocks)
        {
            int shapes = 0;
            foreach (var block in blocks)
                shapes += Shapes(block.BlockDefinition as MyCubeBlockDefinition);
            return shapes;
        }

        public static int EstimateShapes(ICollection<MyObjectBuilder_CubeBlock> builders)
        {
            int shapes = 0;
            foreach (var builder in builders)
            {
                MyCubeBlockDefinition definition;
                MyDefinitionManager.Static.TryGetCubeBlockDefinition(builder.GetId(), out definition);
                shapes += Shapes(definition);
            }
            return shapes;
        }

        /// <summary>
        /// Whether a grid estimated at <paramref name="current"/> shapes may end an edit at <paramref name="after"/>:
        /// growing past the limit is refused, shrinking is always allowed.
        /// </summary>
        public static bool FitsGrid(int current, int after, out string message)
        {
            message = null;
            if (after <= MAX_ESTIMATED_SHAPES || after <= current)
                return true;
            message = "The grid would grow too complex for physics (~" + after + " of " + MAX_ESTIMATED_SHAPES +
                      " collision shapes)";
            return false;
        }

        static int Shapes(MyCubeBlockDefinition definition)
        {
            return definition != null && definition.CubeDefinition != null ? ARMOR_SHAPES : MODEL_SHAPES;
        }
    }
}
