using System.Collections.Generic;
using Sandbox.Definitions;
using VRage.Game;

namespace BuildersToolkit.Client.Editor.Operations
{
    static class BlockMenu
    {
        // The game's categories (Data/BlockCategories.sbc), by name: their order in the list is part of it.
        const string LARGE = "Section1_Position1_LargeBlocks";
        const string SMALL = "Section1_Position1_SmallBlocks";

        // The buildable blocks of a size as the game's block menu lists its Large Blocks or Small Blocks category: in
        // the order of their pairs' definitions. Blocks the category leaves out, such as a mod's, come after.
        public static List<MyCubeBlockDefinition> List(MyCubeSize size)
        {
            MyGuiBlockCategoryDefinition category;
            MyDefinitionManager.Static.GetCategories().TryGetValue(size == MyCubeSize.Large ? LARGE : SMALL, out category);
            var listed = new List<MyCubeBlockDefinition>();
            var others = new List<MyCubeBlockDefinition>();
            foreach (string pair in MyDefinitionManager.Static.GetDefinitionPairNames())
            {
                MyCubeBlockDefinition block = MyDefinitionManager.Static.GetDefinitionGroup(pair)[size];
                if (block == null || !block.Public || !block.Enabled)
                    continue;
                if (category != null && category.HasItem(block.Id.ToString()))
                    listed.Add(block);
                else
                    others.Add(block);
            }
            listed.AddRange(others);
            return listed;
        }
    }
}
