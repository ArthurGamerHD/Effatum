using System;
using System.Collections.Generic;
using Acrux.Controls;
using Acrux.Core;
using Acrux.Core.Input;
using Acrux.Layout;
using Adk.Mvvm;
using BuildersToolkit.Client.Dock.Model;
using VRageMath;

namespace BuildersToolkit.Client.Dock.Controls
{
    /// <summary>
    /// A <see cref="ToolDock"/>: its tabs in a band across the top (one tab, the band's whole width, while it holds one
    /// tool) with a button that folds the dock to the band, over the active tool's view. The fold button sits just
    /// left of a single tab's close button, or at the band's right end past several tabs.
    /// Styled by class: dock-tool (collapsed), dock-tab-strip, dock-tab (active, single), dock-tab-title,
    /// dock-tab-close, dock-collapse (collapsed) and dock-content.
    /// </summary>
    public sealed class ToolDockControl : Panel
    {
        public const float HEADER = 28;
        const float COLLAPSE_WIDTH = 24;

        readonly DockControl _host;
        readonly DockTabStrip _strip;
        readonly Panel _content = new Panel();
        readonly Button _collapse;

        bool _single;
        readonly Dictionary<Tool, DockTab> _tabs = new Dictionary<Tool, DockTab>();
        readonly List<Tool> _order = new List<Tool>();

        internal ToolDockControl(DockControl host, ToolDock dock)
        {
            _host = host;
            Dock = dock;
            _strip = new DockTabStrip();
            Classes.Add("dock-tool");
            _content.Classes.Add("dock-content");
            _content.ClipToBounds = true;
            AddChild(_content);
            AddChild(_strip);
            _collapse = new Button
            {
                Command = new DelegateCommand(_ => _host.Factory.SetCollapsed(Dock, !Dock.IsCollapsed))
            };
            _collapse.Classes.Add("dock-collapse");
            AddChild(_collapse);
        }

        /// <summary>Folded to its title band.</summary>
        internal bool IsCollapsed => Dock.IsCollapsed;

        public ToolDock Dock { get; }

        internal RectangleF HeaderBounds => _strip.Bounds;

        /// <summary>Brings the tabs and the shown view in line with the dock.</summary>
        internal void Sync()
        {
            bool reorder = _order.Count != Dock.VisibleDockables.Count;
            for (int i = 0; !reorder && i < _order.Count; i++)
                reorder = _order[i] != Dock.VisibleDockables[i];
            if (reorder)
            {
                _order.Clear();
                foreach (Dockable dockable in Dock.VisibleDockables)
                {
                    var tool = dockable as Tool;
                    if (tool != null)
                        _order.Add(tool);
                }
                var stale = new List<Tool>();
                foreach (Tool tool in _tabs.Keys)
                    if (!_order.Contains(tool))
                        stale.Add(tool);
                foreach (Tool tool in stale)
                {
                    _tabs[tool].Detach();
                    _tabs.Remove(tool);
                }
                _strip.ClearChildren();
                foreach (Tool tool in _order)
                {
                    DockTab tab;
                    if (!_tabs.TryGetValue(tool, out tab))
                        _tabs[tool] = tab = new DockTab(_host, tool);
                    _strip.AddChild(tab);
                }
            }
            int available = 0;
            foreach (Tool tool in _order)
                if (tool.IsAvailable)
                    available++;
            Tool shown = DockControl.ShownTool(Dock);
            foreach (KeyValuePair<Tool, DockTab> tab in _tabs)
            {
                tab.Value.IsVisible = tab.Key.IsAvailable;
                tab.Value.Classes.Set("single", available == 1);
                tab.Value.Reserve = available == 1 ? COLLAPSE_WIDTH : 0;
                tab.Value.IsActive = tab.Key == shown;
            }
            _strip.InvalidateMeasure();
            if (_single != (available == 1))
            {
                _single = available == 1;
                InvalidateMeasure();
            }
            Classes.Set("collapsed", Dock.IsCollapsed);
            _collapse.Classes.Set("collapsed", Dock.IsCollapsed);

            if (_content.IsVisible == Dock.IsCollapsed)
            {
                _content.IsVisible = !Dock.IsCollapsed;
                InvalidateMeasure();
            }

            VisualElement view = shown == null ? null : _host.ViewFor(shown);
            VisualElement current = _content.LogicalChildren.Count > 0 ? _content.LogicalChildren[0] : null;
            if (view != current)
            {
                _content.ClearChildren();
                if (view != null)
                {
                    DockControl.Detach(view);
                    _content.AddChild(view);
                }
            }
        }

