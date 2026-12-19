using BuildersToolkit.Client.Helpers;
using BuildersToolkit.Client.Keybinding;
using System;
using System.Collections.Generic;
using BuildersToolkit.Client.Editing;
using BuildersToolkit.Client.Networking;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Common.Networking;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;

namespace BuildersToolkit.Client.Hud
{
    /// <summary>
    /// With the vanilla colour picker open, drag a colour from a palette swatch or from a block, and drop it on either.
    /// On a swatch, that slot takes the colour. On a block, the block takes it; with Ctrl, the blocks of its colour
    /// connected to it too; with Shift, every block of its colour on the grid; with Ctrl+Shift, the whole grid. Esc or
    /// a right click drops the drag (the defaults of Keybinds.PaintDrag). Between drags, the block under the cursor is highlighted
    /// and its colour, hex code and skin follow the mouse.
    /// </summary>
    public sealed class ColorPickerPaintDrag : IDisposable
    {
        const float SWATCH_OF_PALETTE = 1.25f;
        const float BORDER_PX = 2f;

        // The hover info, in pixels at 1080p (scaled with the screen height), styled as the HUD's tooltips.
        const float REFERENCE_HEIGHT = 1080f;
        const float INFO_OFFSET_PX = 18f;
        const float INFO_PADDING_PX = 6f;
        const float INFO_ROW_GAP_PX = 3f;
        const float INFO_SWATCH_HEIGHT_PX = 16f;
        const float INFO_MIN_WIDTH_PX = 90f;
        const float INFO_TEXT_SCALE = 0.7f;
        const string INFO_FONT = "White";
        const string NO_SKIN = "No skin";
        static readonly Color InfoBackground = new Color(0x25, 0x30, 0x37, 0xE6);
        static readonly Color InfoBorder = new Color(0x4A, 0x5E, 0x6B);
        static readonly Color NoSkinColor = new Color(150, 150, 150);

        static readonly MyStringId Square = MyStringId.GetOrCompute("SquareSimple");

        readonly RectangleF[] _swatches = new RectangleF[VanillaColorPickerLayout.SWATCH_COUNT];
        readonly BlockHighlight _highlight = new BlockHighlight(Color.White, true);
        readonly List<CellTransform> _mirrors = new List<CellTransform>();
        // Slots set from a block while this opening of the picker lasts: its own swatches keep the colours they
        // were made with, so these are drawn over them.
        readonly HashSet<int> _setSlots = new HashSet<int>();
        bool _pressed;
        Vector2 _pressedAt;
        bool _dragging;
        IMySlimBlock _hoverBlock;
        // The hover info's text, made again only when the block's colour or skin changes.
        readonly System.Text.StringBuilder _measure = new System.Text.StringBuilder();
        Vector3 _hexFor = new Vector3(float.NaN);
        string _hex;
        MyStringHash _skinFor = MyStringHash.NullOrEmpty;
        string _skin = NO_SKIN;
        Vector3 _colorMaskHsv;
        Color _color;
        Vector2 _swatchSize;

        IMyCubeGrid _targetGrid;
        Vector3I _targetCell;
        PaintMode _targetMode;
        int _targetMirrors = -1;

        public bool IsDragging => _dragging;

        /// <param name="enabled">The player may edit (creative) and nothing but the colour picker has the mouse.</param>
        public void HandleInput(bool enabled)
        {
            var input = MyAPIGateway.Input;
            Vector2 cursor;
            if (!VanillaColorPickerLayout.IsOpen)
                _setSlots.Clear();
            if (!enabled || input == null || !VanillaColorPickerLayout.IsOpen ||
                !ToolbarReplaceDrag.TryGetCursor(out cursor))
            {
                Cancel();
                return;
            }

            if (!_dragging)
            {
                if (!_pressed)
                {
                    // Held without a press of ours: the picker's own controls are being dragged (a slider).
                    if (input.IsLeftMousePressed() && !input.IsNewLeftMousePressed())
                        ClearHover();
                    else
                        UpdateHover(cursor);
                    if (input.IsNewLeftMousePressed())
                        TryPress(cursor);
                    return;
                }
                if (!input.IsLeftMousePressed())
                {
                    Cancel();
                    return;
                }
                if (!DragThreshold.Passed(_pressedAt, cursor))
                    return;
                _dragging = true;
            }

            if (Keybinds.PaintDrag.Cancel.IsNewPressed())
            {
                Cancel();
                return;
            }

            int slot = SwatchUnder(cursor);
            if (slot < 0)
                UpdateTarget(cursor, input);
            else
                ClearTarget();
            if (input.IsLeftMousePressed())
                return;
            if (slot >= 0)
                SetSlot(slot);
            else
                Drop();
            Cancel();
        }

