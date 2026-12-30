using System;
using System.Collections.Generic;
using Acrux.Controls;
using Acrux.Core.Input;
using Acrux.Core.Invalidation;
using Acrux.Core.PropertySystem;
using Acrux.Layout;
using Acrux.Rendering;
using BuildersToolkit.Common.Editing;
using VRageMath;

namespace BuildersToolkit.Client.Controls
{
    /// <summary>
    /// A slider with a head for each colour of a gradient, its track the gradient itself. A head is selected by a press
    /// and moved by a drag, and removed by a right click; a press on the bare track adds one. Bind
    /// <see cref="Ramp"/> and <see cref="SelectedIndex"/> both ways. Styled in Data/Gui/Styles/Controls/GradientSlider.xaml, the heads as
    /// Border.gradient-head, with .selected.
    /// </summary>
    public sealed class GradientSlider : Panel
    {
        const float STRIP_WIDTH = 3f;
        const int MAX_STRIPS = 160;

        public static readonly StyledProperty<ColorRamp> RampProperty =
            StyledProperty.Register<GradientSlider, ColorRamp>(nameof(Ramp), null,
                UiInvalidation.Render | UiInvalidation.Arrange);

        public static readonly StyledProperty<int> SelectedIndexProperty =
            StyledProperty.Register<GradientSlider, int>(nameof(SelectedIndex), 0,
                UiInvalidation.Render | UiInvalidation.Arrange);

        public static readonly StyledProperty<GradientMethod> MethodProperty =
            StyledProperty.Register<GradientSlider, GradientMethod>(nameof(Method), GradientMethod.Linear,
                UiInvalidation.Render);

        public static readonly StyledProperty<int> StepsProperty =
            StyledProperty.Register<GradientSlider, int>(nameof(Steps), 0, UiInvalidation.Render);

        public static readonly StyledProperty<float> HeadWidthProperty =
            StyledProperty.Register<GradientSlider, float>(nameof(HeadWidth), 12f, UiInvalidation.Arrange);

        public static readonly StyledProperty<float> TrackHeightProperty =
            StyledProperty.Register<GradientSlider, float>(nameof(TrackHeight), 16f, UiInvalidation.Render);

        readonly List<Border> _heads = new List<Border>();
        bool _dragging;
        float _grip;

        public ColorRamp Ramp
        {
            get { return GetValue(RampProperty); }
            set { SetValue(RampProperty, value); }
        }

        /// <summary>The head being edited.</summary>
        public int SelectedIndex
        {
            get { return GetValue(SelectedIndexProperty); }
            set { SetValue(SelectedIndexProperty, value); }
        }

        /// <summary>How the track shows the colours blending.</summary>
        public GradientMethod Method
        {
            get { return GetValue(MethodProperty); }
            set { SetValue(MethodProperty, value); }
        }

        public int Steps
        {
            get { return GetValue(StepsProperty); }
            set { SetValue(StepsProperty, value); }
        }

        public float HeadWidth
        {
            get { return GetValue(HeadWidthProperty); }
            set { SetValue(HeadWidthProperty, value); }
        }

        public float TrackHeight
        {
            get { return GetValue(TrackHeightProperty); }
            set { SetValue(TrackHeightProperty, value); }
        }

        protected override void OnPropertyChanged(IStyledProperty property)
        {
            base.OnPropertyChanged(property);
            if (property == RampProperty || property == SelectedIndexProperty)
                UpdateHeads();
        }

        // The selected head is the last child, so it is drawn over the others.
        void UpdateHeads()
        {
            int count = Ramp == null ? 0 : Ramp.Count;
            while (_heads.Count < count)
            {
                var head = new Border { IsHitTestVisible = false };
                head.Classes.Add("gradient-head");
                _heads.Add(AddChild(head));
            }
            while (_heads.Count > count)
            {
                RemoveChild(_heads[_heads.Count - 1]);
                _heads.RemoveAt(_heads.Count - 1);
            }
            for (int i = 0; i < count; i++)
            {
                _heads[i].Background = Ramp[StopOf(i)].Color;
                _heads[i].Classes.Set("selected", StopOf(i) == SelectedIndex);
            }
            InvalidateMeasure();
        }

        int StopOf(int head)
        {
            int selected = SelectedIndex;
            if (selected < 0 || selected >= _heads.Count)
                return head;
            return head == _heads.Count - 1 ? selected : head < selected ? head : head + 1;
        }

