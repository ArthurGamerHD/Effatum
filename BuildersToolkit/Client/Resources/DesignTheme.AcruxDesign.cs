using System;
using System.Collections.Generic;
using Acrux.Styling;
using VRageMath;

namespace BuildersToolkit.Client.Resources
{
    /// <summary>
    /// What previewed views get in Rider in place of the game: the HUD's tooltip resources at 1080p (HudOverlay sets
    /// them in game) and the GUI textures it draws. Named by <c>AcruxPreviewDesignResources</c> in the project file. A
    /// *.AcruxDesign.cs file: MDK does not pack it.
    /// </summary>
    public sealed class DesignTheme : IResourceProvider
    {
        public event Action<string> ResourceChanged
        {
            add { }
            remove { }
        }

        public bool TryGetResource<T>(string key, out T value)
        {
            object found;
            switch (key)
            {
                case "hudTipTextScale":
                    found = 0.6f;
                    break;
                case "hudTipPadding":
                    found = new Vector4(8f, 5f, 8f, 5f);
                    break;
                case "hudTipBorder":
                    found = new Vector4(1f);
                    break;
                case "hudTipMaxWidth":
                    found = 340f;
                    break;
                default:
                    found = null;
                    break;
            }

            if (found is T)
            {
                value = (T)found;
                return true;
            }

            value = default(T);
            return false;
        }

        /// <summary>
        /// Sprite names the HUD draws in screen space that are no LCD textures (the game's GUI textures, which the
        /// preview's simulated LCD does not know), with their paths in the game's content.
        /// </summary>
        public IEnumerable<KeyValuePair<string, string>> DesignTextures()
        {
            yield return new KeyValuePair<string, string>("ToolbarItem_normal",
                @"Textures\GUI\Icons\HUD 2017\ToolbarItemInactive.png");
            yield return new KeyValuePair<string, string>("ToolbarItem_highlight",
                @"Textures\GUI\Icons\HUD 2017\ToolbarItemActive.png");
        }
    }
}
