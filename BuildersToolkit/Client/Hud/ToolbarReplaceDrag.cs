using BuildersToolkit.Client.Helpers;
using BuildersToolkit.Client.Keybinding;
using Acrux.ScreenSpace;
using System;
using System.Collections.Generic;
using BuildersToolkit.Client.Building;
using BuildersToolkit.Client.Editing;
using BuildersToolkit.Client.Networking;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Common.Networking;
using Sandbox.Definitions;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;

namespace BuildersToolkit.Client.Hud
{
    /// <summary>
    /// Drag a block from the vanilla toolbar onto a grid, with the overlay cursor out: on release the block under the
    /// cursor becomes it; with Ctrl, the blocks of its type connected to it too; with Ctrl+Shift, every block of its
    /// type on the grid. A slot holding a group of blocks starts on the one last built with, and the mouse wheel
    /// changes it mid-drag, as it does in the cube builder. The other way, drag a block from a grid onto a slot of the
    /// character toolbar: the slot takes that block. Esc or a right click drops the drag (the defaults of Keybinds.ReplaceDrag).
    /// </summary>
    public sealed class ToolbarReplaceDrag : IDisposable
    {
        const double REACH = 100.0;
        const float ICON_SIZE_OF_SLOT = 0.9f;
        const float ICON_ALPHA = 0.85f;

        readonly RectangleF[] _slots = new RectangleF[VanillaToolbarLayout.SLOT_COLUMNS];
        readonly BlockHighlight _highlight = new BlockHighlight(Color.White, true);
        readonly List<CellTransform> _mirrors = new List<CellTransform>();
        readonly List<MyCubeBlockDefinition> _stages = new List<MyCubeBlockDefinition>();
        int _stage;
        MyCubeBlockDefinition _block;
        MyStringId _icon;
        Vector2 _iconSize;
        // Pressed but not yet moved far enough to be a drag (DragThreshold).
        bool _pending;
        Vector2 _pressedAt;
        // Dragging from a grid to the toolbar rather than from the toolbar to a grid.
        bool _picking;
        IMyCubeGrid _pickGrid;
        IMySlimBlock _pickBlock;

        IMyCubeGrid _targetGrid;
        Vector3I _targetCell;
        ReplaceMode _targetMode;
        int _targetMirrors = -1;

        public bool IsDragging => _block != null && !_pending;

        /// <param name="cursorOut">The overlay cursor is out (Alt with the toolkit's slot), so the mouse is free.</param>
        /// <param name="pointerOnHud">The cursor is over the toolkit's own HUD, whose clicks are its buttons'.</param>
        public void HandleInput(bool cursorOut, bool pointerOnHud)
        {
            BlockStageMemory.Update();
            var input = MyAPIGateway.Input;
            if (!cursorOut || input == null)
            {
                Cancel();
                return;
            }

            Vector2 cursor;
            if (!TryGetCursor(out cursor))
            {
                Cancel();
                return;
            }

            if (_block == null)
            {
                if (input.IsNewLeftMousePressed() && !TryStart(cursor) && !pointerOnHud)
                    TryPick(cursor);
                return;
            }

            if (_pending)
            {
                if (!input.IsLeftMousePressed())
                {
                    Cancel();
                    return;
                }
                if (!DragThreshold.Passed(_pressedAt, cursor))
                    return;
                _pending = false;
                if (_picking && !_pickGrid.MarkedForClose)
                    _highlight.Show(_pickGrid, new HashSet<IMySlimBlock> { _pickBlock });
            }

            if (Keybinds.ReplaceDrag.Cancel.IsNewPressed(CursorHold))
            {
                Cancel();
                return;
            }

            if (_picking)
            {
                if (!input.IsLeftMousePressed())
                {
                    DropOnSlot(cursor);
                    Cancel();
                }
                return;
            }

            // The wheel turns with the drop mode's modifiers held too.
            Scroll(Keybinds.ReplaceDrag.CycleVariant.Wheel(CursorHold | Keybinds.ReplaceDrag.Connected.Modifiers |
                                                           Keybinds.ReplaceDrag.WholeGrid.Modifiers));
            UpdateTarget(cursor, input);
            if (!input.IsLeftMousePressed())
                Drop();
        }

        public void Draw()
        {
            _highlight.Update();
            Vector2 cursor;
            if (!IsDragging || !TryGetCursor(out cursor))
                return;
            var destination = new Rectangle((int)(cursor.X - _iconSize.X / 2f), (int)(cursor.Y - _iconSize.Y / 2f),
                (int)_iconSize.X, (int)_iconSize.Y);
            MyScreenSpaceSprite.DrawPixels(_icon, destination, null, Color.White * ICON_ALPHA, 0f,
                MyScreenSpaceLayer.AboveHud);
        }

        // The drag runs with the overlay cursor out, which the tool picker's chord holds: its modifiers are not the drag's.
        static Modifiers CursorHold => Keybinds.Toolbar.ToolPicker.Modifiers;

        // True when the press was on a toolbar slot, whatever it holds.
        bool TryStart(Vector2 cursor)
        {
            if (!VanillaToolbarLayout.TryGetSlots(_slots))
                return false;
            for (int i = 0; i < _slots.Length; i++)
            {
                if (!_slots[i].Contains(cursor))
                    continue;
                MyToolbarItemInfo item;
                MyCubeBlockDefinition block;
                if (!ToolbarPages.TryGetItem(i, out item) || item.Kind != MyToolbarItemKind.Definition ||
                    !MyDefinitionManager.Static.TryGetCubeBlockDefinition(item.DefinitionId, out block))
                    return true;
                BlockStageMemory.GetStages(block, _stages);
                _iconSize = _slots[i].Size * ICON_SIZE_OF_SLOT;
                SetStage(BlockStageMemory.GetSelected(block, _stages));
                Press(cursor);
                return true;
            }
            return false;
        }

