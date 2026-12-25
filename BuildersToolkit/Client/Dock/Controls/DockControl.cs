using System;
using System.Collections.Generic;
using System.Text;
using Acrux.Controls;
using Acrux.Core;
using Acrux.Core.Input;
using Acrux.Core.PropertySystem;
using Acrux.Layout;
using Acrux.Styling;
using BuildersToolkit.Client.Dock.Model;
using VRageMath;

namespace BuildersToolkit.Client.Dock.Controls
{
    /// <summary>
    /// Shows a <see cref="DockFactory"/>'s layout: the docked tree filling the control, the floating windows over it,
    /// and while a tool is dragged, the dock targets under the cursor. Each tool's view comes from the first
    /// DataTemplate matching it, in this control's <c>DataTemplates</c> or an ancestor's, and is kept while the tool
    /// moves. Controls for the layout's docks are kept by model, so a change only rearranges them.
    /// </summary>
    public sealed class DockControl : Panel
    {
        public static readonly StyledProperty<DockFactory> FactoryProperty =
            StyledProperty.Register<DockControl, DockFactory>(nameof(Factory), null);

        const float FLOAT_MAX_WIDTH = 480;
        const float FLOAT_MAX_HEIGHT = 600;
        const float KEEP_VISIBLE = 60;

        readonly Panel _docked = new Panel();
        readonly Panel _viewport = new Panel { IsHitTestVisible = false };
        readonly Canvas _windowLayer = new Canvas();
        readonly DockTargets _targets;

        readonly Dictionary<Tool, VisualElement> _views = new Dictionary<Tool, VisualElement>();
        readonly Dictionary<ToolDock, ToolDockControl> _toolDocks = new Dictionary<ToolDock, ToolDockControl>();
        readonly Dictionary<ProportionalDock, ProportionalStackPanel> _panels =
            new Dictionary<ProportionalDock, ProportionalStackPanel>();
        readonly Dictionary<DockWindow, DockWindowControl> _windows = new Dictionary<DockWindow, DockWindowControl>();
        // Placed tools, followed for IsAvailable, which shows or hides their tabs and docks without a layout change.
        readonly HashSet<Tool> _followed = new HashSet<Tool>();

        DockFactory _factory;
        string _signature;
        Drag _drag;

        public DockControl()
        {
            Classes.Add("dock-control");
            _targets = new DockTargets();
            AddChild(_docked);
            AddChild(_windowLayer);
            AddChild(_targets);
        }

        public DockFactory Factory
        {
            get { return GetValue(FactoryProperty); }
            set { SetValue(FactoryProperty, value); }
        }

        public bool IsDragging => _drag != null;

        public bool IsOverUi(Vector2 point)
        {
            if (_drag != null)
                return true;
            foreach (DockWindowControl window in _windows.Values)
                if (window.IsVisible && window.Bounds.Contains(point))
                    return true;
            foreach (ToolDockControl dock in _toolDocks.Values)
                if (dock.IsVisible && dock.Bounds.Contains(point))
                    return true;
            foreach (ProportionalStackPanel panel in _panels.Values)
                foreach (DockSplitter splitter in panel.Splitters)
                    if (splitter.IsVisible && splitter.Bounds.Contains(point))
                        return true;
            return false;
        }

        public bool IsShown(Tool tool)
        {
            if (_factory == null || !_factory.IsPlaced(tool))
                return false;
            var dock = (ToolDock)tool.Owner;
            return !dock.IsCollapsed && ShownTool(dock) == tool;
        }

        /// <summary>Where the dragged tool's view would be in its ghost, in the tree's units; null while there is no ghost.</summary>
        public RectangleF? GhostContent(Tool tool)
        {
            if (_drag == null || _drag.Tool != tool || _drag.Window != null || _drag.Target != null)
                return null;
            return new RectangleF(Bounds.X + _drag.At.X, Bounds.Y + _drag.At.Y + ToolDockControl.HEADER, _drag.Size.X,
                Math.Max(0, _drag.Size.Y - ToolDockControl.HEADER));
        }

        public VisualElement GetView(Tool tool)
        {
            return ViewFor(tool);
        }

        internal static Tool ShownTool(ToolDock dock)
        {
            var active = dock.ActiveDockable as Tool;
            if (active != null && active.IsAvailable)
                return active;
            foreach (Dockable dockable in dock.VisibleDockables)
            {
                var tool = dockable as Tool;
                if (tool != null && tool.IsAvailable)
                    return tool;
            }
            return null;
        }

