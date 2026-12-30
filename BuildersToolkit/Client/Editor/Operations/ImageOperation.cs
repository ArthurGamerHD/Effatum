using System;
using System.Collections.Generic;
using Adk.Utils;
using BuildersToolkit.Client.Editor.ToolSettings;
using BuildersToolkit.Client.Hud;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Networking;
using Sandbox.ModAPI;
using VRage.Utils;
using VRageMath;

namespace BuildersToolkit.Client.Editor.Operations
{
    [ToolSettings]
    sealed partial class ImageOperation : IEditorOperation
    {
        IReadOnlyList<string> _names;
        string _file;
        ImageMap _image;
        bool _isLoading;

        [Pattern]
        public PatternImage Preview { get; private set; }

        [Choice("Image", ItemsFrom = nameof(_names),
            Tooltip = "The .png and .dds files in Effatum's storage folder")]
        public int Image { get; set; }

        [Button("Refresh List", Tooltip = "Looks in the folder again, and reads the image again")]
        public void RefreshList()
        {
            Find();
            if (_names.Count == 0)
                ShowNoImages();
        }

        [Button("Copy Folder Path", Tooltip = "Paste it in your file manager, and put your images there")]
        public void CopyFolder()
        {
            MyClipboardHelper.SetClipboard(ImageFiles.ShownFolder);
        }

        [Section("Paint")]
        [Choice("Blend Mode", Tooltip = "How the image goes over the colors the blocks have")]
        public BlendMode BlendMode { get; set; }

        [Number("Opacity %", Minimum = 0, Maximum = 100, Increment = 5)]
        public int Opacity { get; set; } = 100;

        [Toggle("Armor only", Tooltip = "Machines and other blocks keep their color")]
        public bool ArmorOnly { get; set; }

        [Section("Placement")]
        [Choice("Projection", Tooltip = "Flat goes straight through, Box puts the image on each side, " +
                                        "Cylinder and Sphere wrap it around")]
        public ImageProjection Projection { get; set; }

        bool HasDirection => Projection != ImageProjection.Box;

        [Direction("Looking", VisibleWhen = nameof(HasDirection),
            Tooltip = "Turn the ball: the image is looked at the way that is under the dot. " +
                      "X is the grid's right, Y its up, Z its back")]
        public SphereAngles Direction { get; set; }

        [Toggle("Align with selection", Tooltip = "Off: the image spans the whole grid, and paints the selection's part")]
        public bool AlignWithSelection { get; set; } = true;

        [Choice("Size", Tooltip = "Fit shows the whole image, Fill leaves nothing bare, Stretch ignores its proportions")]
        public ImageFit Fit { get; set; }

        [Number("Scale %", Minimum = 1, Maximum = 400, Increment = 10)]
        public int Scale { get; set; } = 100;

        [Number("Offset X %", Minimum = -100, Maximum = 100, Increment = 5)]
        public int OffsetX { get; set; }

        [Number("Offset Y %", Minimum = -100, Maximum = 100, Increment = 5)]
        public int OffsetY { get; set; }

        [Number("Rotation", Minimum = 0, Maximum = 360, Increment = 15, Tooltip = "Clockwise, in degrees")]
        public int Rotation { get; set; }

        [Toggle("Mirror")]
        public bool Mirror { get; set; }

        [Toggle("Repeat", Tooltip = "Off: blocks beside the image keep their color")]
        public bool Repeat { get; set; }

        public string Name => "Image";
        public string ApplyText => "Paint Image";
        public IToolSettings Settings => this;

        public void Refresh(OperationContext context)
        {
            if (_names == null)
                Find();
            string file = Image >= 0 && Image < _names.Count ? _names[Image] : null;
            if (!_isLoading && file != _file)
                Load(file);
        }

        void Find()
        {
            string selected = _file;
            try
            {
                _names = ImageFiles.List();
            }
            catch (Exception e)
            {
                LogHelper.Log(MyLogSeverity.Warning, "BuildersToolkit: could not list the images: " + e.Message);
                _names = new List<string>();
            }
            Image = 0;
            for (int i = 0; i < _names.Count; i++)
                if (_names[i] == selected)
                    Image = i;
            _file = null;
        }

        void Load(string file)
        {
            _file = file;
            _image = null;
            Preview = null;
            if (file == null)
                return;
            ImageMap image = null;
            PatternImage preview = null;
            Exception failure = null;
            _isLoading = true;
            MyAPIGateway.Parallel.StartBackground(() =>
            {
                try
                {
                    image = ImageFiles.Read(file);
                    preview = image.Preview(256, 128);
                }
                catch (Exception e)
                {
                    failure = e;
                }
            }, () =>
            {
                _isLoading = false;
                // Unloaded, or the list read again meanwhile.
                if (MyAPIGateway.Utilities == null || _file != file)
                    return;
                if (failure != null)
                {
                    LogHelper.Log(MyLogSeverity.Warning, "BuildersToolkit: could not read " + file + ": " + failure);
                    FailureToast.Show(file + " could not be read: " + failure.Message);
                    return;
                }
                _image = image;
                Preview = preview;
            });
        }

        static void ShowNoImages()
        {
            FailureToast.Show("Put .png or .dds images in " + ImageFiles.ShownFolder);
        }

        public void Apply(OperationContext context)
        {
            if (_image == null)
            {
                if (_isLoading)
                    FailureToast.Show("The image is still being read");
                else if (_file == null)
                    ShowNoImages();
                else
                    FailureToast.Show(_file + " could not be read");
                return;
            }
            var space = new ImageSpace
            {
                Projection = Projection, Direction = Direction, Fit = Fit, Scale = Math.Max(1, Math.Min(400, Scale)) / 100f,
                Rotation = Math.Max(0, Math.Min(360, Rotation))
            };
            // A pixel per block: the server gets no more of the image than can show.
            Vector2 size = space.LargestSize(context.Bounds(!AlignWithSelection), _image.Aspect);
            ImageMap sent = _image.Reduce(Pixels(size.X), Pixels(size.Y));
            context.Send(new RegionPaintJobPacket
            {
                Operation = (int)RegionPainting.Image, ArmorOnly = ArmorOnly, BlendMode = (int)BlendMode,
                Opacity = Percent.Share(Opacity), Projection = (int)Projection, Azimuth = Direction.Azimuth,
                Elevation = Direction.Elevation, AcrossGrid = !AlignWithSelection, Fit = (int)Fit,
                Stretch = space.Scale, Offset = new Vector3(Shift(OffsetX), Shift(OffsetY), 0f),
                Rotation = space.Rotation, Mirror = Mirror, Repeat = Repeat, ImageWidth = sent.Width,
                ImageHeight = sent.Height, ImagePixels = sent.Pixels, ImageAspect = _image.Aspect
            });
        }

        static int Pixels(float cells)
        {
            return (int)Math.Ceiling(Math.Min(RegionLimits.MAX_IMAGE, cells));
        }

        static float Shift(int percent)
        {
            return Math.Max(-100, Math.Min(100, percent)) / 100f;
        }
    }
}
