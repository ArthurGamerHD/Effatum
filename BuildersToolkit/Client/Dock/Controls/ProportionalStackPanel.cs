using System;
using System.Collections.Generic;
using Acrux.Controls;
using Acrux.Core;
using Acrux.Core.Input;
using Acrux.Layout;
using BuildersToolkit.Client.Dock.Model;
using VRageMath;

namespace BuildersToolkit.Client.Dock.Controls
{
    /// <summary>
    /// A <see cref="ProportionalDock"/>'s docks side by side or stacked, each its proportion of the length less the
    /// splitters between them. Its children alternate: dock, splitter, dock... Styled by class: dock-proportional,
    /// dock-splitter.
    /// </summary>
    public sealed class ProportionalStackPanel : Panel
    {
        public const float SPLITTER = 6;
        // The least a dock is squeezed to by a splitter: its title band and a little of its body.
        const float MIN_LENGTH = 48;

        readonly DockControl _host;
        readonly List<VisualElement> _items = new List<VisualElement>();
        readonly List<DockSplitter> _splitters = new List<DockSplitter>();

        internal ProportionalStackPanel(DockControl host, ProportionalDock dock)
        {
            _host = host;
            Dock = dock;
            Classes.Add("dock-proportional");
        }

        public ProportionalDock Dock { get; }

        bool Horizontal => Dock.Orientation == DockOrientation.Horizontal;

        internal IReadOnlyList<DockSplitter> Splitters => _splitters;

        /// <summary>Holds <paramref name="items"/>, the elements of the dock's children in their order.</summary>
        internal void SetItems(IList<VisualElement> items)
        {
            ClearChildren();
            _items.Clear();
            _items.AddRange(items);
            while (_splitters.Count < Math.Max(0, items.Count - 1))
                _splitters.Add(new DockSplitter(this));
            while (_splitters.Count > Math.Max(0, items.Count - 1))
                _splitters.RemoveAt(_splitters.Count - 1);
            for (int i = 0; i < items.Count; i++)
            {
                if (i > 0)
                {
                    DockSplitter splitter = _splitters[i - 1];
                    splitter.SetOrientation(Dock.Orientation);
                    AddChild(splitter);
                }
                AddChild(items[i]);
            }
            InvalidateMeasure();
        }

        // A folded tool dock is its title band long, across a stack; side by side it keeps its width but is only its
        // band tall. The other shown docks share what is left by their proportions.
        protected override Vector2 MeasureOverride(Vector2 availableSize)
        {
            List<int> visible = PanelVisible();
            float length = Length(availableSize, visible.Count);
            float cross = Horizontal ? availableSize.Y : availableSize.X;
            foreach (int i in visible)
            {
                float itemLength = ItemLength(i, visible, length);
                float itemCross = Horizontal && Folded(i) ? Math.Min(cross, ToolDockControl.HEADER) : cross;
                _items[i].Measure(Horizontal ? new Vector2(itemLength, itemCross) : new Vector2(itemCross, itemLength));
            }
            foreach (DockSplitter splitter in _splitters)
                splitter.Measure(Horizontal ? new Vector2(SPLITTER, cross) : new Vector2(cross, SPLITTER));
            return new Vector2(Finite(availableSize.X), Finite(availableSize.Y));
        }

        // Only the docks with something to draw take room: a hidden dock's share goes to the others, and the
        // splitters go between the shown ones.
        protected override Vector2 ArrangeOverride(Vector2 finalSize)
        {
            List<int> visible = PanelVisible();
            float length = Length(finalSize, visible.Count);
            float cross = Horizontal ? finalSize.Y : finalSize.X;
            int lastFlexible = -1;
            foreach (int i in visible)
                if (!Folded(i) || Horizontal)
                    lastFlexible = i;
            float offset = 0;
            float used = 0;
            for (int k = 0; k < visible.Count; k++)
            {
                int i = visible[k];
                float itemLength = ItemLength(i, visible, length);
                // The last flexible dock takes what rounding left, so the docks always meet the far edge.
                if (i == lastFlexible)
                    itemLength = Math.Max(0, length - used - FixedAfter(k, visible));
                float itemCross = Horizontal && Folded(i) ? Math.Min(cross, ToolDockControl.HEADER) : cross;
                _items[i].Arrange(Horizontal
                    ? new RectangleF(offset, 0, itemLength, itemCross)
                    : new RectangleF(0, offset, itemCross, itemLength));
                offset += itemLength;
                used += itemLength;
                if (k < visible.Count - 1)
                {
                    DockSplitter splitter = _splitters[k];
                    splitter.SetPair(i, visible[k + 1]);
                    splitter.IsVisible = true;
                    splitter.Arrange(Horizontal
                        ? new RectangleF(offset, 0, SPLITTER, cross)
                        : new RectangleF(0, offset, cross, SPLITTER));
                    offset += SPLITTER;
                }
            }
            for (int k = Math.Max(0, visible.Count - 1); k < _splitters.Count; k++)
                _splitters[k].IsVisible = false;
            return finalSize;
        }