        public void Draw()
        {
            _highlight.Update();
            DrawSetSlots();
            Vector2 cursor;
            if (!ToolbarReplaceDrag.TryGetCursor(out cursor))
                return;
            if (!_dragging)
            {
                var input = MyAPIGateway.Input;
                if (_hoverBlock != null && !_pressed && VanillaColorPickerLayout.IsOpen &&
                    input != null && !input.IsLeftMousePressed())
                    DrawHoverInfo(cursor, _hoverBlock);
                return;
            }
            // Over a slot, the slot itself shows the colour it would take, as if hovered, instead of the dragged
            // swatch, which would cover it.
            if (DrawSlotPreview(cursor))
                return;
            var border = new Rectangle((int)(cursor.X - _swatchSize.X / 2f - BORDER_PX),
                (int)(cursor.Y - _swatchSize.Y / 2f - BORDER_PX), (int)(_swatchSize.X + BORDER_PX * 2f),
                (int)(_swatchSize.Y + BORDER_PX * 2f));
            var swatch = new Rectangle((int)(cursor.X - _swatchSize.X / 2f), (int)(cursor.Y - _swatchSize.Y / 2f),
                (int)_swatchSize.X, (int)_swatchSize.Y);
            // Above everything: the picker is an open screen, which AboveHud draws under.
            MyScreenSpaceSprite.DrawPixels(Square, border, null, Color.White, 0f, MyScreenSpaceLayer.AboveEverything);
            MyScreenSpaceSprite.DrawPixels(Square, swatch, null, _color, 0f, MyScreenSpaceLayer.AboveEverything);
        }

        void UpdateHover(Vector2 cursor)
        {
            IMyCubeGrid grid = null;
            Vector3I cell;
            IMySlimBlock block = null;
            RectangleF screen;
            bool onPicker = VanillaColorPickerLayout.TryGetScreen(out screen) && screen.Contains(cursor);
            if (!onPicker && ToolbarReplaceDrag.TryGetBlockUnder(cursor, out grid, out cell))
                block = grid.GetCubeBlock(cell);
            if (block == _hoverBlock)
                return;
            _hoverBlock = block;
            if (block == null)
                _highlight.Clear();
            else
                _highlight.Show(grid, new HashSet<IMySlimBlock> { block });
        }

        bool DrawSlotPreview(Vector2 cursor)
        {
            if (!VanillaColorPickerLayout.TryGetSwatches(_swatches))
                return false;
            foreach (var rect in _swatches)
            {
                if (!rect.Contains(cursor))
                    continue;
                // The picker's hover: a white border BORDER_PX wide around the swatch (BorderSize 2).
                Fill(rect.Position - new Vector2(BORDER_PX), rect.Size + new Vector2(BORDER_PX * 2f), Color.White);
                Fill(rect.Position, rect.Size, _color);
                return true;
            }
            return false;
        }

        void ClearHover()
        {
            if (_hoverBlock == null)
                return;
            _hoverBlock = null;
            _highlight.Clear();
        }