        internal static bool IsDrawn(Dockable dockable)
        {
            var tool = dockable as Tool;
            if (tool != null)
                return tool.IsAvailable;
            var dock = dockable as DockBase;
            if (dock == null)
                return false;
            foreach (Dockable child in dock.VisibleDockables)
                if (IsDrawn(child))
                    return true;
            return false;
        }

        protected override void OnPropertyChanged(IStyledProperty property)
        {
            base.OnPropertyChanged(property);
            if (property == FactoryProperty)
                Attach(Factory);
        }

        void Attach(DockFactory factory)
        {
            foreach (Tool tool in _followed)
                tool.PropertyChanged -= OnToolChanged;
            _followed.Clear();
            if (_factory != null)
                _factory.LayoutChanged -= Refresh;
            _factory = factory;
            _signature = null;
            if (_factory != null)
                _factory.LayoutChanged += Refresh;
            Refresh();
        }

        void Refresh()
        {
            if (_factory == null)
            {
                _docked.ClearChildren();
                _windowLayer.ClearChildren();
                return;
            }
            string signature = Signature();
            if (signature != _signature)
            {
                _signature = signature;
                Restructure();
            }
            Follow();
            foreach (ToolDockControl dock in _toolDocks.Values)
            {
                dock.IsVisible = IsDrawn(dock.Dock);
                dock.Sync();
            }
            foreach (ProportionalStackPanel panel in _panels.Values)
            {
                panel.IsVisible = IsDrawn(panel.Dock);
                panel.InvalidateMeasure();
            }
            foreach (DockWindowControl window in _windows.Values)
            {
                window.IsVisible = IsDrawn(window.Window.Layout);
                window.Place();
            }
        }

        void Follow()
        {
            var placed = new HashSet<Tool>(_factory.PlacedTools());
            foreach (Tool tool in placed)
                if (_followed.Add(tool))
                    tool.PropertyChanged += OnToolChanged;
            _followed.RemoveWhere(tool =>
            {
                if (placed.Contains(tool))
                    return false;
                tool.PropertyChanged -= OnToolChanged;
                return true;
            });
        }

        void OnToolChanged(Adk.Mvvm.ObservableObject sender, string property)
        {
            if (property == nameof(Tool.IsAvailable))
                Refresh();
        }

        void Restructure()
        {
            var toolDocks = new HashSet<ToolDock>();
            var panels = new HashSet<ProportionalDock>();
            var windows = new HashSet<DockWindow>();

            _docked.ClearChildren();
            RootDock root = _factory.Root;
            if (root.VisibleDockables.Count > 0)
                _docked.AddChild(Build(root.VisibleDockables[0], toolDocks, panels));

            _windowLayer.ClearChildren();
            foreach (DockWindow window in root.Windows)
            {
                DockWindowControl control;
                if (!_windows.TryGetValue(window, out control))
                    _windows[window] = control = new DockWindowControl(this, window);
                windows.Add(window);
                control.SetLayout(Build(window.Layout, toolDocks, panels));
                _windowLayer.AddChild(control);
            }

            foreach (ToolDock dock in new List<ToolDock>(_toolDocks.Keys))
                if (!toolDocks.Contains(dock))
                {
                    _toolDocks[dock].Release();
                    _toolDocks.Remove(dock);
                }
            foreach (ProportionalDock dock in new List<ProportionalDock>(_panels.Keys))
                if (!panels.Contains(dock))
                    _panels.Remove(dock);
            foreach (DockWindow window in new List<DockWindow>(_windows.Keys))
                if (!windows.Contains(window))
                    _windows.Remove(window);
        }

        VisualElement Build(Dockable dockable, HashSet<ToolDock> toolDocks, HashSet<ProportionalDock> panels)
        {
            if (dockable is ViewportDock)
            {
                Detach(_viewport);
                return _viewport;
            }
            var toolDock = dockable as ToolDock;
            if (toolDock != null)
            {
                ToolDockControl control;
                if (!_toolDocks.TryGetValue(toolDock, out control))
                    _toolDocks[toolDock] = control = new ToolDockControl(this, toolDock);
                toolDocks.Add(toolDock);
                Detach(control);
                return control;
            }
            var proportional = (ProportionalDock)dockable;
            ProportionalStackPanel panel;
            if (!_panels.TryGetValue(proportional, out panel))
                _panels[proportional] = panel = new ProportionalStackPanel(this, proportional);
            panels.Add(proportional);
            var items = new List<VisualElement>();
            foreach (Dockable child in proportional.VisibleDockables)
                items.Add(Build(child, toolDocks, panels));
            Detach(panel);
            panel.SetItems(items);
            return panel;
        }

