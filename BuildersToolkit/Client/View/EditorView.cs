using Acrux.Controls;

namespace BuildersToolkit.Client.View
{
    public sealed partial class EditorView : Window
    {
        public EditorView()
        {
            InitializeComponent();
        }

        // The viewport the tree was last arranged in, to turn its units into pixels.
        VRageMath.Vector2 _origin;
        float _scale = 1f;

        internal void SetViewport(VRageMath.RectangleF viewport, float scale)
        {
            _origin = viewport.Position;
            _scale = scale;
        }

        /// <summary>Where the clipboard's model goes, in pixels from the viewport's top left, as last arranged.</summary>
        internal VRageMath.RectangleF ClipboardBounds
        {
            get
            {
                VRageMath.RectangleF bounds = ClipboardFrame.Bounds;
                return new VRageMath.RectangleF((bounds.Position - _origin) * _scale, bounds.Size * _scale);
            }
        }

        /// <summary>
        /// The cursor is on the editor's panels, a splitter or an open menu, not on the world. Tested against the panels'
        /// bounds: an empty stretch of a panel hits nothing in the tree, but is no place to start a camera drag.
        /// </summary>
        /// <param name="cursor">In pixels from the viewport's top left.</param>
        internal bool IsOverUi(VRageMath.Vector2 cursor)
        {
            if (MenuBar.IsOpen || MenuBar.IsPointerOver)
                return true;
            VRageMath.Vector2 point = cursor / _scale + _origin;
            return Contains(MenuBar, point) || Contains(ToolsPanel, point) || Contains(SettingsPanel, point) ||
                   Contains(ClipboardPanel, point) || Contains(GridPanel, point) || Contains(Footer, point) ||
                   Contains(SelectionOptionsPanel, point) || Contains(PlacementOptionsPanel, point) ||
                   Contains(LeftSplitter, point) || Contains(RightSplitter, point) ||
                   Contains(LeftRowSplitter, point) || Contains(RightRowSplitter, point);
        }

        static bool Contains(Acrux.Core.VisualElement element, VRageMath.Vector2 point)
        {
            return element.IsVisible && element.Bounds.Contains(point);
        }
    }
}