        /// <summary>The dock left the layout: its tabs stop following their tools.</summary>
        internal void Release()
        {
            foreach (DockTab tab in _tabs.Values)
                tab.Detach();
            _tabs.Clear();
            _order.Clear();
            _strip.ClearChildren();
            _content.ClearChildren();
        }

        // A single tab spans the band and keeps room for the fold button before its close button; past several tabs
        // the fold button takes the band's right end.
        float StripWidth(float width)
        {
            return _single ? width : Math.Max(0, width - COLLAPSE_WIDTH);
        }

        protected override Vector2 MeasureOverride(Vector2 availableSize)
        {
            float stripWidth = StripWidth(availableSize.X);
            _strip.Measure(new Vector2(stripWidth, HEADER));
            _collapse.Measure(new Vector2(COLLAPSE_WIDTH, HEADER));
            if (Dock.IsCollapsed)
                return new Vector2(Finite(availableSize.X), HEADER);
            _content.Measure(new Vector2(availableSize.X, Math.Max(0, availableSize.Y - HEADER)));
            return new Vector2(Finite(availableSize.X), Finite(availableSize.Y));
        }

        protected override Vector2 ArrangeOverride(Vector2 finalSize)
        {
            float stripWidth = StripWidth(finalSize.X);
            _strip.Arrange(new RectangleF(0, 0, stripWidth, HEADER));
            float collapseX = _single ? Math.Max(0, finalSize.X - DockTab.CLOSE_SPACE - COLLAPSE_WIDTH) : stripWidth;
            _collapse.Arrange(new RectangleF(collapseX, 0, COLLAPSE_WIDTH, HEADER));
            if (!Dock.IsCollapsed)
                _content.Arrange(new RectangleF(0, HEADER, finalSize.X, Math.Max(0, finalSize.Y - HEADER)));
            return finalSize;
        }

        static float Finite(float value)
        {
            return float.IsInfinity(value) || float.IsNaN(value) ? 0 : value;
        }
    }

    /// <summary>
    /// The tabs across a tool dock's band, each its own width, shrunk evenly when they do not fit; one tab alone takes
    /// the whole band, as a window's title.
    /// </summary>
    public sealed class DockTabStrip : Panel
    {
        internal DockTabStrip()
        {
            Classes.Add("dock-tab-strip");
        }

        protected override Vector2 MeasureOverride(Vector2 availableSize)
        {
            foreach (VisualElement tab in LogicalChildren)
                tab.Measure(new Vector2(float.PositiveInfinity, availableSize.Y));
            return new Vector2(float.IsInfinity(availableSize.X) ? 0 : availableSize.X, ToolDockControl.HEADER);
        }

        protected override Vector2 ArrangeOverride(Vector2 finalSize)
        {
            var tabs = new List<VisualElement>();
            foreach (VisualElement tab in LogicalChildren)
                if (tab.IsVisible)
                    tabs.Add(tab);
            if (tabs.Count == 1)
            {
                tabs[0].Arrange(new RectangleF(0, 0, finalSize.X, finalSize.Y));
                return finalSize;
            }
            float wanted = 0;
            foreach (VisualElement tab in tabs)
                wanted += tab.DesiredSize.X;
            float scale = wanted > finalSize.X && wanted > 0 ? finalSize.X / wanted : 1;
            float x = 0;
            foreach (VisualElement tab in tabs)
            {
                float width = tab.DesiredSize.X * scale;
                tab.Arrange(new RectangleF(x, 0, width, finalSize.Y));
                x += width;
            }
            return finalSize;
        }
    }

    /// <summary>
    /// A tool's tab: its title and, if it can close, a close button. A click shows the tool; dragging it past a few
    /// units drags the tool (<see cref="DockControl.BeginDrag"/>).
    /// </summary>
    public sealed class DockTab : Panel
    {
        // How far the pointer moves with the button down before a press becomes a drag.
        const float DRAG_THRESHOLD = 6;
        const float PADDING = 10;
        const float CLOSE_WIDTH = 22;
        const float CLOSE_HEIGHT = 20;
        internal const float CLOSE_SPACE = CLOSE_WIDTH + 4;

