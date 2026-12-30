using BuildersToolkit.Common.Grids;
using System;
using System.Collections.Generic;
using Sandbox.Game;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Client.Editing
{
    /// <summary>
    /// Tints blocks with the game's highlight (the one visual scripting uses), see-through, entirely on this client.
    /// The highlight works on entities and armor blocks are not, so the blocks are copied onto an invisible
    /// client-only impostor grid (never saved or synced, see <see cref="BlockPreview"/>) that is highlighted over the
    /// real ones, which stay as they are. <see cref="MyVisualScriptLogicProvider.SetHighlightLocal"/> applies it here
    /// alone: the server never hears of it (SetHighlight and SetAlphaHighlight would ask the server, which does not
    /// know the impostor).
    /// </summary>
    public sealed class BlockHighlight : IDisposable
    {
        const int THICKNESS = 3;
        const int NO_PULSE = -1;
        const int OFF = -1;
        const float OPACITY = 0.35f;
        // How often a multi-colour highlight takes its next colour.
        const int CYCLE_FRAMES = 6;
        // Frames between creating the impostor and highlighting it, so its render object exists by then.
        const int APPLY_DELAY_FRAMES = 2;
        const double HIDING_DISTANCE = 100000;

        static int _next;
        static readonly List<BlockHighlight> _on = new List<BlockHighlight>();

        // The highlighted grid's name; each grid gets its own, as closing a grid unregisters its name whichever grid
        // holds it now (MyEntities.RemoveName), so a reused name would be lost when the previous grid closes.
        readonly List<string> _names = new List<string>();
        readonly Color _color;
        readonly bool _selected;
        IMyCubeGrid _source;
        // Each highlighted grid: armor and fat blocks get one each (see Show).
        readonly List<IMyCubeGrid> _impostors = new List<IMyCubeGrid>();
        // The blocks Show made the impostors from.
        readonly HashSet<IMySlimBlock> _shown = new HashSet<IMySlimBlock>();
        // Whether the grid was given (Attach) rather than made: then it is not ours to move or close.
        bool _attached;
        int _applyIn;
        int _frames;
        bool _disposed;

        public BlockHighlight(Color color, bool selected = false)
        {
            _color = color;
            _selected = selected;
        }

        public bool IsShown => _impostors.Count > 0;

        /// <summary>
        /// Where the highlight is drawn, relative to the blocks: null over them, otherwise moved (and turned) by this
        /// transform of grid cells, for a selection a tool is placing elsewhere.
        /// </summary>
        public CellTransform? Transform { get; set; }

        /// <summary>Not seen for now, but kept: turning it off and on again would leak (see Recolor).</summary>
        public bool IsHidden { get; set; }

        /// <summary>
        /// Highlights <paramref name="blocks"/> of <paramref name="grid"/>, replacing what was highlighted; the same
        /// blocks already shown are kept as they are.
        /// </summary>
        public void Show(IMyCubeGrid grid, ICollection<IMySlimBlock> blocks)
        {
            // Each highlight turned on costs a handler the game never frees (see Recolor): an unchanged highlight is
            // not made again.
            if (IsShowing(grid, blocks))
                return;
            Clear();
            if (_disposed || grid == null || blocks.Count == 0)
                return;

            // Armor and fat blocks go on separate impostors. In a grid with fat blocks, the highlight pass draws the
            // armor's instanced cell models wrongly (slivers of each block), tested in game; on a grid of armor alone it
            // draws them whole.
            var armor = new List<MyObjectBuilder_CubeBlock>(blocks.Count);
            var fat = new List<MyObjectBuilder_CubeBlock>();
            foreach (var block in blocks)
                (block.FatBlock != null ? fat : armor).Add(GridBlocks.Capture(block));

            _source = grid;
            AddImpostor(grid, armor);
            AddImpostor(grid, fat);
            if (_impostors.Count == 0)
            {
                _source = null;
                return;
            }
            _shown.UnionWith(blocks);

            _applyIn = APPLY_DELAY_FRAMES;
        }

        bool IsShowing(IMyCubeGrid grid, ICollection<IMySlimBlock> blocks)
        {
            if (_disposed || _attached || grid == null || grid != _source || blocks.Count != _shown.Count)
                return false;
            foreach (var impostor in _impostors)
                if (impostor.MarkedForClose)
                    return false;
            foreach (var block in blocks)
                if (!_shown.Contains(block))
                    return false;
            return true;
        }

        /// <summary>
        /// Highlights client-only grids as they are (e.g. a preview's impostors), replacing what was highlighted. The
        /// grids stay their owner's: <see cref="Clear"/> only removes the highlight, and must be called before they
        /// are closed.
        /// </summary>
        public void Attach(IList<IMyCubeGrid> grids)
        {
            Clear();
            if (_disposed || grids.Count == 0)
                return;

            foreach (var grid in grids)
            {
                _impostors.Add(grid);
                Name(grid);
            }
            _source = grids[0];
            _attached = true;
            _applyIn = APPLY_DELAY_FRAMES;
        }

        void AddImpostor(IMyCubeGrid grid, List<MyObjectBuilder_CubeBlock> builders)
        {
            if (builders.Count == 0)
                return;
            var impostor = BlockPreview.CreateImpostor(grid, builders);
            if (impostor == null)
                return;

            // The copy itself is invisible: only its highlight shows, over the real blocks.
            var impostorBlocks = new List<IMySlimBlock>();
            impostor.GetBlocks(impostorBlocks);
            foreach (var block in impostorBlocks)
                BlockPreview.SetDithering(block, 1f);

            _impostors.Add(impostor);
            Name(impostor);
            impostor.WorldMatrix = WorldMatrix();
        }

        void Name(IMyCubeGrid grid)
        {
            string name = "BuildersToolkit_Highlight_" + _next++;
            _names.Add(name);
            grid.Name = name;
            MyAPIGateway.Entities.SetEntityName(grid, true);
        }

        /// <summary>
        /// Turns every highlight off for a world save: in a campaign the game saves the highlights that are on
        /// (MyHighlightSystem.SaveData), and ours, on impostors that are never saved, would stay in the world for
        /// good, impossible to turn off. <see cref="ResumeAll"/> turns back on those not cleared meanwhile.
        /// </summary>
        public static void SuspendAll()
        {
            foreach (var highlight in _on)
                highlight.TurnOff();
        }

        public static void ResumeAll()
        {
            foreach (var highlight in _on)
                highlight.Apply();
        }

        void TurnOff()
        {
            foreach (string name in _names)
                MyVisualScriptLogicProvider.SetHighlightLocal(name, OFF, NO_PULSE, _color);
        }

        public void Clear()
        {
            TurnOff();
            _on.Remove(this);
            if (!_attached)
                foreach (var impostor in _impostors)
                    impostor.Close();
            _names.Clear();
            _impostors.Clear();
            _shown.Clear();

            _attached = false;
            _source = null;
        }

        public void Update()
        {
            if (_source == null)
                return;
            if (_source.MarkedForClose || _source.Closed)
            {
                Clear();
                return;
            }

            if (!_attached)
            {
                MatrixD matrix = WorldMatrix();
                foreach (var impostor in _impostors)
                    impostor.WorldMatrix = matrix;
            }
            if (_applyIn > 0)
            {
                if (--_applyIn == 0)
                    Apply();
            }
            else if (_selected && UserSettings.Current.MultiColorHighlight && ++_frames % CYCLE_FRAMES == 0
                     && _on.Contains(this))
                Recolor(SelectionColors.Cycle());
        }

        // The source grid's matrix, moved by Transform: cell c sits at c * size, so the cell transform is linear in
        // grid space, with the rotation's images of X, Y, Z as the matrix's Right, Up and Backward rows.
        MatrixD WorldMatrix()
        {
            if (IsHidden)
            {
                MatrixD camera = MyAPIGateway.Session.Camera.WorldMatrix;
                return MatrixD.CreateTranslation(camera.Translation + camera.Backward * HIDING_DISTANCE);
            }
            if (!Transform.HasValue)
                return _source.WorldMatrix;
            CellTransform t = Transform.Value;
            var local = MatrixD.Identity;
            local.Right = new Vector3D(t.Rotation.X);
            local.Up = new Vector3D(t.Rotation.Y);
            local.Backward = new Vector3D(t.Rotation.Z);
            local.Translation = new Vector3D(t.Translation) * _source.GridSize;
            return local * _source.WorldMatrix;
        }

        void Apply()
        {
            Color color = CurrentColor();
            foreach (string name in _names)
                SetOn(name, color, NO_PULSE);
            if (!_on.Contains(this))
                _on.Add(this);
        }

        Color CurrentColor()
        {
            if (!_selected)
                return _color;
            return UserSettings.Current.MultiColorHighlight ? SelectionColors.Cycle() : SelectionColors.Selected;
        }

        // Turning a highlight on again in a new colour would add that colour to it in the renderer (MyHighlight keeps
        // a set of them, all drawn), so it is turned off first, in the same frame. Each off-on leaks an
        // ExclusiveHighlightAccepted handler in MyVisualScriptLogicProvider.SetHighlight, and every later highlight
        // call runs all of them: hence the opt-in setting, and the HighlightLeakFix plugin for development.
        // Each grid goes off and on before the next: the renderer refills freed entries last-in-first-out, so all off
        // then all on would swap their draw order every time, and an armor impostor drawn after an instanced (fat
        // block) one loses its shape to a renderer state bug (see HighlightLeakFix's InstancedHighlightPatch).
        void Recolor(Color color)
        {
            foreach (string name in _names)
            {
                MyVisualScriptLogicProvider.SetHighlightLocal(name, OFF, NO_PULSE, _color);
                SetOn(name, color, NO_PULSE);
            }
        }

        static void SetOn(string name, Color color, int pulse)
        {
            color.A = (byte)(OPACITY * 255f);
            MyVisualScriptLogicProvider.SetHighlightLocal(name, THICKNESS, pulse, color);
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            Clear();
            _disposed = true;
        }
    }
}