        // Moves the split between two shown docks by delta units; returns how far it moved, as far as the two docks'
        // least lengths allow. A folded dock does not resize.
        internal float Resize(int first, int second, float delta)
        {
            if (Folded(first) || Folded(second))
                return 0;
            List<int> visible = PanelVisible();
            float length = Length(Bounds.Size, visible.Count) - FixedLength(visible);
            float share = FlexibleShare(visible);
            if (length <= 0 || share <= 0 || second >= Dock.VisibleDockables.Count)
                return 0;
            Dockable a = Dock.VisibleDockables[first];
            Dockable b = Dock.VisibleDockables[second];
            float firstLength = a.Proportion / share * length;
            float secondLength = b.Proportion / share * length;
            float min = Math.Min(MIN_LENGTH, Math.Min(firstLength, secondLength));
            float applied = Math.Max(min - firstLength, Math.Min(delta, secondLength - min));
            if (applied == 0)
                return 0;
            a.Proportion = (firstLength + applied) / length * share;
            b.Proportion = (secondLength - applied) / length * share;
            InvalidateMeasure();
            return applied;
        }

        // Folded across the stack: only a stack's folded docks are fixed in length.
        bool Folded(int index)
        {
            var dock = _items[index] as ToolDockControl;
            return dock != null && dock.IsCollapsed;
        }

        bool Fixed(int index)
        {
            return !Horizontal && Folded(index);
        }

        float ItemLength(int index, List<int> visible, float length)
        {
            if (Fixed(index))
                return ToolDockControl.HEADER;
            float share = FlexibleShare(visible);
            return Math.Max(0, length - FixedLength(visible)) * Proportion(index) / share;
        }

        float FixedLength(List<int> visible)
        {
            float total = 0;
            foreach (int i in visible)
                if (Fixed(i))
                    total += ToolDockControl.HEADER;
            return total;
        }

        float FixedAfter(int k, List<int> visible)
        {
            float total = 0;
            for (int j = k + 1; j < visible.Count; j++)
                if (Fixed(visible[j]))
                    total += ToolDockControl.HEADER;
            return total;
        }

        float FlexibleShare(List<int> visible)
        {
            float share = 0;
            foreach (int i in visible)
                if (!Fixed(i))
                    share += Proportion(i);
            return share > 0 ? share : 1;
        }

        internal void ResizeCompleted()
        {
            _host.Factory.NotifyLayoutChanged();
        }

        List<int> PanelVisible()
        {
            var visible = new List<int>();
            for (int i = 0; i < _items.Count; i++)
                if (_items[i].IsVisible)
                    visible.Add(i);
            return visible;
        }

        float Proportion(int index)
        {
            if (index >= Dock.VisibleDockables.Count)
                return 0;
            float proportion = Dock.VisibleDockables[index].Proportion;
            return float.IsNaN(proportion) ? 1f / _items.Count : proportion;
        }

        float Length(Vector2 size, int visibleCount)
        {
            float length = Finite(Horizontal ? size.X : size.Y);
            return Math.Max(0, length - SPLITTER * Math.Max(0, visibleCount - 1));
        }

        static float Finite(float value)
        {
            return float.IsInfinity(value) || float.IsNaN(value) ? 0 : value;
        }
    }

    /// <summary>The gap between two docks: dragged, it moves the split between them.</summary>
    public sealed class DockSplitter : Panel
    {
        readonly ProportionalStackPanel _owner;
        int _first;
        int _second;
        DockOrientation _orientation;
        Vector2 _last;
        bool _dragging;

        internal DockSplitter(ProportionalStackPanel owner)
        {
            _owner = owner;
            Classes.Add("dock-splitter");
            var bar = new Border { IsHitTestVisible = false };
            bar.Classes.Add("dock-splitter-bar");
            AddChild(bar);
        }

        // The indices of the docks it lies between, among the dock's children.
        internal void SetPair(int first, int second)
        {
            _first = first;
            _second = second;
        }

        internal void SetOrientation(DockOrientation orientation)
        {
            _orientation = orientation;
            Cursor = orientation == DockOrientation.Horizontal ? PointerCursor.SizeWestEast : PointerCursor.SizeNorthSouth;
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
            _dragging = true;
            _last = e.GetPosition(null);
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (!_dragging)
                return;
            Vector2 point = e.GetPosition(null);
            bool horizontal = _orientation == DockOrientation.Horizontal;
            float applied = _owner.Resize(_first, _second, horizontal ? point.X - _last.X : point.Y - _last.Y);
            if (horizontal)
                _last.X += applied;
            else
                _last.Y += applied;
            e.Handled = true;
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            if (!_dragging)
                return;
            _dragging = false;
            _owner.ResizeCompleted();
            e.Handled = true;
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);
            if (!_dragging)
                return;
            _dragging = false;
            _owner.ResizeCompleted();
        }
    }
}
