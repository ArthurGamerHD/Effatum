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
using VRageMath;

namespace BuildersToolkit.Client.Tools
{
    /// <summary>
    /// Pushes or pulls a face of the ship (<see cref="ExtrudeFace"/>): right-click adds a copy of each of its blocks one
    /// block further out (extrude), left-click removes them (one layer in). Works on the aim, not on a selection.
    /// Hovering previews the extrusion; with the vanilla symmetry mode on, the edit also runs in every mirror; each
    /// click is one Ctrl+Z step.
    /// </summary>
    public sealed class ExtrudeTool : InGameToolBase
    {
        public int MaxBlocks = ExtrudeFace.MAX_BLOCKS_DEFAULT;

        readonly ExtrudeFace _face = new ExtrudeFace();
        readonly List<CellTransform> _mirrors = new List<CellTransform>();

        IMyCubeGrid _grid;
        Vector3I _cell;
        Vector3I _side;
        int _mirrorCount = -1;

        protected override void OnActivated()
        {
            // Clicks belong to this tool: the selection only tracks the aim.
            Selection.IsLocked = true;
            Invalidate();
        }

        protected override void OnDeactivated()
        {
            Selection.Preview.Clear();
            Selection.IsLocked = false;
            _face.Clear();
            _grid = null;
        }

        public override void HandleInput()
        {
            var input = MyAPIGateway.Input;
            if (input == null)
                return;

            Refresh();
            if (_grid == null || _face.Targets.Count == 0)
                return;

            if (Keybinds.Extrude.ExtrudeFace.IsNewPressed())
                Send(false);
            else if (Keybinds.Extrude.IntrudeFace.IsNewPressed())
                Send(true);
            else if (WheelInput.Delta(input) != 0)
            {
                var sign = WheelInput.Delta(input) > 0 ? 1 : -1;
                int multi = Keybinds.Extrude.MaxBlocks.IsWheelHeld() ? 1
                    : Keybinds.Extrude.MaxBlocksBy10.IsWheelHeld() ? 10
                    : Keybinds.Extrude.MaxBlocksBy100.IsWheelHeld() ? 100
                    : Keybinds.Extrude.MaxBlocksBy1000.IsWheelHeld() ? 1000
                    : 0;
                if (multi != 0)
                    SpectatorSpeedHold.Hold();
                var old = MaxBlocks;
                MaxBlocks = MathHelper.Clamp(MaxBlocks + sign * multi, 1, ExtrudeFace.MAX_BLOCKS);
                if(old != MaxBlocks)
                    Invalidate();
            }
        }

        public override void GetHints(List<ToolHint> hints)
        {
            Keybinds.Extrude.ExtrudeFace.AddHint(hints, "Extrude");
            Keybinds.Extrude.IntrudeFace.AddHint(hints, "Intrude");
            if (_face.Targets.Count > 0)
                hints.Add(ToolHint.Status("Face: " + _face.Targets.Count +
                                          (_face.Truncated ? "+ blocks (capped)" : " blocks") + "\n" +
                                          "Max: " + MaxBlocks + "/" + ExtrudeFace.MAX_BLOCKS));

            Keybinds.Extrude.MaxBlocks.AddHint(hints, "Max blocks");
        }

        void Invalidate()
        {
            _grid = null;
            _mirrorCount = -1;
        }

        void Refresh()
        {
            IMyCubeGrid grid = Selection.AimGrid;
            if (grid == null)
            {
                if (_grid != null)
                {
                    Selection.Preview.Clear();
                    _face.Clear();
                    _grid = null;
                }

                return;
            }

            LocalSymmetry.GetMirrors(grid, _mirrors);
            if (grid == _grid && Selection.AimCell == _cell && Selection.AimFace == _side &&
                _mirrors.Count == _mirrorCount)
                return;

            _grid = grid;
            _cell = Selection.AimCell;
            _side = Selection.AimFace;
            _mirrorCount = _mirrors.Count;
            _face.Find(_grid, _cell, _side, _mirrors, MaxBlocks);

            var builders = new List<MyObjectBuilder_CubeBlock>(_face.Targets.Count);
            foreach (var target in _face.Targets)
                builders.Add(ExtrudeFace.Extruded(target));
            Selection.Preview.Show(_grid, builders, null);
        }

        void Send(bool intrude)
        {
            JobClient.Send(new ExtrudeJobPacket
            {
                GridId = _grid.EntityId,
                Cell = _cell,
                Face = _side,
                Intrude = intrude,
                UseSymmetry = LocalSymmetry.IsOn,
                MaxBlocks = MaxBlocks
            });
            Selection.Preview.Clear();
            Invalidate();
        }
    }
}