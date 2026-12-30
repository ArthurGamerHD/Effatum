using System;
using Acrux.Controls;
using Acrux.Core.Input;
using Acrux.Core.Invalidation;
using Acrux.Core.PropertySystem;
using Acrux.Extensions.SpaceEngineers;
using Acrux.Layout;
using Acrux.Rendering;
using Acrux.Styling;
using BuildersToolkit.Common.Editing;
using VRageMath;

namespace BuildersToolkit.Client.Controls
{
    /// <summary>
    /// A ball to turn under a dot: the direction is the one it shows there. Its six sides are coloured and named after
    /// the grid's axes, X right, Y up, Z back. Bind <see cref="Azimuth"/> and <see cref="Elevation"/> both ways (see
    /// <see cref="SphereAngles"/>). Styled in Data/Gui/Styles/Controls/DirectionSphere.xaml, the dot as
    /// Border.sphere-knob.
    /// </summary>
    public sealed class DirectionSphere : Panel
    {
        const int SNAP = 3;

        public static readonly StyledProperty<double> AzimuthProperty =
            StyledProperty.Register<DirectionSphere, double>(nameof(Azimuth), 0.0, UiInvalidation.Arrange);

        public static readonly StyledProperty<double> ElevationProperty =
            StyledProperty.Register<DirectionSphere, double>(nameof(Elevation), 0.0, UiInvalidation.Arrange);

        public static readonly StyledProperty<float> KnobSizeProperty =
            StyledProperty.Register<DirectionSphere, float>(nameof(KnobSize), 14f, UiInvalidation.Arrange);

        static readonly Vector3 LightFrom = Vector3.Normalize(new Vector3(-0.5f, 0.7f, 0.8f));
        static readonly Color[] AxisColors = { new Color(208, 58, 58), new Color(52, 158, 60), new Color(56, 104, 224) };
        const float DARKEST = 0.45f;

        // The names' strokes on a side of the ball, whose edges are at -1 and 1: from X, Y to Z, W.
        const float STROKE = 0.07f;
        static readonly Vector4 Minus = new Vector4(-0.62f, 0f, -0.3f, 0f);
        static readonly Vector4 Plus = new Vector4(-0.46f, -0.16f, -0.46f, 0.16f);

        static readonly Vector4[][] Letters =
        {
            new[] { new Vector4(-0.06f, -0.4f, 0.46f, 0.4f), new Vector4(-0.06f, 0.4f, 0.46f, -0.4f) },
            new[]
            {
                new Vector4(-0.06f, 0.4f, 0.2f, 0f), new Vector4(0.46f, 0.4f, 0.2f, 0f), new Vector4(0.2f, 0f, 0.2f, -0.4f)
            },
            new[]
            {
                new Vector4(-0.06f, 0.4f, 0.46f, 0.4f), new Vector4(0.46f, 0.4f, -0.06f, -0.4f),
                new Vector4(-0.06f, -0.4f, 0.46f, -0.4f)
            }
        };

        // The border multiplies its texture by its background: without one it draws nothing.
        readonly Border _ball = new Border { Background = new SolidColorBrush(Color.White), IsHitTestVisible = false };
        readonly Border _knob = new Border { IsHitTestVisible = false };
        SphereAngles _painted;
        bool _dragging;
        Vector2 _pressedAt;
        SphereAngles _pressed;

        public DirectionSphere()
        {
            _knob.Classes.Add("sphere-knob");
            Paint(Angles);
            AddChild(_ball);
            AddChild(_knob);
        }

        public double Azimuth
        {
            get { return GetValue(AzimuthProperty); }
            set { SetValue(AzimuthProperty, value); }
        }

        public double Elevation
        {
            get { return GetValue(ElevationProperty); }
            set { SetValue(ElevationProperty, value); }
        }

        public float KnobSize
        {
            get { return GetValue(KnobSizeProperty); }
            set { SetValue(KnobSizeProperty, value); }
        }

        SphereAngles Angles => new SphereAngles(Whole(Azimuth), Whole(Elevation));

        static int Whole(double value)
        {
            return double.IsNaN(value) ? 0 : (int)Math.Round(value);
        }

        protected override void OnPropertyChanged(IStyledProperty property)
        {
            base.OnPropertyChanged(property);
            if ((property == AzimuthProperty || property == ElevationProperty) && !Angles.Equals(_painted))
                Paint(Angles);
        }

        void Paint(SphereAngles angles)
        {
            _painted = angles;
            // The border paints its texture again only when it is given another painter.
            SpaceEngineersBorder.SetCustomTexturePainter(_ball, canvas => PaintBall(canvas, angles));
        }

