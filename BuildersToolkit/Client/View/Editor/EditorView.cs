using Acrux.Controls;
using BuildersToolkit.Client.View.Editor.Clipboard;
using BuildersToolkit.Client.View.Editor.Environment;
using BuildersToolkit.Client.View.Editor.Fill;
using BuildersToolkit.Client.View.Editor.ToolSettings;
using BuildersToolkit.Client.ViewModel.Editor;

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

        EditorViewModel Model => (EditorViewModel)DataContext;

        // Each window's view is the dock's, built from its model by the view locator.
        ToolSettingsView SettingsPanel => (ToolSettingsView)DockHost.GetView(Model.ToolSettings);
        ClipboardView ClipboardPanel => (ClipboardView)DockHost.GetView(Model.Clipboard);
        FillView FillPanel => (FillView)DockHost.GetView(Model.Fill);
        EnvironmentView EnvironmentPanel => (EnvironmentView)DockHost.GetView(Model.Environment);

        /// <summary>Shows the current tool's settings sections in the tool settings window.</summary>
        internal void ShowToolSettings(System.Collections.Generic.IReadOnlyList<UserControl> sections)
        {
            SettingsPanel.SetSections(sections);
        }

        /// <summary>The clipboard window is on screen (open, and its dock's shown tab), with its model to draw.</summary>
        internal bool ShowsClipboardModel => DockHost.IsShown(Model.Clipboard) && ClipboardPanel.ShowsModel;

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
        /// The cursor is on the menu bar, the footer, the dock's windows or splitters, or an open menu, not on the
        /// world. Tested against bounds: an empty stretch of a window hits nothing in the tree, but is no place to
        /// start a camera drag. An open menu or drop-down takes the whole screen: the wheel scrolls its list and a
        /// click away only closes it.
        /// </summary>
        /// <param name="cursor">In pixels from the viewport's top left.</param>
        internal bool IsOverUi(VRageMath.Vector2 cursor)
        {
            if (MenuBar.IsOpen || MenuBar.IsPointerOver || SettingsPanel.IsDropDownOpen ||
                FillPanel.IsDropDownOpen || EnvironmentPanel.IsDropDownOpen)
                return true;
            VRageMath.Vector2 point = cursor / _scale + _origin;
            return Contains(MenuBar, point) || Contains(Footer, point) || DockHost.IsOverUi(point);
        }

        static bool Contains(Acrux.Core.VisualElement element, VRageMath.Vector2 point)
        {
            return element.IsVisible && element.Bounds.Contains(point);
        }
    }
}
