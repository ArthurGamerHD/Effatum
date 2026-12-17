using System;
using Sandbox.Definitions;
using Sandbox.Definitions.GUI;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRage.Game.ObjectBuilders.Definitions;
using VRage.Utils;
using VRageMath;

namespace BuildersToolkit.Client.Hud
{
    /// <summary>
    /// How the vanilla toolbar draws a slot. Selected and blinking slots use the highlight texture (MyGuiControlToolbar
    /// maps Highlight, Active and Focus all to TextureHighlight) and draw their number in the highlight font.
    /// </summary>
    public struct ToolbarSlotStyle : IEquatable<ToolbarSlotStyle>
    {
        public readonly string Texture;
        public readonly string HighlightTexture;
        public readonly string Font;
        public readonly string HighlightFont;
        public readonly float TextScale;
        /// <summary>Scale of the toolbar's selected item name label (SelectedItemTextScale).</summary>
        public readonly float LabelTextScale;

        public ToolbarSlotStyle(string texture, string highlightTexture, string font, string highlightFont, float textScale,
            float labelTextScale)
        {
            LabelTextScale = labelTextScale;
            Texture = texture;
            HighlightTexture = highlightTexture;
            Font = font;
            HighlightFont = highlightFont;
            TextScale = textScale;
        }

        public bool Equals(ToolbarSlotStyle other)
        {
            return Texture == other.Texture && HighlightTexture == other.HighlightTexture && Font == other.Font &&
                   HighlightFont == other.HighlightFont && TextScale == other.TextScale &&
                   LabelTextScale == other.LabelTextScale;
        }
    }

    /// <summary>
    /// Where the vanilla HUD toolbar draws its slots, recomputed from the active <see cref="MyHudDefinition"/> the
    /// same way MyGuiControlToolbar / MyGuiControlGrid lay them out (mods cannot read the live control).
    /// All maths is in GUI-normalized space (x in [0,1] across the safe GUI rectangle, y in [0,1] down the screen,
    /// reference size 1600x1200) and converted to pixels last, so it follows resolution and aspect ratio.
    /// </summary>
    public static class VanillaToolbarLayout
    {
        const string DEFAULT_HUD = "Default";

        // MyGuiConstants.GUI_OPTIMAL_SIZE: texture pixel sizes are divided by it to get normalized sizes.
        static readonly Vector2 GuiOptimalSize = new Vector2(1600f, 1200f);

        // Line height of the HUD fonts per unit of text scale (MyGuiManager.GetFontHeight: 32 px / 1200).
        const float FONT_HEIGHT_PER_SCALE = 32f / 1200f;

        // MyGuiControlLabel's default text scale, used when the style leaves SelectedItemTextScale unset.
        const float DEFAULT_LABEL_TEXT_SCALE = 0.8f;

        // Numbered slots of a HUD toolbar page (MyToolbar slot count for character and ship toolbars).
        const int TOOLBAR_SLOT_COUNT = 9;

        /// <summary>
        /// The pixel rectangle of toolbar slot "1" for the HUD definition the game is using now, and how the
        /// vanilla slots are drawn. False when the definition is unavailable.
        /// </summary>
        public static bool TryGetFirstSlot(out RectangleF slot, out ToolbarSlotStyle slotStyle)
        {
            Vector2 first, step;
            return TryGetLayout(out slot, out first, out step, out slotStyle);
        }

        /// <summary>
        /// The pixel rectangles of the toolbar's slots as drawn, left to right: "1" to "9", then "0". Index i is page
        /// slot i (the "0" slot, index 9, holds nothing: its key puts the hand away).
        /// </summary>
        public static bool TryGetSlots(RectangleF[] slots)
        {
            RectangleF slot;
            Vector2 first, step;
            ToolbarSlotStyle style;
            if (!TryGetLayout(out slot, out first, out step, out style))
                return false;
            // Each item is placed at its own normalized position, truncated to pixels like the first.
            for (int i = 0; i < slots.Length; i++)
            {
                Vector2 position = Vector2.Floor(MyScreenSpace.NormalizedToPixels(first + new Vector2(step.X * i, 0f)));
                slots[i] = new RectangleF(position, slot.Size);
            }
            return true;
        }

