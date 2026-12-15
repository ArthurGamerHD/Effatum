using Acrux.Core;
using Acrux.Core.Invalidation;
using Acrux.Core.PropertySystem;
using Acrux.Styling;

namespace BuildersToolkit.Client.Controls
{
    /// <summary>
    /// A small filled mouse, the icon of a mouse hint: a lookless control, drawn by its template in
    /// Data/Gui/Styles/Controls/MouseIcon.xaml (StyleInclude it where it is used). The parts in use are set with
    /// <see cref="Left"/>, <see cref="Right"/>, <see cref="Middle"/> and <see cref="Scroll"/>, which raise the :left,
    /// :right, :middle and :scroll pseudo-classes; the styles give each part its fill from them.
    /// </summary>
    public sealed class MouseIcon : TemplatedControl
    {
        public static readonly StyledProperty<bool> LeftProperty =
            StyledProperty.Register<MouseIcon, bool>(nameof(Left), false, UiInvalidation.Style);

        public static readonly StyledProperty<bool> RightProperty =
            StyledProperty.Register<MouseIcon, bool>(nameof(Right), false, UiInvalidation.Style);

        public static readonly StyledProperty<bool> MiddleProperty =
            StyledProperty.Register<MouseIcon, bool>(nameof(Middle), false, UiInvalidation.Style);

        public static readonly StyledProperty<bool> ScrollProperty =
            StyledProperty.Register<MouseIcon, bool>(nameof(Scroll), false, UiInvalidation.Style);

        // Each part's fill, set by the styles from the pseudo-classes and bound by the template.
        public static readonly StyledProperty<BackgroundBrush> LeftFillProperty =
            StyledProperty.Register<MouseIcon, BackgroundBrush>(nameof(LeftFill), null, UiInvalidation.Render);

        public static readonly StyledProperty<BackgroundBrush> RightFillProperty =
            StyledProperty.Register<MouseIcon, BackgroundBrush>(nameof(RightFill), null, UiInvalidation.Render);

        public static readonly StyledProperty<BackgroundBrush> WheelFillProperty =
            StyledProperty.Register<MouseIcon, BackgroundBrush>(nameof(WheelFill), null, UiInvalidation.Render);

        public static readonly StyledProperty<BackgroundBrush> BodyFillProperty =
            StyledProperty.Register<MouseIcon, BackgroundBrush>(nameof(BodyFill), null, UiInvalidation.Render);

        public static readonly StyledProperty<BackgroundBrush> ArrowFillProperty =
            StyledProperty.Register<MouseIcon, BackgroundBrush>(nameof(ArrowFill), null, UiInvalidation.Render);

        public bool Left
        {
            get { return GetValue(LeftProperty); }
            set { SetValue(LeftProperty, value); }
        }

        public bool Right
        {
            get { return GetValue(RightProperty); }
            set { SetValue(RightProperty, value); }
        }

        public bool Middle
        {
            get { return GetValue(MiddleProperty); }
            set { SetValue(MiddleProperty, value); }
        }

        /// <summary>The wheel is turned: the wheel and the up and down arrows beside it.</summary>
        public bool Scroll
        {
            get { return GetValue(ScrollProperty); }
            set { SetValue(ScrollProperty, value); }
        }

        public BackgroundBrush LeftFill
        {
            get { return GetValue(LeftFillProperty); }
            set { SetValue(LeftFillProperty, value); }
        }

        public BackgroundBrush RightFill
        {
            get { return GetValue(RightFillProperty); }
            set { SetValue(RightFillProperty, value); }
        }

        public BackgroundBrush WheelFill
        {
            get { return GetValue(WheelFillProperty); }
            set { SetValue(WheelFillProperty, value); }
        }

        public BackgroundBrush BodyFill
        {
            get { return GetValue(BodyFillProperty); }
            set { SetValue(BodyFillProperty, value); }
        }

        public BackgroundBrush ArrowFill
        {
            get { return GetValue(ArrowFillProperty); }
            set { SetValue(ArrowFillProperty, value); }
        }

        protected override void UpdatePseudoClasses()
        {
            base.UpdatePseudoClasses();
            PseudoClasses.Set(":left", Left);
            PseudoClasses.Set(":right", Right);
            PseudoClasses.Set(":middle", Middle);
            PseudoClasses.Set(":scroll", Scroll);
        }
    }
}
