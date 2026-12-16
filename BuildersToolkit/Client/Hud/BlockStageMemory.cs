using System.Collections.Generic;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using VRage.Game;

namespace BuildersToolkit.Client.Hud
{
    /// <summary>
    /// The block of each toolbar group (a block and its BlockStages) the player last built with, as vanilla's cube
    /// builder remembers it. Mods may not read the game's own record (MyCubeBuilderState.LastSelectedStageIndexForGroup),
    /// so it is followed from the block in the builder; like the game's, it starts empty each session. Nor may they
    /// write it, so a block chosen with the wheel during a toolbar drag is kept here, until the player picks another
    /// in the game.
    /// </summary>
    public static class BlockStageMemory
    {
        // Block pair names by variant group.
        static readonly Dictionary<MyDefinitionId, string> Vanilla = new Dictionary<MyDefinitionId, string>();
        static readonly Dictionary<MyDefinitionId, string> Ours = new Dictionary<MyDefinitionId, string>();

        /// <summary>Each frame.</summary>
        public static void Update()
        {
            var builder = MyAPIGateway.CubeBuilder as MyCubeBuilder;
            if (builder == null || !builder.IsActivated)
                return;
            MyCubeBlockDefinition current = builder.CurrentBlockDefinition;
            if (current == null || current.BlockVariantsGroup == null)
                return;
            MyDefinitionId group = current.BlockVariantsGroup.Id;
            string seen;
            if (Vanilla.TryGetValue(group, out seen) && seen == current.BlockPairName)
                return;
            Vanilla[group] = current.BlockPairName;
            Ours.Remove(group);
        }

        /// <summary>The player chose <paramref name="block"/> of its group outside the cube builder.</summary>
        public static void Choose(MyCubeBlockDefinition block)
        {
            if (block.BlockVariantsGroup != null)
                Ours[block.BlockVariantsGroup.Id] = block.BlockPairName;
        }

        /// <summary>
        /// The blocks a toolbar slot holding <paramref name="block"/> cycles through, as vanilla lists them: the
        /// block, then the rest of its variant group of the same size. Only a group's main block of each size cycles
        /// (MyBlockVariantGroup.CreateBlockStages gives only it the obsolete BlockStages): the first public one, which
        /// Postprocess moves to the front of Blocks.
        /// </summary>
        public static void GetStages(MyCubeBlockDefinition block, List<MyCubeBlockDefinition> stages)
        {
            stages.Clear();
            stages.Add(block);
            MyBlockVariantGroup group = block.BlockVariantsGroup;
            if (group == null || group.Blocks == null || FirstPublic(group, block.CubeSize) != block)
                return;
            foreach (MyCubeBlockDefinition other in group.Blocks)
                if (other != block && other.CubeSize == block.CubeSize && other.Public)
                    stages.Add(other);
        }

        /// <summary>
        /// The block a toolbar slot should hold to give <paramref name="block"/>: its group's main block of its size,
        /// whose slot cycles through the group (see <see cref="GetStages"/>), or the block itself.
        /// </summary>
        public static MyCubeBlockDefinition SlotBlock(MyCubeBlockDefinition block)
        {
            MyBlockVariantGroup group = block.BlockVariantsGroup;
            return group != null && group.Blocks != null ? FirstPublic(group, block.CubeSize) ?? block : block;
        }

        static MyCubeBlockDefinition FirstPublic(MyBlockVariantGroup group, MyCubeSize size)
        {
            foreach (MyCubeBlockDefinition block in group.Blocks)
                if (block.CubeSize == size && block.Public)
                    return block;
            return null;
        }

        /// <summary>The index in <paramref name="stages"/> of the block last chosen, here or in the game, or 0.</summary>
        public static int GetSelected(MyCubeBlockDefinition block, List<MyCubeBlockDefinition> stages)
        {
            if (block.BlockVariantsGroup == null)
                return 0;
            MyDefinitionId group = block.BlockVariantsGroup.Id;
            string pair;
            if (!Ours.TryGetValue(group, out pair) && !Vanilla.TryGetValue(group, out pair))
                return 0;
            for (int i = 0; i < stages.Count; i++)
                if (stages[i].BlockPairName == pair)
                    return i;
            return 0;
        }

        public static void Unload()
        {
            Vanilla.Clear();
            Ours.Clear();
        }
    }
}
