using System;
using System.Collections.Generic;
using BuildersToolkit.Client.View;
using BuildersToolkit.Client.ViewModel;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Grids;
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

        // The plate behind the model: the tool panel's background (hud-panel in Hud.xaml).
        static readonly Color Background = new Color(0x27, 0x34, 0x3B);

        // Copies past this many blocks get the caption only: building their model would stall the game.
        const int MAX_MODEL_BLOCKS = 2048;

        readonly CopyToastViewModel _model;
        readonly HudView _view;
        readonly GridThumbnail _thumbnail = new GridThumbnail();
        DateTime _shownAt;
        DateTime _spinFrom;
        bool _active;
        bool _leaving;
        DateTime _leaveAt;

        public CopyToast(CopyToastViewModel model, HudView view)
        {
            _model = model;
            _view = view;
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

        /// <summary>Slides the toast for this frame; call before the HUD's tree is arranged.</summary>
        /// <param name="visible">The HUD is up: hidden, the toast keeps its time but shows nothing.</param>
        public void Update(bool visible)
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
            _model.IsShown = visible;
            if (!visible)
            {
                _thumbnail.Hide();
                return;
            }
            double eased = progress * progress * (3 - 2 * progress);
            _view.SlideToast((float)eased);
        }

        /// <summary>Draws the copied blocks into the toast where the HUD's tree was last arranged.</summary>
        public void DrawModel()
        {
            if (!_active || !_model.IsShown)
                return;
            // From 0 on each copy, so the model first faces the way the player saw the grid.
            double spin = (DateTime.UtcNow - _spinFrom).TotalSeconds * SPIN_RADIANS_PER_SECOND;
            float opacity = _view.PanelOpacity;
            Vector4 plate = Background.ToVector4() * opacity;
            plate.W = opacity;
            _thumbnail.Draw(_view.ToastBounds, _view.ToastModelBounds, spin, plate);
        }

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
