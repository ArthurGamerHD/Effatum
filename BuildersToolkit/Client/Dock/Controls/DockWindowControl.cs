using System;
using Acrux.Controls;
using Acrux.Core;
using Acrux.Core.Input;
using Acrux.Layout;
using BuildersToolkit.Client.Dock.Model;
using VRageMath;

namespace BuildersToolkit.Client.Dock.Controls
{
    /// <summary>A floating <see cref="DockWindow"/>. Styled by class: dock-window, and
    /// Border.dock-window-frame for its outline, active while an edge is hovered or dragged.</summary>
    public sealed class DockWindowControl : Panel
    {
        public const float MIN_WIDTH = 160;
        public const float MIN_HEIGHT = 80;
        const float GRIP = 6;

        readonly DockControl _host;
        readonly DockResizeGrip[] _grips;
        readonly Border _frame = new Border { IsHitTestVisible = false };
        VisualElement _layout;

        internal DockWindowControl(DockControl host, DockWindow window)
        {
            _host = host;
            Window = window;
            Classes.Add("dock-window");
            _grips = new[]
            {
                new DockResizeGrip(this, -1, 0), new DockResizeGrip(this, 1, 0),
                new DockResizeGrip(this, 0, -1), new DockResizeGrip(this, 0, 1),
                new DockResizeGrip(this, -1, -1), new DockResizeGrip(this, 1, -1),
                new DockResizeGrip(this, -1, 1), new DockResizeGrip(this, 1, 1)
            };
            foreach (DockResizeGrip grip in _grips)
                AddChild(grip);
            _frame.Classes.Add("dock-window-frame");
            AddChild(_frame);
            Place();
        }

        public DockWindow Window { get; }

        internal DockControl Host => _host;

        internal void SetLayout(VisualElement layout)
        {
            // The host takes every dock out of its parent before it rebuilds, so the same layout may need adding back.
            if (_layout == layout && (layout == null || layout.Parent == this))
                return;
            if (_layout != null && _layout.Parent == this)
                RemoveChild(_layout);
            _layout = layout;
            if (layout != null)
            {
                DockControl.Detach(layout);
                AddChild(layout);
                MoveChild(layout, 0);
            }
        }

        // A folded window keeps its model's height for when it unfolds.
        internal void Place()
        {
            Canvas.SetLeft(this, Window.X);
            Canvas.SetTop(this, Window.Y);
            Width = Window.Width;
            var dock = Window.Layout as ToolDock;
            Height = dock != null && dock.IsCollapsed ? ToolDockControl.HEADER : Window.Height;
            foreach (DockResizeGrip grip in _grips)
                grip.IsVisible = dock == null || !dock.IsCollapsed || grip.Dy == 0;
        }

        internal void UpdateFrame()
        {
            bool active = false;
            foreach (DockResizeGrip grip in _grips)
                active |= grip.IsPointerOver || grip.IsDragging;
            _frame.Classes.Set("active", active);
        }

        // Returns how far the edges moved, which the least size limits.
        internal Vector2 Resize(int dx, int dy, Vector2 delta)
        {
            Vector2 applied = Vector2.Zero;
            if (dx < 0)
            {
                applied.X = Math.Min(delta.X, Window.Width - MIN_WIDTH);
                Window.X += applied.X;
                Window.Width -= applied.X;
            }
            else if (dx > 0)
            {
                applied.X = Math.Max(delta.X, MIN_WIDTH - Window.Width);
                Window.Width += applied.X;
            }
            if (dy < 0)
            {
                applied.Y = Math.Min(delta.Y, Window.Height - MIN_HEIGHT);
                Window.Y += applied.Y;
                Window.Height -= applied.Y;
            }
            else if (dy > 0)
            {
                applied.Y = Math.Max(delta.Y, MIN_HEIGHT - Window.Height);
                Window.Height += applied.Y;
            }
            Place();
            return applied;
        }

        protected override Vector2 ArrangeOverride(Vector2 finalSize)
        {
            if (_layout != null)
                _layout.Arrange(new RectangleF(0, 0, finalSize.X, finalSize.Y));
            foreach (DockResizeGrip grip in _grips)
            {
                float x = grip.Dx < 0 ? -GRIP / 2 : grip.Dx > 0 ? finalSize.X - GRIP / 2 : GRIP;
                float y = grip.Dy < 0 ? -GRIP / 2 : grip.Dy > 0 ? finalSize.Y - GRIP / 2 : GRIP;
                float width = grip.Dx == 0 ? Math.Max(0, finalSize.X - 2 * GRIP) : GRIP;
                float height = grip.Dy == 0 ? Math.Max(0, finalSize.Y - 2 * GRIP) : GRIP;
                grip.Arrange(new RectangleF(x, y, width, height));
            }
            _frame.Arrange(new RectangleF(0, 0, finalSize.X, finalSize.Y));
            return finalSize;
        }
    }

    public sealed class DockResizeGrip : Panel
    {
        readonly DockWindowControl _window;
        Vector2 _last;
        bool _dragging;

        internal DockResizeGrip(DockWindowControl window, int dx, int dy)
        {
            _window = window;
            Dx = dx;
            Dy = dy;
            Classes.Add("dock-resize-grip");
            Cursor = dx == 0 ? PointerCursor.SizeNorthSouth
                : dy == 0 ? PointerCursor.SizeWestEast
                : dx == dy ? PointerCursor.TopLeftCorner
                : PointerCursor.TopRightCorner;
            PointerEntered += (sender, e) => _window.UpdateFrame();
            PointerExited += (sender, e) => _window.UpdateFrame();
        }

        internal int Dx { get; }
        internal int Dy { get; }
        internal bool IsDragging => _dragging;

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
            _dragging = true;
            _last = e.GetPosition(null);
            _window.Host.BringToFront(_window.Window);
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (!_dragging)
                return;
            Vector2 point = e.GetPosition(null);
            _last += _window.Resize(Dx, Dy, point - _last);
            e.Handled = true;
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            if (!_dragging)
                return;
            _dragging = false;
            _window.UpdateFrame();
            _window.Host.Factory.NotifyLayoutChanged();
            e.Handled = true;
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);
            if (!_dragging)
                return;
            _dragging = false;
            _window.UpdateFrame();
            _window.Host.Factory.NotifyLayoutChanged();
        }
    }
}
