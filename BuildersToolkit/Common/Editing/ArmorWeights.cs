using System;
using Sandbox.Definitions;
using VRage.Game;

namespace BuildersToolkit.Common.Editing
{
    /// <summary>
    /// The heavy armor block of each light one and back. The game does not link them; their subtypes differ only in the
    /// word Heavy (LargeBlockArmorSlope, LargeHeavyBlockArmorSlope), or in Light and Heavy (the panels).
    /// </summary>
    public static class ArmorWeights
    {
        const string HEAVY = "Heavy";
        const string LIGHT = "Light";

        /// <summary>
        /// The block of the other weight; null when <paramref name="block"/> is not armor of the weight to change, or
        /// <paramref name="usable"/> does not allow the other one.
        /// </summary>
        public static MyCubeBlockDefinition Other(MyCubeBlockDefinition block, bool toHeavy,
            Func<MyCubeBlockDefinition, bool> usable)
        {
            if (!IsArmor(block) || IsHeavy(block) == toHeavy)
                return null;
            string shape = Shape(block);
            foreach (MyDefinitionBase definition in MyDefinitionManager.Static.GetAllDefinitions())
            {
                var candidate = definition as MyCubeBlockDefinition;
                if (candidate != null && IsArmor(candidate) && IsHeavy(candidate) == toHeavy &&
                    candidate.CubeSize == block.CubeSize && candidate.Size == block.Size && candidate.Public &&
                    candidate.Enabled && Shape(candidate) == shape && usable(candidate))
                    return candidate;
            }
            return null;
        }

        static bool IsArmor(MyCubeBlockDefinition block)
        {
            return block.Id.TypeId == typeof(MyObjectBuilder_CubeBlock) &&
                   block.Id.SubtypeName.IndexOf("Armor", StringComparison.Ordinal) >= 0;
        }

        static bool IsHeavy(MyCubeBlockDefinition block)
        {
            return block.Id.SubtypeName.IndexOf(HEAVY, StringComparison.Ordinal) >= 0;
        }

        static string Shape(MyCubeBlockDefinition block)
        {
            return block.Id.SubtypeName.Replace(HEAVY, "").Replace(LIGHT, "");
        }
    }
}