        // Activation, proportions and window rectangles are left out: they only refresh the controls in place.
        string Signature()
        {
            var text = new StringBuilder();
            RootDock root = _factory.Root;
            if (root.VisibleDockables.Count > 0)
                AppendSignature(text, root.VisibleDockables[0]);
            foreach (DockWindow window in root.Windows)
            {
                text.Append('|');
                AppendSignature(text, window.Layout);
            }
            return text.ToString();
        }

        void AppendSignature(StringBuilder text, Dockable dockable)
        {
            text.Append(dockable.Id).Append('#').Append(dockable.GetHashCode());
            var dock = dockable as DockBase;
            if (dock == null)
                return;
            text.Append('(');
            foreach (Dockable child in dock.VisibleDockables)
            {
                AppendSignature(text, child);
                text.Append(',');
            }
            text.Append(')');
        }

        internal VisualElement ViewFor(Tool tool)
        {
            VisualElement view;
            if (_views.TryGetValue(tool, out view))
                return view;
            view = tool.Content as VisualElement;
            if (view == null)
            {
                view = BuildView(tool) ?? new TextBlock { Text = tool.Title };
                view.DataContext = tool;
            }
            _views[tool] = view;
            return view;
        }

        VisualElement BuildView(Tool tool)
        {
            IDataTemplate template = this.FindDataTemplate(tool, null);
            return template == null ? null : template.Build(tool) as VisualElement;
        }

        internal static void Detach(VisualElement element)
        {
            VisualElement parent = element.Parent;
            if (parent == null)
                return;
            var decorator = parent as Decorator;
            if (decorator != null && decorator.Child == element)
                decorator.Child = null;
            else
                parent.RemoveChild(element);
        }

        internal void BringToFront(Tool tool)
        {
            DockWindow window = _factory.WindowOf(tool);
            if (window != null)
                BringToFront(window);
        }

        internal void BringToFront(DockWindow window)
        {
            var windows = _factory.Root.Windows;
            int index = windows.IndexOf(window);
            if (index < 0 || index == windows.Count - 1)
                return;
            windows.Move(index, windows.Count - 1);
            DockWindowControl control;
            if (_windows.TryGetValue(window, out control))
                _windowLayer.MoveChild(control, _windowLayer.LogicalChildren.Count - 1);
            // The order alone changed: the controls are already where the new signature puts them.
            _signature = Signature();
        }

        // A tool that is not alone in a floating window leaves its dock only at the drop: the pressed tab must stay in the
        // tree to keep the pointer.
        internal bool BeginDrag(Tool tool, Vector2 point, Vector2 grab)
        {
            if (_drag != null || !tool.CanDrag)
                return false;
            DockWindow window = _factory.WindowOf(tool);
            bool alone = window != null && window.Layout is ToolDock && window.Layout.VisibleDockables.Count == 1;
            var drag = new Drag { Tool = tool };
            if (alone)
            {
                drag.Window = window;
                drag.Grab = point - Bounds.Position - new Vector2(window.X, window.Y);
            }
            else
            {
                if (!tool.CanFloat)
                    return false;
                Vector2 size = new Vector2(300, 240);
                ToolDockControl source;
                var owner = tool.Owner as ToolDock;
                if (owner != null && _toolDocks.TryGetValue(owner, out source) && source.Bounds.Width > 0)
                    size = source.Bounds.Size;
                size.X = Math.Max(DockWindowControl.MIN_WIDTH, Math.Min(FLOAT_MAX_WIDTH, size.X));
                size.Y = Math.Max(DockWindowControl.MIN_HEIGHT, Math.Min(FLOAT_MAX_HEIGHT, size.Y));
                grab.X = Math.Min(grab.X, size.X - 20);
                drag.Size = size;
                drag.Grab = grab;
            }
            _drag = drag;
            DragMove(point);
            return true;
        }

