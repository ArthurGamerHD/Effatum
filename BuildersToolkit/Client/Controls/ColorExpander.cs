using Acrux.Controls;
using Acrux.Core.Invalidation;
using Acrux.Core.PropertySystem;
using VRageMath;

namespace BuildersToolkit.Client.Controls
{
    /// <summary>
    /// Folds a colour picker, its content, under a header that names the colour and shows it in the box the vanilla
    /// toolbar shows the build colour in. Bind <see cref="Color"/> to what the picker edits. The template is in
    /// Data/Gui/Styles/Controls/ColorExpander.xaml.
    /// </summary>
    public sealed class ColorExpander : Expander
    {
        public static readonly StyledProperty<Color> ColorProperty =
            StyledProperty.Register<ColorExpander, Color>(nameof(Color), Color.White, UiInvalidation.Render);

        /// <summary>The colour in the header's box.</summary>
        public Color Color
        {
            get { return GetValue(ColorProperty); }
            set { SetValue(ColorProperty, value); }
        }
    }
}