        /// <summary>Number of slots <see cref="TryGetSlots"/> gives.</summary>
        public const int SLOT_COLUMNS = TOOLBAR_SLOT_COUNT + 1;

        static bool TryGetLayout(out RectangleF slot, out Vector2 firstItemNormalized, out Vector2 stepNormalized,
            out ToolbarSlotStyle slotStyle)
        {
            slot = default(RectangleF);
            firstItemNormalized = Vector2.Zero;
            stepNormalized = Vector2.Zero;
            slotStyle = default(ToolbarSlotStyle);

            MyHudDefinition hud = GetActiveHudDefinition();
            MyObjectBuilder_ToolbarControlVisualStyle style = hud != null ? hud.Toolbar : null;
            if (style == null || style.ItemStyle == null)
                return false;

            var item = style.ItemStyle;
            string slotTexture = item.Texture.String;

            // Item size: the slot texture's pixel size times its scale (SetupToolbarStyle).
            Vector2 texturePx = MyScreenSpaceSprite.GetTextureSize(MyStringId.GetOrCompute(slotTexture));
            if (texturePx.X <= 0f || texturePx.Y <= 0f)
                return false;
            Vector2 itemSize = texturePx * item.ItemTextureScale / GuiOptimalSize;

            // Margins: from the style, else 2 px each side (SetupToolbarStyle).
            float left, right, top, bottom;
            if (item.Margin.HasValue)
            {
                var m = item.Margin.Value;
                left = m.Left;
                right = m.Right;
                top = m.Top;
                bottom = m.Botton;
            }
            else
            {
                left = right = 2f / GuiOptimalSize.X;
                top = bottom = 2f / GuiOptimalSize.Y;
            }

            // MyGuiControlGrid: step = item + max margin; FitSizeToItems size = top-left margin + step * cells.
            // The toolbar grid has one column per slot plus the trailing "0" slot.
            int columns = TOOLBAR_SLOT_COUNT + 1;
            Vector2 step = itemSize + new Vector2(Math.Max(left, right), Math.Max(top, bottom));
            Vector2 gridSize = new Vector2(left, top) + step * new Vector2(columns, 1);

            // MyGuiControlToolbar's size: the grid, the selected item label line and the colour panel stacked.
            float labelScale = style.SelectedItemTextScale ?? DEFAULT_LABEL_TEXT_SCALE;
            float colorPanelHeight = style.ColorPanelStyle != null ? style.ColorPanelStyle.Size.Y : 0f;
            Vector2 toolbarSize = new Vector2(gridSize.X,
                gridSize.Y + FONT_HEIGHT_PER_SCALE * labelScale + colorPanelHeight);

            Vector2 toolbarTopLeft = AlignTopLeft(style.CenterPosition, toolbarSize, style.OriginAlign);

            // The grid sits at the toolbar's bottom-right corner; items start after its top-left margin.
            Vector2 gridTopLeft = toolbarTopLeft + toolbarSize - gridSize;
            Vector2 firstItem = gridTopLeft + new Vector2(left, top);

            // The game truncates sprite rectangles to whole pixels (974.88 px draws at 974, 54.81 px is 54 tall).
            Vector2 position = Vector2.Floor(MyScreenSpace.NormalizedToPixels(firstItem));
            Vector2 size = Vector2.Floor(MyScreenSpace.NormalizedSizeToPixels(itemSize));
            slot = new RectangleF(position, size);
            firstItemNormalized = firstItem;
            stepNormalized = step;
            slotStyle = new ToolbarSlotStyle(slotTexture, item.TextureHighlight.String, item.FontNormal, item.FontHighlight,
                item.TextScale, labelScale);
            return true;
        }

