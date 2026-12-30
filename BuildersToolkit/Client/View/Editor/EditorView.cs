using Acrux.Controls;
using BuildersToolkit.Client.View.Editor.Clipboard;
using BuildersToolkit.Client.View.Editor.Environment;
using BuildersToolkit.Client.View.Editor.Fill;
using BuildersToolkit.Client.View.Editor.Operations;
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

        internal readonly MessageBox ConfirmElement = new MessageBox();

        VRageMath.Vector2 _origin;
        float _scale = 1f;

        internal void SetViewport(VRageMath.RectangleF viewport, float scale)
        {
            _origin = viewport.Position;
            _scale = scale;
        }

        EditorViewModel Model => (EditorViewModel)DataContext;

        ToolSettingsView SettingsPanel => (ToolSettingsView)DockHost.GetView(Model.ToolSettings);
        ClipboardView ClipboardPanel => (ClipboardView)DockHost.GetView(Model.Clipboard);
        FillView FillPanel => (FillView)DockHost.GetView(Model.Fill);
        OperationView OperationPanel => (OperationView)DockHost.GetView(Model.Operation);
        EnvironmentView EnvironmentPanel => (EnvironmentView)DockHost.GetView(Model.Environment);

        internal bool ShowsClipboardModel => DockHost.IsShown(Model.Clipboard) && ClipboardPanel.ShowsModel;

        // In pixels from the viewport's top left, as is ClipboardGhostBounds.
        internal VRageMath.RectangleF ClipboardBounds => ToPixels(ClipboardPanel.FrameBounds);

        internal VRageMath.RectangleF? ClipboardGhostBounds
        {
            get
            {
                VRageMath.RectangleF? ghost = DockHost.GhostContent(Model.Clipboard);
                if (!ghost.HasValue)
                    return null;
                VRageMath.RectangleF bounds = ghost.Value;
                float caption = ClipboardPanel.Bounds.Height - ClipboardPanel.FrameBounds.Height;
                bounds.Height = System.Math.Max(1f, bounds.Height - caption);
                return ToPixels(bounds);
            }
        }

        VRageMath.RectangleF ToPixels(VRageMath.RectangleF bounds)
        {
            return new VRageMath.RectangleF((bounds.Position - _origin) * _scale, bounds.Size * _scale);
        }

        internal bool IsMenuOpen => MenuBar.IsOpen;

        // Tested against bounds: an empty stretch of a window hits nothing in the tree, but is no place to start a camera
        // drag. An open menu or drop-down takes the whole screen: the wheel scrolls its list and a click away closes it.
        internal bool IsOverUi(VRageMath.Vector2 cursor)
        {
            if (MenuBar.IsOpen || MenuBar.IsPointerOver || SettingsPanel.IsDropDownOpen ||
                FillPanel.IsDropDownOpen || OperationPanel.IsDropDownOpen ||
                EnvironmentPanel.IsDropDownOpen)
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