        protected override Vector2 ArrangeOverride(Vector2 finalSize)
        {
            float radius = Radius(finalSize);
            Vector2 center = finalSize * 0.5f;
            _ball.Arrange(new RectangleF(center - radius, new Vector2(radius * 2f)));
            _knob.Arrange(new RectangleF(center - KnobSize * 0.5f, new Vector2(KnobSize)));
            return finalSize;
        }

        static float Radius(Vector2 size)
        {
            return Math.Max(1f, Math.Min(size.X, size.Y) * 0.5f);
        }

        static void PaintBall(PixelCanvas canvas, SphereAngles angles)
        {
            // Seen from outside, the direction towards the viewer: its right is on the left.
            Vector3 right = -angles.Right, up = angles.Up, near = angles.Forward;
            canvas.Clear(Color.Transparent);
            float radius = Math.Min(canvas.Width, canvas.Height) * 0.5f;
            for (int y = 0; y < canvas.Height; y++)
            for (int x = 0; x < canvas.Width; x++)
            {
                float across = (x + 0.5f - canvas.Width * 0.5f) / radius;
                float rise = -(y + 0.5f - canvas.Height * 0.5f) / radius;
                float squared = across * across + rise * rise;
                float coverage = MathHelper.Clamp((1f - (float)Math.Sqrt(squared)) * radius + 0.5f, 0f, 1f);
                if (coverage <= 0f)
                    continue;
                var normal = new Vector3(across, rise, (float)Math.Sqrt(Math.Max(0f, 1f - squared)));
                float light = MathHelper.Clamp(Vector3.Dot(normal, LightFrom), 0f, 1f);
                Color color = Surface(right * normal.X + up * normal.Y + near * normal.Z, radius);
                canvas.BlendPixel(x, y, Color.Lerp(Color.Black, color, DARKEST + (1f - DARKEST) * light), coverage);
            }
        }

        // The colour of the ball where it faces a direction of the grid.
        static Color Surface(Vector3 direction, float radius)
        {
            Vector3 size = Vector3.Abs(direction);
            int axis = size.X >= size.Y && size.X >= size.Z ? 0 : size.Y >= size.Z ? 1 : 2;
            float depth = axis == 0 ? size.X : axis == 1 ? size.Y : size.Z;
            bool positive = (axis == 0 ? direction.X : axis == 1 ? direction.Y : direction.Z) > 0f;
            Vector2 at;
            if (axis == 0)
                at = new Vector2(positive ? -direction.Z : direction.Z, direction.Y);
            else if (axis == 1)
                // Upright where the azimuth is 0.
                at = new Vector2(-direction.X, positive ? direction.Z : -direction.Z);
            else
                at = new Vector2(positive ? direction.X : -direction.X, direction.Y);
            at /= depth;
            // In pixels, for smooth edges.
            float scale = radius * depth;
            float edge = (1f - Math.Max(Math.Abs(at.X), Math.Abs(at.Y))) * scale;
            Color color = Color.Lerp(Color.Black, AxisColors[axis], MathHelper.Clamp(edge, 0.35f, 1f));
            if (Math.Abs(at.X) > 0.75f || Math.Abs(at.Y) > 0.5f)
                return color;
            float distance = Distance(at, Minus);
            if (positive)
                distance = Math.Min(distance, Distance(at, Plus));
            foreach (Vector4 stroke in Letters[axis])
                distance = Math.Min(distance, Distance(at, stroke));
            return Color.Lerp(color, Color.White, MathHelper.Clamp((STROKE - distance) * scale + 0.5f, 0f, 1f));
        }

        static float Distance(Vector2 point, Vector4 stroke)
        {
            var start = new Vector2(stroke.X, stroke.Y);
            Vector2 along = new Vector2(stroke.Z, stroke.W) - start, from = point - start;
            float share = MathHelper.Clamp(Vector2.Dot(from, along) / along.LengthSquared(), 0f, 1f);
            return (from - along * share).Length();
        }

        // Acrux hit-tests only interactive controls, not a Panel for its background.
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
            _pressedAt = e.GetPosition(this);
            _pressed = Angles;
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (!_dragging)
                return;
            Turn(e.GetPosition(this) - _pressedAt);
            e.Handled = true;
        }

        // The ball's surface follows the pointer.
        void Turn(Vector2 dragged)
        {
            Vector2 degrees = dragged * (MathHelper.ToDegrees(1f) / Radius(Bounds.Size));
            Elevation = Snap(MathHelper.Clamp(_pressed.Elevation + (int)Math.Round(degrees.Y), -90, 90));
            Azimuth = ((Snap(_pressed.Azimuth + (int)Math.Round(degrees.X)) % 360) + 360) % 360;
        }

        static int Snap(int degrees)
        {
            int near = (int)Math.Round(degrees / 45.0) * 45;
            return Math.Abs(degrees - near) <= SNAP ? near : degrees;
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
