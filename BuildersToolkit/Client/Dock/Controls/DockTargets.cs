using System.Collections.Generic;
using Acrux.Controls;
using Acrux.Core;
using Acrux.Layout;
using BuildersToolkit.Client.Dock.Model;
using VRageMath;

namespace BuildersToolkit.Client.Dock.Controls
{
    /// <summary>
    /// The drag's overlay, over the whole host: a cross of five targets on the tool dock under the cursor (into it,
    /// and beside it on each side), one target at each edge of the docked layout, and the rectangle a drop on the
    /// target under the cursor would fill, or off any target, the ghost of the window the tool would float in. A target
    /// shows only where the factory allows that drop. Styled by class: dock-indicator (with dock-indicator-fill, -left,
    /// -right, -top, -bottom; .hover under the cursor), dock-preview and dock-ghost. Lets the pointer through.
    /// </summary>
    public sealed class DockTargets : Panel
    {
        const float SIZE = 40;
        const float GAP = 4;
        const float EDGE_INSET = 12;

        static readonly DockOperation[] Operations =
        {
            DockOperation.Fill, DockOperation.Left, DockOperation.Right, DockOperation.Top, DockOperation.Bottom
        };

        readonly Indicator[] _dockIndicators = new Indicator[5];
        readonly Indicator[] _edgeIndicators = new Indicator[4];
        readonly Border _preview = new Border();
        readonly Border _ghost = new Border();
        readonly Dictionary<VisualElement, RectangleF> _rects = new Dictionary<VisualElement, RectangleF>();

        internal DockTargets()
        {
            IsHitTestVisible = false;
            _preview.Classes.Add("dock-preview");
            _preview.IsVisible = false;
            AddChild(_preview);
            _ghost.Classes.Add("dock-ghost");
            _ghost.IsVisible = false;
            AddChild(_ghost);
            for (int i = 0; i < 5; i++)
                _dockIndicators[i] = new Indicator(this, Operations[i]);
            for (int i = 0; i < 4; i++)
                _edgeIndicators[i] = new Indicator(this, Operations[i + 1]);
        }

        /// <summary>Shows (or hides) the outline of the window a dragged tool floats in if dropped now.</summary>
        internal void ShowGhost(bool visible, RectangleF rect)
        {
            _ghost.IsVisible = visible;
            if (visible)
                Place(_ghost, rect);
        }

        internal void Hide()
        {
            _ghost.IsVisible = false;
            _preview.IsVisible = false;
            foreach (Indicator indicator in _dockIndicators)
                indicator.Element.IsVisible = false;
            foreach (Indicator indicator in _edgeIndicators)
                indicator.Element.IsVisible = false;
        }

        /// <summary>
        /// Places the targets for the cursor at <paramref name="point"/> over <paramref name="over"/> (a tool dock or
        /// the viewport, at <paramref name="overBounds"/>; null: none), and tells which one it is on. Returns false
        /// when it is on none, or none that allows the drop.
        /// </summary>
        /// <param name="onEdge">The target is at the docked layout's edge, not on the dock.</param>
        internal bool Update(DockFactory factory, Tool tool, Dockable over, RectangleF overBounds, RectangleF docked,
            Vector2 point, out DockOperation operation, out bool onEdge)
        {
            operation = DockOperation.Fill;
            onEdge = false;
            RectangleF? preview = null;

            Vector2 center = overBounds.Center;
            for (int i = 0; i < 5; i++)
            {
                Indicator indicator = _dockIndicators[i];
                bool allowed = over != null && factory.CanDock(tool, over, indicator.Operation);
                if (allowed)
                    Place(indicator.Element, CrossRect(center, indicator.Operation));
                if (indicator.Set(allowed, point))
                {
                    operation = indicator.Operation;
                    preview = PreviewRect(overBounds, operation);
                }
            }

            bool hasDocked = docked.Width > 0 && docked.Height > 0;
            for (int i = 0; i < 4; i++)
            {
                Indicator indicator = _edgeIndicators[i];
                bool allowed = hasDocked && factory.CanDock(tool, factory.Root, indicator.Operation);
                if (allowed)
                    Place(indicator.Element, EdgeRect(docked, indicator.Operation));
                if (indicator.Set(allowed, point) && preview == null)
                {
                    operation = indicator.Operation;
                    onEdge = true;
                    preview = PreviewRect(docked, operation);
                }
            }

            _preview.IsVisible = preview.HasValue;
            if (preview.HasValue)
                Place(_preview, preview.Value);
            return preview.HasValue;
        }

