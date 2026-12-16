using System;
using System.Collections.Generic;
using Acrux.Styling;
using VRageMath;

namespace BuildersToolkit.Client.Resources
{
    /// <summary>
    /// What previewed views get in Rider in place of the game: the tooltip and config screen resources at 1080p (HudOverlay and
    /// ConfigScreen set them in game) and the GUI textures it draws. Named by <c>AcruxPreviewDesignResources</c> in the project file. A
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
                case "configText":
                    found = 0.8f;
                    break;
                case "selectNameText":
                    found = 0.9f;
                    break;
                case "configSmallText":
                    found = 0.7f;
                    break;
                case "configColumnWidth":
                    found = 199.16f;
                    break;
                case "configRowHeight":
                    found = 48.195f;
                    break;
                case "configLabelMargin":
                    found = new Vector4(0f, 0f, 0f, 10.8f);
                    break;
                case "configCellWidth":
                    found = 189.68f;
                    break;
                case "configCellHeight":
                    found = 44.64f;
                    break;
                case "configCellMargin":
                    found = new Vector4(4.74f, 0f, 4.74f, 0f);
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
