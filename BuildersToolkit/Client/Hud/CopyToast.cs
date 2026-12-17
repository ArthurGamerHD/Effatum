using System;
using System.Collections.Generic;
using BuildersToolkit.Client.ViewModel;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Grids;
using Sandbox.ModAPI;
using VRage.Game;
using VRageMath;

namespace BuildersToolkit.Client.Hud
{
    /// <summary>
    /// A toast in the top-right corner after each copy: it slides down from above the screen, shows a turning model of
    /// the copied blocks for a few seconds and slides back up. A copy while it is out replaces the model and starts
    /// the wait again.
    /// </summary>
    public sealed class CopyToast : IDisposable
    {
        const double SLIDE_SECONDS = 0.35;
        const double HOLD_SECONDS = 5.0;
        const double SPIN_RADIANS_PER_SECOND = 0.5;

        // As wide as the tool panel under it, three times as wide as tall; other sizes at 1080p, scaled with the
        // screen height like the rest of the HUD.
        const float ASPECT = 3f;
        const float TOP_PX = 12f;
        const float CAPTION_PX = 28f;
        const float CAPTION_INSET_PX = 10f;
        const float BORDER_PX = 2f;
        const float TEXT_SCALE = 0.68f;
        const float BACKGROUND_ALPHA = 0.9f;
        // The tool panel's background (ToolPanelView.xaml).
        static readonly Color Background = new Color(0x27, 0x34, 0x3B);
        const string FONT = "Blue";

        // Copies past this many blocks get the caption only: building their model would stall the game.
        const int MAX_MODEL_BLOCKS = 2048;

        readonly CopyToastViewModel _model;
        readonly GridThumbnail _thumbnail = new GridThumbnail();
        DateTime _shownAt;
        DateTime _spinFrom;
        bool _active;
        bool _leaving;
        DateTime _leaveAt;

        public CopyToast(CopyToastViewModel model)
        {
            _model = model;
        }

        /// <param name="seen">The copied grid's rotation in the camera's frame when it was copied.</param>
        /// <param name="message">The copy job's message, for the caption.</param>
        public void Show(ClipboardContent content, MatrixD seen, string message)
        {
            int count = content.Blocks.Count;
            _model.Caption = message;

            if (count <= MAX_MODEL_BLOCKS)
            {
                var blocks = new List<MyObjectBuilder_CubeBlock>(count);
                CellTransform placement = content.Placement(GridRotation.Identity, Vector3I.Zero);
                foreach (var block in content.Blocks)
                    blocks.Add(BlockTransform.Apply(block, placement, true));
                _thumbnail.Show(content.GridSize, blocks, seen);
            }
            else
                _thumbnail.Clear();

            DateTime now = DateTime.UtcNow;
            _spinFrom = now;
            if (!_active)
                _shownAt = now;
            else if (_leaving)
                _shownAt = now - TimeSpan.FromSeconds(SLIDE_SECONDS * Progress(now));
            _active = true;
            _leaving = false;
            _leaveAt = now + TimeSpan.FromSeconds(SLIDE_SECONDS + HOLD_SECONDS);
        }

        /// <param name="viewport">The camera's viewport, in screen pixels.</param>
        /// <param name="width">The tool panel's width, in pixels.</param>
        /// <param name="right">The tool panel's distance from the viewport's right edge, in pixels.</param>
        /// <param name="visible">The HUD is up: hidden, the toast keeps its time but draws nothing.</param>
        public void Draw(RectangleF viewport, float screenScale, float width, float right, bool visible)
        {
            if (!_active)
                return;
            DateTime now = DateTime.UtcNow;
            if (!_leaving && now >= _leaveAt)
            {
                _leaving = true;
                _shownAt = now;
            }
            double progress = Progress(now);
            if (_leaving && progress <= 0)
            {
                _active = false;
                _model.IsShown = false;
                _thumbnail.Clear();
                return;
            }
            if (!visible)
            {
                _model.IsShown = false;
                _thumbnail.Hide();
                return;
            }

            float height = (float)Math.Round(width / ASPECT);
            float caption = (float)Math.Floor(CAPTION_PX * screenScale);
            float top = (float)Math.Floor(TOP_PX * screenScale);
            double eased = progress * progress * (3 - 2 * progress);
            float y = (float)Math.Round(-height + (top + height) * eased);
            var toast = new RectangleF(viewport.Width - right - width, y, width, height);

            _model.IsShown = true;
            _model.ToastWidth = width;
            _model.ToastHeight = height;
            _model.CaptionHeight = caption;
            _model.CaptionMargin = new Vector4((float)Math.Floor(CAPTION_INSET_PX * screenScale), 0f,
                (float)Math.Floor(CAPTION_INSET_PX * screenScale), 0f);
            _model.BorderThickness = new Vector4(Math.Max(1f, (float)Math.Floor(BORDER_PX * screenScale)));
            _model.TextScale = TEXT_SCALE * screenScale;
            _model.Font = FONT;
            var config = MyAPIGateway.Session != null ? MyAPIGateway.Session.Config : null;
            float opacity = BACKGROUND_ALPHA * (config != null ? config.HUDBkOpacity : 1f);
            _model.BackgroundOpacity = opacity;
            Margin = new Vector4(0f, y, right, 0f);

            var modelArea = new RectangleF(toast.X, toast.Y, toast.Width, toast.Height - caption);
            // From 0 on each copy, so the model first faces the way the player saw the grid.
            double spin = (now - _spinFrom).TotalSeconds * SPIN_RADIANS_PER_SECOND;
            Vector4 plate = Background.ToVector4() * opacity;
            plate.W = opacity;
            _thumbnail.Draw(toast, modelArea, spin, plate);
        }

        /// <summary>Where the toast sits in the HUD's tree, right- and top-aligned.</summary>
        public Vector4 Margin { get; private set; }

        public void Dispose()
        {
            _thumbnail.Dispose();
            _active = false;
        }

        // 0 above the screen, 1 in place.
        double Progress(DateTime now)
        {
            double t = Math.Min(1.0, (now - _shownAt).TotalSeconds / SLIDE_SECONDS);
            return _leaving ? 1 - t : t;
        }
    }
}
