using Acrux.Controls;

namespace BuildersToolkit.Client.View.Editor
{
    public sealed partial class EditorView : Window
    {
        public EditorView()
        {
            InitializeComponent();
            ConfirmHost.Child = ConfirmElement;
        }

        // EditorScreen asks through it (EditorConfirm).
        internal readonly MessageBox ConfirmElement = new MessageBox();

        // The viewport the tree was last arranged in, to turn its units into pixels.
        VRageMath.Vector2 _origin;
        float _scale = 1f;

        internal void SetViewport(VRageMath.RectangleF viewport, float scale)
        {
            _origin = viewport.Position;
            _scale = scale;
        }

        /// <summary>Shows the current tool's settings sections in the tool settings window.</summary>
        internal void ShowToolSettings(System.Collections.Generic.IReadOnlyList<UserControl> sections)
        {
            SettingsPanel.SetSections(sections);
        }

        /// <summary>The clipboard window is open, with its model to draw.</summary>
        internal bool ShowsClipboardModel => ClipboardPanel.IsVisible && ClipboardPanel.ShowsModel;

        /// <summary>
        /// Where the clipboard's model goes, in pixels from the viewport's top left, as last arranged.
        /// </summary>
        internal VRageMath.RectangleF ClipboardBounds
        {
            get
            {
                VRageMath.RectangleF bounds = ClipboardPanel.FrameBounds;
                return new VRageMath.RectangleF((bounds.Position - _origin) * _scale, bounds.Size * _scale);
            }
        }

        /// <summary>
        /// The cursor is on the editor's panels, a splitter or an open menu, not on the world. Tested against the
        /// panels' bounds: an empty stretch of a panel hits nothing in the tree, but is no place to start a camera
        /// drag. An open menu or drop-down takes the whole screen: the wheel scrolls its list and a click away only
        /// closes it.
        /// </summary>
        /// <param name="cursor">In pixels from the viewport's top left.</param>
        internal bool IsOverUi(VRageMath.Vector2 cursor)
        {
            if (MenuBar.IsOpen || MenuBar.IsPointerOver || SettingsPanel.IsDropDownOpen ||
                FillPanel.IsDropDownOpen || EnvironmentPanel.IsDropDownOpen)
                return true;
            VRageMath.Vector2 point = cursor / _scale + _origin;
            return Contains(MenuBar, point) || Contains(ToolsPanel, point) || Contains(SettingsPanel, point) ||
                   Contains(ClipboardPanel, point) || Contains(GridPanel, point) || Contains(FillPanel, point) ||
                   Contains(EnvironmentPanel, point) ||
                   Contains(Footer, point) ||
                   Contains(SelectionOptionsPanel, point) || Contains(PlacementOptionsPanel, point) ||
                   Contains(LeftSplitter, point) || Contains(RightSplitter, point) ||
                   Contains(LeftRowSplitter, point) || Contains(RightRowSplitter, point) ||
                   Contains(FillSplitter, point) || Contains(EnvironmentSplitter, point);
        }

        static bool Contains(Acrux.Core.VisualElement element, VRageMath.Vector2 point)
        {
            return element.IsVisible && element.Bounds.Contains(point);
        }
    }
}