        protected override Vector2 MeasureOverride(Vector2 availableSize)
        {
            foreach (Border head in _heads)
                head.Measure(new Vector2(HeadWidth, availableSize.Y));
            return new Vector2(float.IsInfinity(availableSize.X) ? 0f : availableSize.X, 0f);
        }

        protected override Vector2 ArrangeOverride(Vector2 finalSize)
        {
            float width = HeadWidth;
            if (Ramp != null)
                for (int i = 0; i < _heads.Count; i++)
                    _heads[i].Arrange(new RectangleF(Ramp[StopOf(i)].Position * Travel(finalSize.X), 0f, width,
                        finalSize.Y));
            return finalSize;
        }

        // How far a head's left edge can go: at both ends the head stays inside the control.
        float Travel(float width)
        {
            return Math.Max(1f, width - HeadWidth);
        }

        protected override void DrawSelf(RenderContext context)
        {
            base.DrawSelf(context);
            ColorRamp ramp = Ramp;
            if (ramp == null)
                return;
            RectangleF bounds = Bounds;
            float width = Travel(bounds.Width), height = Math.Min(TrackHeight, bounds.Height);
            float left = bounds.X + HeadWidth * 0.5f, top = bounds.Y + (bounds.Height - height) * 0.5f;
            int strips = (int)MathHelper.Clamp(width / STRIP_WIDTH, 1f, MAX_STRIPS);
            GradientMethod method = Method;
            int steps = Steps, from = 0;
            Color color = ramp.At(0.5f / strips, method, steps);
            for (int i = 1; i <= strips; i++)
            {
                Color next = i < strips ? ramp.At((i + 0.5f) / strips, method, steps) : color;
                if (i < strips && next == color)
                    continue;
                // Each reaches a pixel into the next, so no seam shows between them.
                float end = width * i / strips + (i < strips ? 1f : 0f);
                float start = width * from / strips;
                context.FillRectangle(new RectangleF(left + start, top, end - start, height), color);
                from = i;
                color = next;
            }
        }

        // Acrux hit-tests only interactive controls, not a Panel for its background.
        protected override bool HitTestSelf(Vector2 point)
        {
            return true;
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (e.Handled || _dragging || Ramp == null)
                return;
            float x = e.GetPosition(this).X - HeadWidth * 0.5f;
            int index = HeadAt(x);
            if (e.Properties.IsRightButtonPressed)
            {
                if (index >= 0)
                    Remove(index);
                e.Handled = true;
                return;
            }
            if (!e.Properties.IsLeftButtonPressed)
                return;
            if (index < 0)
            {
                if (Ramp.Count >= ColorRamp.MAX_STOPS)
                    return;
                Ramp = Ramp.Add(x / Travel(Bounds.Width), Method, out index);
            }
            SelectedIndex = index;
            _grip = x - Ramp[index].Position * Travel(Bounds.Width);
            _dragging = true;
            e.Handled = true;
        }

        void Remove(int index)
        {
            if (Ramp.Count <= ColorRamp.MIN_STOPS)
                return;
            int selected = SelectedIndex;
            Ramp = Ramp.Remove(index);
            if (index <= selected)
                SelectedIndex = Math.Max(0, selected - 1);
        }

        // The nearest head under the pointer, the selected one first where they overlap.
        int HeadAt(float x)
        {
            int best = -1;
            float nearest = HeadWidth * 0.5f + 1f;
            for (int i = 0; i < Ramp.Count; i++)
            {
                float distance = Math.Abs(Ramp[i].Position * Travel(Bounds.Width) - x);
                if (distance > HeadWidth * 0.5f + 1f)
                    continue;
                if (i == SelectedIndex)
                    return i;
                if (distance > nearest)
                    continue;
                nearest = distance;
                best = i;
            }
            return best;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (!_dragging)
                return;
            e.Handled = true;
            int index = SelectedIndex;
            if (Ramp == null || index < 0 || index >= Ramp.Count)
                return;
            float x = e.GetPosition(this).X - HeadWidth * 0.5f - _grip;
            float position = MathHelper.Clamp(x / Travel(Bounds.Width), 0f, 1f);
            if (position == Ramp[index].Position)
                return;
            int moved;
            Ramp = Ramp.Move(index, position, out moved);
            SelectedIndex = moved;
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            if (!_dragging)
                return;
            _dragging = false;
            e.Handled = true;
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);
            _dragging = false;
        }
    }
}
