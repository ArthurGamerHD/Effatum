using System;
using System.Collections.Generic;
using Sandbox.Definitions;
using VRage.Game;

namespace BuildersToolkit.Common
{
    /// <summary>
    /// The skins blocks can wear: asset modifiers whose textures are block textures (Textures\Models\Cubes), not the
    /// character and hand tool skins. Which of them a player owns only the game knows (Server.SkinProbe asks it).
    /// </summary>
    public static class ArmorSkins
    {
        static List<MyAssetModifierDefinition> _all;

        /// <summary>By subtype name.</summary>
        public static List<MyAssetModifierDefinition> All
        {
            get
            {
                if (_all != null)
                    return _all;
                _all = new List<MyAssetModifierDefinition>();
                foreach (MyAssetModifierDefinition definition in MyDefinitionManager.Static.GetAssetModifierDefinitions())
                    if (IsArmorSkin(definition))
                        _all.Add(definition);
                _all.Sort((a, b) => string.CompareOrdinal(a.Id.SubtypeName, b.Id.SubtypeName));
                return _all;
            }
        }

        public static MyAssetModifierDefinition Find(string subtypeId)
        {
            foreach (MyAssetModifierDefinition definition in All)
                if (definition.Id.SubtypeName == subtypeId)
                    return definition;
            return null;
        }

        static bool IsArmorSkin(MyAssetModifierDefinition definition)
        {
            if (definition == null || !definition.Public || definition.Textures == null)
                return false;
            foreach (MyObjectBuilder_AssetModifierDefinition.MyAssetTexture texture in definition.Textures)
                if (texture.Filepath != null &&
                    texture.Filepath.Replace('/', '\\').IndexOf("\\Models\\Cubes\\", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            return false;
        }

        public static void Unload()
        {
            _all = null;
        }
    }
}
