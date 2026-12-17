using System;
using Acrux.Controls;
using BuildersToolkit.Client.Hud;
using Sandbox.ModAPI;
using VRageMath;

namespace BuildersToolkit.Client.View
{
    public sealed partial class HudView : UserControl
    {
        // Resources for Data/Gui/Styles/BuildersToolkit/Hud.xaml; DesignTheme gives the preview the same keys.
        internal const string SLOT_TEXTURE = "toolbarSlotTexture";
        internal const string SLOT_HIGHLIGHT_TEXTURE = "toolbarSlotHighlightTexture";
        internal const string SLOT_FONT = "toolbarSlotFont";
        internal const string SLOT_HIGHLIGHT_FONT = "toolbarSlotHighlightFont";
        internal const string SLOT_TEXT_SCALE = "toolbarSlotTextScale";
        internal const string LABEL_TEXT_SCALE = "toolbarLabelTextScale";
        internal const string SLOT_WIDTH = "toolbarSlotWidth";
        internal const string SLOT_HEIGHT = "toolbarSlotHeight";
        internal const string PANEL_OPACITY = "hudPanelOpacity";

        // Gaps in 1080p pixels, truncated to whole pixels on screen as the game does its own.
        const float SLOT_GAP = 46f;
        const float PICKER_GAP = 8f;
        const float PICKED_NAME_GAP = 8f;
        const float SIMPLE_HINTS_TOP = 70f;
        const float TOOLBAR_ROWS_GAP = 4f;

        // MyGuiScreenHudSpace puts the context help right-aligned at 99% of the screen's width, its top at 28% of its
        // height; MyGuiControlContextHelp fades its background to 0.9 of the HUD background opacity.
        const float PANEL_RIGHT = 0.01f;
        const float PANEL_TOP = 0.28f;
        const float PANEL_ALPHA = 0.9f;

        readonly float _toastTop;
        Vector2 _origin;
        float _scale = 1f;
        bool _published;
        ToolbarSlotStyle _style;
        Vector2 _slotSize;
        float _panelOpacity;

        public HudView()
        {
            InitializeComponent();
            _toastTop = Toast.Margin.Y;
        }

        // Moves the parts to the vanilla HUD's layout on this viewport and publishes its look, before the tree is
        // arranged at scale pixels per 1080p pixel. False when the toolbar's layout is unknown.
        internal bool Place(RectangleF viewport, float scale)
        {
            RectangleF firstSlot;
            ToolbarSlotStyle style;
            if (!VanillaToolbarLayout.TryGetFirstSlot(out firstSlot, out style))
                return false;
            _origin = viewport.Position;
            _scale = scale;
            Publish(style, firstSlot.Size / scale, PANEL_ALPHA * HudBackgroundOpacity());

            // In pixels from the viewport's top left, then in the tree's units.
            float slotLeft = firstSlot.X - Pixels(SLOT_GAP) - firstSlot.Width - viewport.X;
            float slotTop = firstSlot.Y - viewport.Y;
            SlotHost.Margin = Units(slotLeft, slotTop, 0f, 0f);
            PickerHost.Margin = Units(0f, 0f, viewport.Width - (slotLeft + firstSlot.Width),
                viewport.Height - slotTop + Pixels(PICKER_GAP));
            PickedNameHost.Margin = Units(0f, slotTop, viewport.Width - slotLeft + Pixels(PICKED_NAME_GAP), 0f);
            SimpleHintsHost.Margin = Units(0f, viewport.Height * 0.5f + Pixels(SIMPLE_HINTS_TOP), 0f, 0f);
            RightColumn.Margin = Units(0f, 0f, Floor(viewport.Width * PANEL_RIGHT), 0f);
            PanelHost.Margin = Units(0f, Floor(viewport.Height * PANEL_TOP), 0f, 0f);

            RectangleF plate, bar;
            bool hasPlate = VanillaToolbarLayout.TryGetCenterPlate(viewport, out plate, out bar);
            ToolbarRows.IsVisible = hasPlate;
            if (hasPlate)
            {
                ToolbarRows.Width = Floor(bar.Width) / scale;
                ToolbarRows.Margin = Units(Floor(bar.X), 0f, 0f,
                    viewport.Height - (Floor(plate.Y) - Pixels(TOOLBAR_ROWS_GAP)));
            }
            return true;
        }

        internal float SlotBlink
        {
            set { Slot.BlinkOpacity = value; }
        }

        // 0 just above the screen, 1 in its place.
        internal void SlideToast(float progress)
        {
            float height = Toast.FrameHeight;
            Toast.Margin = new Vector4(0f, -height + (_toastTop + height) * progress, 0f, 0f);
        }

        // The toast as last arranged, in pixels from the viewport's top left.
        internal RectangleF ToastBounds => ToViewport(Toast.FrameBounds);

        internal RectangleF ToastModelBounds => ToViewport(Toast.ModelBounds);

        internal float PanelOpacity => _panelOpacity;

        // Re-styling every part that uses a resource, so only on a change (a cockpit has its own HUD, the player can
        // change the HUD opacity or the resolution).
        void Publish(ToolbarSlotStyle style, Vector2 slotSize, float panelOpacity)
        {
            if (!_published || !style.Equals(_style))
            {
                Resources.Add(SLOT_TEXTURE, style.Texture);
                Resources.Add(SLOT_HIGHLIGHT_TEXTURE, style.HighlightTexture);
                Resources.Add(SLOT_FONT, style.Font);
                Resources.Add(SLOT_HIGHLIGHT_FONT, style.HighlightFont);
                Resources.Add(SLOT_TEXT_SCALE, style.TextScale);
                Resources.Add(LABEL_TEXT_SCALE, style.LabelTextScale);
                _style = style;
            }
            if (!_published || slotSize != _slotSize)
            {
                Resources.Add(SLOT_WIDTH, slotSize.X);
                Resources.Add(SLOT_HEIGHT, slotSize.Y);
                _slotSize = slotSize;
            }
            if (!_published || panelOpacity != _panelOpacity)
            {
                Resources.Add(PANEL_OPACITY, panelOpacity);
                _panelOpacity = panelOpacity;
            }
            _published = true;
        }

        static float HudBackgroundOpacity()
        {
            var config = MyAPIGateway.Session != null ? MyAPIGateway.Session.Config : null;
            return config != null ? config.HUDBkOpacity : 1f;
        }

        float Pixels(float units)
        {
            return Floor(units * _scale);
        }

        Vector4 Units(float left, float top, float right, float bottom)
        {
            return new Vector4(left, top, right, bottom) / _scale;
        }

        // ArrangeViewport lays the tree out from the viewport's origin and scales it about that point.
        RectangleF ToViewport(RectangleF bounds)
        {
            return new RectangleF((bounds.Position - _origin) * _scale, bounds.Size * _scale);
        }

        static float Floor(float value)
        {
            return (float)Math.Floor(value);
        }
    }
}