        const string CENTER_PLATE_TEXTURE = "CenterPlate";
        const string INVENTORY_STAT = "player_inventory_capacity";
        const float STAT_REFERENCE_HEIGHT = 1080f;

        /// <summary>
        /// The vanilla HUD's toolbar plate (the "CenterPlate" background) and the inventory fill bar on it, in pixels
        /// relative to <paramref name="viewport"/>'s top left, as MyGuiScreenHudSpace places stat controls: the
        /// control's normalized position times the screen size, aligned by its OriginAlign, plus each style's
        /// OffsetPx and SizePx times the safe screen scale (1 at 1080p). The bar is the plate when the HUD has none.
        /// </summary>
        public static bool TryGetCenterPlate(RectangleF viewport, out RectangleF plate, out RectangleF inventoryBar)
        {
            plate = default(RectangleF);
            inventoryBar = default(RectangleF);
            MyHudDefinition hud = GetActiveHudDefinition();
            if (hud == null || hud.StatControls == null)
                return false;

            Vector2 screen = viewport.Size;
            float scale = screen.Y / STAT_REFERENCE_HEIGHT;
            foreach (var control in hud.StatControls)
            {
                if (control == null || control.StatStyles == null)
                    continue;
                bool found = false;
                bool hasBar = false;
                Vector2 origin = control.Position * screen + AlignOffset(control.OriginAlign) * screen;
                foreach (var style in control.StatStyles)
                {
                    var image = style as MyObjectBuilder_ImageStatVisualStyle;
                    if (image != null && image.Texture.String == CENTER_PLATE_TEXTURE)
                    {
                        plate = new RectangleF(origin + style.OffsetPx * scale, style.SizePx * scale);
                        found = true;
                    }
                    else if (style is MyObjectBuilder_ProgressBarStatVisualStyle &&
                             style.StatId.String == INVENTORY_STAT)
                    {
                        inventoryBar = new RectangleF(origin + style.OffsetPx * scale, style.SizePx * scale);
                        hasBar = true;
                    }
                }
                if (!found)
                    continue;
                if (!hasBar)
                    inventoryBar = plate;
                return true;
            }
            return false;
        }

        // Where an aligned control's position 0 lands, as a fraction of the screen (MyUtils.AlignCoord).
        static Vector2 AlignOffset(MyGuiDrawAlignEnum align)
        {
            string name = align.ToString();
            float x = name.Contains("HORISONTAL_CENTER") ? 0.5f : name.Contains("HORISONTAL_RIGHT") ? 1f : 0f;
            float y = name.Contains("VERTICAL_CENTER") ? 0.5f : name.Contains("VERTICAL_BOTTOM") ? 1f : 0f;
            return new Vector2(x, y);
        }

        static MyHudDefinition GetActiveHudDefinition()
        {
            string name = null;
            var session = MyAPIGateway.Session;
            var controlled = session != null && session.ControlledObject != null ? session.ControlledObject.Entity : null;

            var controller = controlled as IMyShipController;
            if (controller != null)
            {
                var definition = MyDefinitionManager.Static.GetCubeBlockDefinition(controller.BlockDefinition) as MyCockpitDefinition;
                if (definition != null)
                    name = definition.HUD;
            }
            else
            {
                var character = controlled as IMyCharacter;
                var definition = character != null ? character.Definition as MyCharacterDefinition : null;
                if (definition != null)
                    name = definition.HUD;
            }

            MyHudDefinition hud = null;
            if (!string.IsNullOrEmpty(name))
                hud = MyDefinitionManager.Static.GetDefinition<MyHudDefinition>(MyStringHash.GetOrCompute(name));
            return hud ?? MyDefinitionManager.Static.GetDefinition<MyHudDefinition>(MyStringHash.GetOrCompute(DEFAULT_HUD));
        }

        static Vector2 AlignTopLeft(Vector2 position, Vector2 size, MyGuiDrawAlignEnum align)
        {
            return MyUtils.GetCoordTopLeftFromAligned(position, size, align);
        }
    }
}