        void Place(VisualElement element, RectangleF rect)
        {
            _rects[element] = rect;
            InvalidateArrange();
        }

        protected override Vector2 MeasureOverride(Vector2 availableSize)
        {
            foreach (KeyValuePair<VisualElement, RectangleF> rect in _rects)
                rect.Key.Measure(rect.Value.Size);
            return Vector2.Zero;
        }

        protected override Vector2 ArrangeOverride(Vector2 finalSize)
        {
            foreach (KeyValuePair<VisualElement, RectangleF> rect in _rects)
                rect.Key.Arrange(new RectangleF(rect.Value.X - Bounds.X, rect.Value.Y - Bounds.Y, rect.Value.Width,
                    rect.Value.Height));
            return finalSize;
        }

        static RectangleF CrossRect(Vector2 center, DockOperation operation)
        {
            Vector2 offset = Vector2.Zero;
            float step = SIZE + GAP;
            switch (operation)
            {
                case DockOperation.Left: offset.X = -step; break;
                case DockOperation.Right: offset.X = step; break;
                case DockOperation.Top: offset.Y = -step; break;
                case DockOperation.Bottom: offset.Y = step; break;
            }
            return new RectangleF(center.X + offset.X - SIZE / 2, center.Y + offset.Y - SIZE / 2, SIZE, SIZE);
        }

        static RectangleF EdgeRect(RectangleF area, DockOperation operation)
        {
            Vector2 center = area.Center;
            switch (operation)
            {
                case DockOperation.Left:
                    return new RectangleF(area.X + EDGE_INSET, center.Y - SIZE / 2, SIZE, SIZE);
                case DockOperation.Right:
                    return new RectangleF(area.X + area.Width - EDGE_INSET - SIZE, center.Y - SIZE / 2, SIZE, SIZE);
                case DockOperation.Top:
                    return new RectangleF(center.X - SIZE / 2, area.Y + EDGE_INSET, SIZE, SIZE);
                default:
                    return new RectangleF(center.X - SIZE / 2, area.Y + area.Height - EDGE_INSET - SIZE, SIZE, SIZE);
            }
        }

        // A split always gives the new dock half of what it splits (DockFactory.SplitDockable).
        static RectangleF PreviewRect(RectangleF area, DockOperation operation)
        {
            float halfWidth = area.Width / 2;
            float halfHeight = area.Height / 2;
            switch (operation)
            {
                case DockOperation.Left: return new RectangleF(area.X, area.Y, halfWidth, area.Height);
                case DockOperation.Right: return new RectangleF(area.X + halfWidth, area.Y, halfWidth, area.Height);
                case DockOperation.Top: return new RectangleF(area.X, area.Y, area.Width, halfHeight);
                case DockOperation.Bottom: return new RectangleF(area.X, area.Y + halfHeight, area.Width, halfHeight);
                default: return area;
            }
        }

        sealed class Indicator
        {
            readonly DockTargets _owner;

            public Indicator(DockTargets owner, DockOperation operation)
            {
                _owner = owner;
                Operation = operation;
                Element = new Border { IsVisible = false };
                Element.Classes.Add("dock-indicator");
                Element.Classes.Add("dock-indicator-" + operation.ToString().ToLowerInvariant());
                owner.AddChild(Element);
            }

            public DockOperation Operation { get; }
            public Border Element { get; }

            // Shows or hides it; returns whether it is shown under the point.
            public bool Set(bool visible, Vector2 point)
            {
                Element.IsVisible = visible;
                RectangleF rect;
                bool hover = visible && _owner._rects.TryGetValue(Element, out rect) && rect.Contains(point);
                Element.Classes.Set("hover", hover);
                return hover;
            }
        }
    }
}