        void TryPick(Vector2 cursor)
        {
            IMyCubeGrid grid;
            Vector3I cell;
            IMySlimBlock block;
            if (!VanillaToolbarLayout.TryGetSlots(_slots) || !TryGetBlockUnder(cursor, out grid, out cell) ||
                (block = grid.GetCubeBlock(cell)) == null)
                return;
            var definition = block.BlockDefinition as MyCubeBlockDefinition;
            if (definition == null || !definition.Public)
                return;
            _stages.Clear();
            _stages.Add(definition);
            _iconSize = _slots[0].Size * ICON_SIZE_OF_SLOT;
            SetStage(0);
            _picking = true;
            _pickGrid = grid;
            _pickBlock = block;
            Press(cursor);
        }

        void Press(Vector2 cursor)
        {
            _pending = true;
            _pressedAt = cursor;
        }

        // The character toolbar is this machine's to write; a seat's belongs to the server.
        void DropOnSlot(Vector2 cursor)
        {
            var player = MyAPIGateway.Session != null ? MyAPIGateway.Session.Player : null;
            var current = player != null ? player.CurrentToolbar : null;
            if (current == null || !VanillaToolbarLayout.TryGetSlots(_slots))
                return;
            // The last column is the "0" key, which holds nothing.
            for (int i = 0; i < _slots.Length - 1; i++)
            {
                if (!_slots[i].Contains(cursor))
                    continue;
                var toolbar = player.CharacterToolbar;
                if (current.Type != MyToolbarType.Character || toolbar == null)
                {
                    MyAPIGateway.Utilities.ShowNotification("Only the character toolbar can take a block", 2000,
                        "Red");
                    return;
                }
                int index = ToolbarPages.CurrentPage * toolbar.SlotCount + i;
                if (toolbar.BeginChanges().Set(index, MyToolbarItemInfo.Definition(_block.Id)).Apply())
                    AudioHelper.Play(AudioHelper.HudClick);
                return;
            }
        }

        // Up for the previous block, as the cube builder without its inverted-scroll option.
        void Scroll(int delta)
        {
            if (delta == 0 || _stages.Count < 2)
                return;
            int step = delta > 0 ? -1 : 1;
            SetStage((_stage + step + _stages.Count) % _stages.Count);
            BlockStageMemory.Choose(_block);
        }

        void SetStage(int stage)
        {
            _stage = stage;
            _block = _stages[stage];
            _icon = MyStringId.GetOrCompute(_block.Id.ToString());
            // The target's blocks may no longer be the same size as the block.
            _targetGrid = null;
            _targetMirrors = -1;
        }

        void UpdateTarget(Vector2 cursor, VRage.ModAPI.IMyInput input)
        {
            IMyCubeGrid grid;
            Vector3I cell;
            if (!TryGetBlockUnder(cursor, out grid, out cell) || grid.GridSizeEnum != _block.CubeSize)
                grid = null;

            ReplaceMode mode = Keybinds.ReplaceDrag.WholeGrid.IsHeld(true, CursorHold) ? ReplaceMode.Grid
                : Keybinds.ReplaceDrag.Connected.IsHeld(true, CursorHold) ? ReplaceMode.Connected
                : ReplaceMode.Single;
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
            if (grid == null)
                _highlight.Clear();
            else
                _highlight.Show(grid, ReplaceSets.Find(grid, cell, mode, _mirrors));
        }

        void Drop()
        {
            if (_targetGrid != null && !_targetGrid.MarkedForClose)
            {
                JobClient.Send(new ReplaceJobPacket
                {
                    GridId = _targetGrid.EntityId,
                    Cell = _targetCell,
                    Mode = (int)_targetMode,
                    TypeId = _block.Id.TypeId.ToString(),
                    SubtypeId = _block.Id.SubtypeName,
                    UseSymmetry = LocalSymmetry.IsOn
                });
            }

            Cancel();
        }

        void Cancel()
        {
            _block = null;
            _pending = false;
            _picking = false;
            _pickGrid = null;
            _pickBlock = null;
            _stages.Clear();
            _targetGrid = null;
            _targetMirrors = -1;
            _highlight.Clear();
        }

        // As Acrux's pointer (ScreenSpaceInputSource): in gameplay the overlay cursor moves on its own, while the
        // game's hidden cursor stays where it was left.
        internal static bool TryGetCursor(out Vector2 position)
        {
            if (OverlayCursor.IsActive && !MyAPIGateway.Gui.IsCursorVisible)
            {
                position = OverlayCursor.Position;
                return true;
            }
            return MyScreenSpace.TryGetCursorPositionPixels(out position);
        }

        // The block the cursor points at, as the tools' aim finds it from the crosshair (SelectionContext.UpdateAim).
        internal static bool TryGetBlockUnder(Vector2 cursor, out IMyCubeGrid grid, out Vector3I cell)
        {
            grid = null;
            cell = Vector3I.Zero;
            var camera = MyAPIGateway.Session != null ? MyAPIGateway.Session.Camera : null;
            if (camera == null || MyAPIGateway.Physics == null)
                return false;

            LineD line = camera.WorldLineFromScreen(cursor);
            Vector3D from = camera.WorldMatrix.Translation;
            Vector3D direction = Vector3D.Normalize(line.To - line.From);
            IHitInfo hit;
            if (!MyAPIGateway.Physics.CastRay(from, from + direction * REACH, out hit) || hit == null)
                return false;
            IMySlimBlock block = AimHit.GetBlock(hit, out cell);
            if (block == null)
                return false;
            grid = block.CubeGrid;
            return true;
        }

        public void Dispose()
        {
            Cancel();
            _highlight.Dispose();
        }
    }
}
