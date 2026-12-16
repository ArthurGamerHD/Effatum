using BuildersToolkit.Client.Keybinding;
using System.Collections.Generic;
using BuildersToolkit.Client.Editing;
using BuildersToolkit.Client.Networking;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Common.Networking;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Client.Tools
{
    /// <summary>
    /// Removes blocks. Without a selection, right-click removes the aimed block and every block connected to it (side
    /// by side, through any chain) of the same block type, highlighted as you aim; left-click starts a selection. With
    /// one, the mouse works the selection like the other tools (left-click the first corner, right-click the second);
    /// middle-click grows it to take in the aimed block; Delete (the registry's <see cref="Clipboard"/>, as in every
    /// tool) removes every block inside it. With the vanilla symmetry mode on, erasing also runs in every mirror; each
    /// erase is one Ctrl+Z step.
    /// </summary>
    public sealed class EraseTool : InGameToolBase
    {
        readonly List<CellTransform> _mirrors = new List<CellTransform>();
        HashSet<IMySlimBlock> _lastConnected = new HashSet<IMySlimBlock>();
        BlockHighlight _aimHighlight;

        IMyCubeGrid _aimGrid;
        IMyCubeGrid _watchedGrid;
        Vector3I _aimCell;
        int _aimMirrors = -1;


        protected override void OnActivated()
        {
            // Clicks belong to this tool: it picks the selection's corners itself.
            Selection.IsLocked = true;
            _aimHighlight = new BlockHighlight(Color.White, true);
            Invalidate();
        }

        protected override void OnDeactivated()
        {
            Watch(null);
            _aimHighlight.Dispose();
            Selection.IsLocked = false;
        }

        void Invalidate()
        {
            _aimGrid = null;
            _aimMirrors = -1;
        }

        void Watch(IMyCubeGrid grid)
        {
            if (grid == _watchedGrid)
                return;
            if (_watchedGrid != null)
            {
                _watchedGrid.OnBlockAdded -= OnGridBlocksChanged;
                _watchedGrid.OnBlockRemoved -= OnGridBlocksChanged;
            }

            _watchedGrid = grid;
            if (grid != null)
            {
                grid.OnBlockAdded += OnGridBlocksChanged;
                grid.OnBlockRemoved += OnGridBlocksChanged;
            }
        }

        void OnGridBlocksChanged(IMySlimBlock block)
        {
            Invalidate();
        }

        public override void Draw()
        {
            _aimHighlight.Update();
        }

        bool HasSelection => Selection.IsPicking || Selection.IsComplete;

        // A selection has its own highlight and takes the right click, so the aim's is hidden while one exists.
        void RefreshHighlights()
        {
            if (HasSelection)
            {
                if (_aimHighlight.IsShown)
                    _aimHighlight.Clear();
                Invalidate();
                return;
            }

            IMyCubeGrid grid = Selection.AimGrid;
            int mirrors = 0;
            if (grid != null)
            {
                LocalSymmetry.GetMirrors(grid, _mirrors);
                mirrors = _mirrors.Count;
            }

            if (grid != _aimGrid || grid != null && (Selection.AimCell != _aimCell || mirrors != _aimMirrors))
            {
                _aimGrid = grid;
                _aimCell = Selection.AimCell;
                _aimMirrors = mirrors;
                Watch(grid);
                _lastConnected = grid != null
                    ? EraseSets.Connected(grid, Selection.AimCell, _mirrors)
                    : new HashSet<IMySlimBlock>();
                _aimHighlight.Show(grid, _lastConnected);
            }
        }

        public override void HandleInput()
        {
            var input = MyAPIGateway.Input;
            if (input == null)
                return;

            if (Keybinds.Erase.FirstCorner.IsNewPressed())
            {
                if (!HasSelection)
                    Selection.Clear();
                Selection.PickCorner(false);
            }
            else if (Keybinds.Erase.GrowSelection.IsNewPressed())
                Selection.ExpandToAim();
            else if (HasSelection && Keybinds.Erase.SecondCorner.IsNewPressed())
                Selection.PickCorner(true);
            else if (!HasSelection && Keybinds.Erase.EraseConnected.IsNewPressed())
                EraseConnected();

            RefreshHighlights();
        }

        public override void GetHints(List<ToolHint> hints)
        {
            if (HasSelection)
            {
                Keybinds.Erase.FirstCorner.AddHint(hints, "First Corner");
                Keybinds.Erase.SecondCorner.AddHint(hints, "Second Corner");
            }
            else
            {
                Keybinds.Erase.FirstCorner.AddHint(hints, "Start Selection");
                Keybinds.Erase.EraseConnected.AddHint(hints, "Erase Connected");
            }
            Keybinds.Erase.GrowSelection.AddHint(hints, "Grow Selection");
        }

        void EraseConnected()
        {
            IMyCubeGrid grid = Selection.AimGrid;
            if (grid == null || grid.GetCubeBlock(Selection.AimCell) == null)
                return;
            _aimHighlight.Clear();
            JobClient.Send(new EraseJobPacket
            {
                GridId = grid.EntityId,
                Connected = true,
                Min = Selection.AimCell,
                Max = Selection.AimCell,
                UseSymmetry = LocalSymmetry.IsOn
            });
            Invalidate();
        }
    }
}
