using System;
using System.Collections.Generic;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Definitions;
using VRage.Game;

namespace BuildersToolkit.Common.Editing
{
    /// <summary>
    /// The armor blocks that go with a full armor block, one per shape <see cref="ArmorShapes"/> can use: the game
    /// spreads a family over several variant groups (cubes, ramps, corners), so they are matched by grid size, edge type
    /// and the mod they come from instead.
    /// </summary>
    public static class ArmorFamily
    {
        /// <summary>
        /// The family of <paramref name="block"/>, by shape; empty when it is not a full one-cell armor block. Only the
        /// blocks <paramref name="usable"/> allows (a DLC the player owns).
        /// </summary>
        public static Dictionary<MyCubeTopology, MyCubeBlockDefinition> Of(MyCubeBlockDefinition block,
            Func<MyCubeBlockDefinition, bool> usable)
        {
            var family = new Dictionary<MyCubeTopology, MyCubeBlockDefinition>();
            if (block == null || block.CubeDefinition == null ||
                block.CubeDefinition.CubeTopology != MyCubeTopology.Box || block.Size != VRageMath.Vector3I.One)
                return family;
            family[MyCubeTopology.Box] = block;
            foreach (MyDefinitionBase definition in MyDefinitionManager.Static.GetAllDefinitions())
            {
                var candidate = definition as MyCubeBlockDefinition;
                if (candidate == null || !candidate.Public || !candidate.Enabled ||
                    candidate.CubeDefinition == null || candidate.CubeSize != block.CubeSize ||
                    candidate.Size != VRageMath.Vector3I.One || candidate.EdgeType != block.EdgeType ||
                    ModOf(candidate) != ModOf(block))
                    continue;
                MyCubeTopology topology = candidate.CubeDefinition.CubeTopology;
                // Round slopes only build round shapes two cells across (ShapeExtras.RoundSlopes).
                if (topology == MyCubeTopology.Box ||
                    !ArmorShapes.IsSupported(topology) && topology != MyCubeTopology.RoundSlope || !usable(candidate))
                    continue;
                MyCubeBlockDefinition known;
                if (!family.TryGetValue(topology, out known) || Better(candidate, known, block))
                    family[topology] = candidate;
            }
            return family;
        }

        /// <summary>The blocks beyond its armor pieces a family builds shapes with: columns for any armor, round
        /// slopes where it has them.</summary>
        public static ShapeExtras Extras(Dictionary<MyCubeTopology, MyCubeBlockDefinition> family)
        {
            var extras = ShapeExtras.None;
            if (family.Count > 1)
                extras |= ShapeExtras.Columns;
            if (family.ContainsKey(MyCubeTopology.RoundSlope))
                extras |= ShapeExtras.RoundSlopes;
            return extras;
        }

        /// <summary>
        /// The block a round shape one cell across is built of, at the grid size of <paramref name="block"/>: the
        /// Cylindrical Column where <paramref name="usable"/> allows it (a DLC), else the 1x1 wheel.
        /// </summary>
        public static MyCubeBlockDefinition Column(MyCubeBlockDefinition block, Func<MyCubeBlockDefinition, bool> usable)
        {
            bool large = block == null || block.CubeSize == MyCubeSize.Large;
            MyCubeBlockDefinition column;
            if (MyDefinitionManager.Static.TryGetCubeBlockDefinition(new MyDefinitionId(typeof(MyObjectBuilder_CubeBlock),
                    large ? "LargeBlockCylindricalColumn" : "SmallBlockCylindricalColumn"), out column) &&
                usable(column))
                return column;
            MyCubeBlockDefinition wheel;
            MyDefinitionManager.Static.TryGetCubeBlockDefinition(new MyDefinitionId(typeof(MyObjectBuilder_Wheel),
                large ? "Wheel1x1" : "SmallWheel1x1"), out wheel);
            return wheel;
        }

        static string ModOf(MyCubeBlockDefinition definition)
        {
            return definition.Context == null || definition.Context.IsBaseGame ? "" : definition.Context.ModId ?? "";
        }

        // Two of one shape: the one in the block's own variant group, else the first by subtype, so every machine picks
        // the same.
        static bool Better(MyCubeBlockDefinition candidate, MyCubeBlockDefinition known, MyCubeBlockDefinition block)
        {
            bool candidateGroup = candidate.BlockVariantsGroup != null &&
                                  candidate.BlockVariantsGroup == block.BlockVariantsGroup;
            bool knownGroup = known.BlockVariantsGroup != null && known.BlockVariantsGroup == block.BlockVariantsGroup;
            if (candidateGroup != knownGroup)
                return candidateGroup;
            return string.CompareOrdinal(candidate.Id.SubtypeName, known.Id.SubtypeName) < 0;
        }
    }
}
