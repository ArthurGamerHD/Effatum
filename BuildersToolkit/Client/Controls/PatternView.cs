using Acrux.Controls;
using Acrux.Core.Invalidation;
using Acrux.Core.PropertySystem;
using Acrux.Extensions.SpaceEngineers;
using Acrux.Rendering;
using Acrux.Styling;
using BuildersToolkit.Common.Editing;
using VRageMath;

namespace BuildersToolkit.Client.Controls
{
    /// <summary>Shows a <see cref="PatternImage"/> as a texture, painted once for each new image.</summary>
    public sealed class PatternView : UserControl
    {
        public static readonly StyledProperty<PatternImage> ImageProperty =
            StyledProperty.Register<PatternView, PatternImage>(nameof(Image), null, UiInvalidation.Render);

        // The border multiplies its texture by its background: without one it draws nothing.
        readonly Border _texture = new Border { Background = new SolidColorBrush(Color.White) };

        public PatternView()
        {
            Content = _texture;
        }

        public PatternImage Image
        {
            get { return GetValue(ImageProperty); }
            set { SetValue(ImageProperty, value); }
        }

        protected override void OnPropertyChanged(IStyledProperty property)
        {
            base.OnPropertyChanged(property);
            if (property != ImageProperty)
                return;
            // The border paints its texture again only when it is given another painter.
            PatternImage image = Image;
            if (image == null)
                SpaceEngineersBorder.SetCustomTexturePainter(_texture, null);
            else
                SpaceEngineersBorder.SetCustomTexturePainter(_texture, canvas => Paint(canvas, image));
        }

        static void Paint(PixelCanvas canvas, PatternImage image)
        {
            canvas.Clear(Color.Transparent);
            int width = canvas.Width, height = canvas.Height;
            for (int y = 0; y < image.Height; y++)
            {
                int top = y * height / image.Height, bottom = (y + 1) * height / image.Height;
                for (int x = 0; x < image.Width; x++)
                {
                    int left = x * width / image.Width, right = (x + 1) * width / image.Width;
                    canvas.FillRectangle(left, top, right - left, bottom - top, image[x, y]);
                }
            }
        }
    }
}