        void DrawHoverInfo(Vector2 cursor, IMySlimBlock block)
        {
            var camera = MyAPIGateway.Session != null ? MyAPIGateway.Session.Camera : null;
            if (camera == null)
                return;
            float scale = camera.ViewportSize.Y / REFERENCE_HEIGHT;
            Vector3 hsv = block.ColorMaskHSV;
            Color color = ToColor(hsv);
            if (hsv != _hexFor)
            {
                _hexFor = hsv;
                _hex = string.Format("#{0:X2}{1:X2}{2:X2}", color.R, color.G, color.B);
            }
            if (block.SkinSubtypeId != _skinFor)
            {
                _skinFor = block.SkinSubtypeId;
                _skin = _skinFor == MyStringHash.NullOrEmpty ? NO_SKIN : _skinFor.String;
            }

            Vector2 hexSize = Measure(_hex);
            Vector2 skinSize = Measure(_skin);
            float padding = INFO_PADDING_PX * scale;
            float gap = INFO_ROW_GAP_PX * scale;
            float swatchHeight = INFO_SWATCH_HEIGHT_PX * scale;
            float contentWidth = Math.Max(INFO_MIN_WIDTH_PX * scale, Math.Max(hexSize.X, skinSize.X));
            var size = new Vector2(contentWidth + padding * 2f,
                swatchHeight + hexSize.Y + skinSize.Y + gap * 2f + padding * 2f);

            // Below right of the cursor, flipped to the other side where it would leave the window.
            Vector2 offset = new Vector2(INFO_OFFSET_PX * scale);
            Vector2 topLeft = cursor + offset;
            Vector2 viewport = camera.ViewportSize;
            if (topLeft.X + size.X > viewport.X)
                topLeft.X = cursor.X - offset.X - size.X;
            if (topLeft.Y + size.Y > viewport.Y)
                topLeft.Y = cursor.Y - offset.Y - size.Y;

            float border = Math.Max(1f, scale);
            Fill(topLeft - new Vector2(border), size + new Vector2(border * 2f), InfoBorder);
            Fill(topLeft, size, InfoBackground);
            var row = topLeft + new Vector2(padding);
            Fill(row, new Vector2(contentWidth, swatchHeight), color);
            row.Y += swatchHeight + gap;
            MyScreenSpaceText.DrawPixels(INFO_FONT, _hex, row, INFO_TEXT_SCALE, Color.White,
                layer: MyScreenSpaceLayer.AboveEverything);
            row.Y += hexSize.Y + gap;
            MyScreenSpaceText.DrawPixels(INFO_FONT, _skin, row, INFO_TEXT_SCALE,
                _skinFor == MyStringHash.NullOrEmpty ? NoSkinColor : Color.White,
                layer: MyScreenSpaceLayer.AboveEverything);
        }

        Vector2 Measure(string text)
        {
            _measure.Clear().Append(text);
            return MyScreenSpaceText.MeasurePixels(INFO_FONT, _measure, INFO_TEXT_SCALE);
        }

        static void Fill(Vector2 position, Vector2 size, Color color)
        {
            var destination = new Rectangle((int)position.X, (int)position.Y, (int)size.X, (int)size.Y);
            MyScreenSpaceSprite.DrawPixels(Square, destination, null, color, 0f, MyScreenSpaceLayer.AboveEverything);
        }

        void DrawSetSlots()
        {
            var player = MyAPIGateway.Session != null ? MyAPIGateway.Session.Player : null;
            if (_setSlots.Count == 0 || player == null || player.BuildColorSlots == null ||
                !VanillaColorPickerLayout.TryGetSwatches(_swatches))
                return;
            foreach (int slot in _setSlots)
            {
                if (slot >= player.BuildColorSlots.Count)
                    continue;
                var rect = _swatches[slot];
                var destination = new Rectangle((int)rect.X, (int)rect.Y, (int)rect.Width, (int)rect.Height);
                MyScreenSpaceSprite.DrawPixels(Square, destination, null, ToColor(player.BuildColorSlots[slot]), 0f,
                    MyScreenSpaceLayer.AboveEverything);
            }
        }

        void TryPress(Vector2 cursor)
        {
            var player = MyAPIGateway.Session != null ? MyAPIGateway.Session.Player : null;
            if (player == null || !VanillaColorPickerLayout.TryGetSwatches(_swatches))
                return;
            var slots = player.BuildColorSlots;
            for (int i = 0; i < _swatches.Length; i++)
            {
                if (!_swatches[i].Contains(cursor))
                    continue;
                if (slots == null || i >= slots.Count)
                    return;
                Press(cursor, slots[i]);
                return;
            }

            // Anywhere else on the picker is its own controls.
            RectangleF screen;
            if (VanillaColorPickerLayout.TryGetScreen(out screen) && screen.Contains(cursor))
                return;
            IMyCubeGrid grid;
            Vector3I cell;
            IMySlimBlock block;
            if (!ToolbarReplaceDrag.TryGetBlockUnder(cursor, out grid, out cell) ||
                (block = grid.GetCubeBlock(cell)) == null)
                return;
            Press(cursor, block.ColorMaskHSV);
        }

