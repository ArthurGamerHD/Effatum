using System;
using System.Collections.Generic;
using BuildersToolkit.Client.Hud;
using BuildersToolkit.Client.Tools;
using BuildersToolkit.Client.ViewModel.Editor.Clipboard;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Grids;
using VRage.Game;
using VRageMath;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>
    /// Feeds the editor's clipboard panel: the copy the clipboard holds, as a turning model, from the moment the
    /// editor opens and after each new copy.
    /// </summary>
    sealed class EditorClipboard : IDisposable
    {
        const double SPIN_RADIANS_PER_SECOND = 0.5;
        // Copies past this many blocks get the caption only: building their model would stall the game.
        const int MAX_MODEL_BLOCKS = 2048;

        // The plate behind the model: the editor panels' background (editor-panel in Editor.xaml).
        static readonly Vector4 Plate = new Color(0x27, 0x34, 0x3B).ToVector4();

        readonly ClipboardViewModel _model;
        readonly Clipboard _clipboard;
        readonly GridThumbnail _thumbnail = new GridThumbnail();
        ClipboardContent _shown;
        DateTime _spinFrom;

        public EditorClipboard(ClipboardViewModel model, Clipboard clipboard)
        {
            _model = model;
            _clipboard = clipboard;
            Refresh();
        }

        /// <summary>Each frame, before the tree is arranged: a new copy replaces the model.</summary>
        public void Refresh()
        {
            ClipboardContent content = _clipboard != null ? _clipboard.Content : null;
            if (content == _shown)
                return;
            _shown = content;
            _model.HasContent = content != null;
            _model.IsEmpty = content == null;
            if (content == null)
            {
                _thumbnail.Clear();
                return;
            }

            int count = content.Blocks.Count;
            _model.Caption = count + (content.GridSize == MyCubeSize.Large ? " large" : " small") +
                             (count == 1 ? " block" : " blocks") + (content.HasAir ? " and empty space" : "");
            _spinFrom = DateTime.UtcNow;
            if (count == 0 || count > MAX_MODEL_BLOCKS)
            {
                _thumbnail.Clear();
                return;
            }
            var blocks = new List<MyObjectBuilder_CubeBlock>(count);
            CellTransform placement = content.Placement(GridRotation.Identity, Vector3I.Zero);
            foreach (var block in content.Blocks)
                blocks.Add(BlockTransform.Apply(block, placement, true));
            _thumbnail.Show(content.GridSize, blocks, _clipboard.ContentSeen);
        }

        /// <param name="frame">The model's area, in pixels from the viewport's top left.</param>
        /// <param name="ghost">The model's area in the dragged window's ghost, which takes the model meanwhile.</param>
        public void Draw(RectangleF frame, RectangleF? ghost)
        {
            if (_shown == null)
                return;
            // The window paints no background of its own: a frame without the model still needs its plate.
            if (ghost.HasValue || !_thumbnail.IsShown)
                GridThumbnail.DrawPlate(frame, Plate);
            if (ghost.HasValue)
                frame = ghost.Value;
            double spin = (DateTime.UtcNow - _spinFrom).TotalSeconds * SPIN_RADIANS_PER_SECOND;
            _thumbnail.Draw(frame, frame, spin, Plate);
        }

        /// <summary>Each frame the window does not show the model.</summary>
        public void Hide()
        {
            _thumbnail.Hide();
        }

        public void Dispose()
        {
            _thumbnail.Dispose();
            _shown = null;
        }
    }
}