        internal void DragMove(Vector2 point)
        {
            if (_drag == null)
                return;
            Vector2 local = Clamp(point - Bounds.Position - _drag.Grab, _drag.Window != null
                ? new Vector2(_drag.Window.Width, _drag.Window.Height)
                : _drag.Size);
            _drag.At = local;
            if (_drag.Window != null)
            {
                _drag.Window.X = local.X;
                _drag.Window.Y = local.Y;
                DockWindowControl control;
                if (_windows.TryGetValue(_drag.Window, out control))
                    control.Place();
            }

            RectangleF overBounds;
            Dockable over = DockAt(point, _drag.Window, out overBounds);
            DockOperation operation;
            bool onEdge;
            Dockable target = null;
            if (_targets.Update(_factory, _drag.Tool, over, overBounds, _docked.Bounds, point, out operation,
                    out onEdge))
                target = onEdge ? _factory.Root : over;
            _drag.Target = target;
            _drag.Operation = operation;
            if (_drag.Window == null)
                _targets.ShowGhost(target == null, new RectangleF(Bounds.X + local.X, Bounds.Y + local.Y, _drag.Size.X,
                    _drag.Size.Y));
        }

        internal void DragEnd()
        {
            Drag drag = EndDrag();
            if (drag == null)
                return;
            if (drag.Target != null && _factory.Dock(drag.Tool, drag.Target, drag.Operation))
                return;
            if (drag.Window == null)
                BringToFront(_factory.FloatDockable(drag.Tool, drag.At.X, drag.At.Y, drag.Size.X, drag.Size.Y));
            else
                _factory.NotifyLayoutChanged();
        }

        internal void DragCancel()
        {
            Drag drag = EndDrag();
            if (drag != null && drag.Window != null)
                _factory.NotifyLayoutChanged();
        }

        Drag EndDrag()
        {
            Drag drag = _drag;
            _drag = null;
            _targets.Hide();
            return drag;
        }

        Vector2 Clamp(Vector2 at, Vector2 size)
        {
            return new Vector2(Math.Max(KEEP_VISIBLE - size.X, Math.Min(Bounds.Width - KEEP_VISIBLE, at.X)),
                Math.Max(0, Math.Min(Bounds.Height - ToolDockControl.HEADER, at.Y)));
        }

        Dockable DockAt(Vector2 point, DockWindow dragged, out RectangleF bounds)
        {
            ToolDockControl dock = ToolDockAt(point, dragged);
            if (dock != null)
            {
                bounds = dock.Bounds;
                return dock.Dock;
            }
            bounds = _viewport.Bounds;
            if (_viewport.Parent != null && bounds.Contains(point) && !InWindow(point, dragged))
                foreach (Dockable dockable in _factory.Root.VisibleDockables)
                    return FindViewport(dockable);
            return null;
        }

        bool InWindow(Vector2 point, DockWindow dragged)
        {
            foreach (KeyValuePair<DockWindow, DockWindowControl> window in _windows)
                if (window.Key != dragged && window.Value.IsVisible && window.Value.Bounds.Contains(point))
                    return true;
            return false;
        }

        static Dockable FindViewport(Dockable dockable)
        {
            if (dockable is ViewportDock)
                return dockable;
            var dock = dockable as DockBase;
            if (dock == null)
                return null;
            foreach (Dockable child in dock.VisibleDockables)
            {
                Dockable found = FindViewport(child);
                if (found != null)
                    return found;
            }
            return null;
        }

        ToolDockControl ToolDockAt(Vector2 point, DockWindow dragged)
        {
            var windows = _factory.Root.Windows;
            for (int i = windows.Count - 1; i >= 0; i--)
            {
                DockWindow window = windows[i];
                DockWindowControl control;
                if (window == dragged || !_windows.TryGetValue(window, out control) || !control.IsVisible ||
                    !control.Bounds.Contains(point))
                    continue;
                foreach (ToolDockControl dock in _toolDocks.Values)
                    if (dock.IsVisible && dock.Bounds.Contains(point) && _factory.WindowOf(dock.Dock) == window)
                        return dock;
                return null;
            }
            foreach (ToolDockControl dock in _toolDocks.Values)
                if (dock.IsVisible && dock.Bounds.Contains(point) && _factory.WindowOf(dock.Dock) == null)
                    return dock;
            return null;
        }

        sealed class Drag
        {
            public Tool Tool;
            // Null while the tool's window is a ghost.
            public DockWindow Window;
            public Vector2 Grab;
            public Vector2 Size;
            public Vector2 At;
            public Dockable Target;
            public DockOperation Operation;
        }
    }
}