        void Press(Vector2 cursor, Vector3 colorMaskHsv)
        {
            _pressed = true;
            _pressedAt = cursor;
            _colorMaskHsv = colorMaskHsv;
            _color = ToColor(colorMaskHsv);
            _swatchSize = _swatches[0].Size * SWATCH_OF_PALETTE;
        }

        // Only this client's palette changes here: the picker sends it to the server when it closes, as it does for
        // its own slider edits.
        void SetSlot(int slot)
        {
            var player = MyAPIGateway.Session != null ? MyAPIGateway.Session.Player : null;
            if (player == null || player.BuildColorSlots == null || slot >= player.BuildColorSlots.Count)
                return;
            // The setter refills the player's list from the one given, so it must be a copy.
            var slots = new List<Vector3>(player.BuildColorSlots);
            slots[slot] = _colorMaskHsv;
            player.BuildColorSlots = slots;
            _setSlots.Add(slot);
            AudioHelper.Play(AudioHelper.HudClick);
        }

        int SwatchUnder(Vector2 cursor)
        {
            if (!VanillaColorPickerLayout.TryGetSwatches(_swatches))
                return -1;
            for (int i = 0; i < _swatches.Length; i++)
                if (_swatches[i].Contains(cursor))
                    return i;
            return -1;
        }

        static Color ToColor(Vector3 colorMaskHsv)
        {
            return MyColorPickerConstants.HSVOffsetToHSV(colorMaskHsv).HSVtoColor();
        }

        void UpdateTarget(Vector2 cursor, VRage.ModAPI.IMyInput input)
        {
            IMyCubeGrid grid;
            Vector3I cell;
            RectangleF screen;
            // The picker's panel is in front of the world there.
            if (VanillaColorPickerLayout.TryGetScreen(out screen) && screen.Contains(cursor) ||
                !ToolbarReplaceDrag.TryGetBlockUnder(cursor, out grid, out cell))
            {
                grid = null;
                cell = Vector3I.Zero;
            }

            PaintMode mode = Keybinds.PaintDrag.WholeGrid.IsHeld() ? PaintMode.Grid
                : Keybinds.PaintDrag.SameColor.IsHeld() ? PaintMode.SameColor
                : Keybinds.PaintDrag.Connected.IsHeld() ? PaintMode.Connected
                : PaintMode.Single;
            int mirrors = -1;
            if (grid != null)
            {
                LocalSymmetry.GetMirrors(grid, _mirrors);
                mirrors = _mirrors.Count;
            }
            if (grid == _targetGrid && (grid == null || cell == _targetCell && mode == _targetMode &&
                                                         mirrors == _targetMirrors))
                return;

            _targetGrid = grid;
            _targetCell = cell;
            _targetMode = mode;
            _targetMirrors = mirrors;
            var blocks = grid != null ? PaintSets.Find(grid, cell, mode, _mirrors) : null;
            // The highlight copies every block onto an impostor grid: past the replace's cap, a whole ship would be
            // copied, so it shows nothing instead.
            if (blocks == null || blocks.Count > ReplaceSets.MAX_BLOCKS)
                _highlight.Clear();
            else
                _highlight.Show(grid, blocks);
        }

        void Drop()
        {
            if (_targetGrid != null && !_targetGrid.MarkedForClose)
            {
                JobClient.Send(new PaintJobPacket
                {
                    GridId = _targetGrid.EntityId,
                    Cell = _targetCell,
                    Mode = (int)_targetMode,
                    ColorMaskHsv = _colorMaskHsv,
                    UseSymmetry = LocalSymmetry.IsOn
                });
            }
        }

        void ClearTarget()
        {
            _targetGrid = null;
            _targetMirrors = -1;
            _highlight.Clear();
        }

        void Cancel()
        {
            _pressed = false;
            _dragging = false;
            _hoverBlock = null;
            ClearTarget();
        }

        public void Dispose()
        {
            Cancel();
            _highlight.Dispose();
        }
    }
}