        readonly DockControl _host;
        readonly TextBlock _title = new TextBlock();
        readonly Button _close;
        Vector2 _pressedAt;
        bool _pressed;
        bool _dragging;

        internal DockTab(DockControl host, Tool tool)
        {
            _host = host;
            Tool = tool;
            Classes.Add("dock-tab");
            _title.Classes.Add("dock-tab-title");
            _title.TextTrimming = TextTrimming.CharacterEllipsis;
            _title.Text = tool.Title;
            _title.IsHitTestVisible = false;
            AddChild(_title);
            _close = new Button { Command = new DelegateCommand(_ => _host.Factory.CloseDockable(Tool)) };
            _close.Classes.Add("close-button");
            _close.Classes.Add("dock-tab-close");
            _close.IsVisible = tool.CanClose;
            AddChild(_close);
            tool.PropertyChanged += OnToolChanged;
        }

        public Tool Tool { get; }

        // Room kept between the title and the close button, where the dock puts its fold button.
        internal float Reserve
        {
            get { return _reserve; }
            set
            {
                if (_reserve == value)
                    return;
                _reserve = value;
                InvalidateMeasure();
            }
        }

        float _reserve;

        internal bool IsActive
        {
            set { Classes.Set("active", value); }
        }

        internal void Detach()
        {
            Tool.PropertyChanged -= OnToolChanged;
        }

        void OnToolChanged(ObservableObject sender, string property)
        {
            if (property == nameof(Model.Tool.Title))
            {
                _title.Text = Tool.Title;
                InvalidateMeasure();
            }
            else if (property == nameof(Model.Tool.CanClose))
            {
                _close.IsVisible = Tool.CanClose;
                InvalidateMeasure();
            }
        }

        protected override Vector2 MeasureOverride(Vector2 availableSize)
        {
            Vector2 title = _title.Measure(new Vector2(float.PositiveInfinity, availableSize.Y));
            _close.Measure(new Vector2(CLOSE_WIDTH, CLOSE_HEIGHT));
            float close = (_close.IsVisible ? CLOSE_SPACE : 0) + _reserve;
            return new Vector2(PADDING + title.X + PADDING + close, ToolDockControl.HEADER);
        }

        protected override Vector2 ArrangeOverride(Vector2 finalSize)
        {
            float close = (_close.IsVisible ? CLOSE_SPACE : 0) + _reserve;
            float titleWidth = Math.Max(0, finalSize.X - 2 * PADDING - close);
            float titleHeight = Math.Min(finalSize.Y, _title.DesiredSize.Y);
            _title.Arrange(new RectangleF(PADDING, (finalSize.Y - titleHeight) / 2, titleWidth, titleHeight));
            _close.Arrange(new RectangleF(finalSize.X - CLOSE_WIDTH - 4, (finalSize.Y - CLOSE_HEIGHT) / 2,
                CLOSE_WIDTH, CLOSE_HEIGHT));
            return finalSize;
        }

        // Acrux hit-tests only interactive controls, not a Panel for its background: the whole rectangle is the grip.
        protected override bool HitTestSelf(Vector2 point)
        {
            return true;
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (e.Handled || !e.Properties.IsLeftButtonPressed)
                return;
            _pressed = true;
            _dragging = false;
            _pressedAt = e.GetPosition(null);
            _host.BringToFront(Tool);
            _host.Factory.ActivateDockable(Tool);
            e.Handled = true;
        }

        // The tab keeps the pointer from the press to the release (and stays in the tree, as the host changes the
        // layout only at the drop), so it hands the drag's moves to the host.
        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (!_pressed)
                return;
            Vector2 point = e.GetPosition(null);
            if (_dragging)
                _host.DragMove(point);
            else if (Vector2.Distance(point, _pressedAt) >= DRAG_THRESHOLD)
                _dragging = _host.BeginDrag(Tool, point, _pressedAt - Bounds.Position);
            e.Handled = true;
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            bool dragging = _dragging;
            _pressed = false;
            _dragging = false;
            if (dragging)
            {
                _host.DragEnd();
                e.Handled = true;
            }
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);
            if (_dragging)
                _host.DragCancel();
            _pressed = false;
            _dragging = false;
        }
    }
}
