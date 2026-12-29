using System;
using System.Collections.Generic;
using BuildersToolkit.Common.Grids;
using VRage.Game;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Client.Editing
{
    /// <summary>
    /// The impostors of a floating placement's copies in the grid's symmetry mirrors, a <see cref="BlockPreview"/> for
    /// each: every copy moves its own way as the placement moves.
    /// </summary>
    sealed class MirrorPreview : IDisposable
    {
        readonly List<BlockPreview> _previews = new List<BlockPreview>();
        readonly List<CellTransform> _mirrors = new List<CellTransform>();
        readonly List<CellTransform> _found = new List<CellTransform>();
        List<CellTransform> _shown = new List<CellTransform>();
        readonly List<SourceBlock> _pasted = new List<SourceBlock>();
        MirroredText _text;

        /// <summary>The mirrors to place in, as <see cref="Sync"/> last found them.</summary>
        public List<CellTransform> Mirrors => _mirrors;

        public bool IsLoading
        {
            get
            {
                foreach (BlockPreview preview in _previews)
                    if (preview.IsLoading)
                        return true;
                return false;
            }
        }

        /// <summary>Finds the grid's mirrors again; true when they changed, and the copies are to be shown anew.</summary>
        public bool Sync(IMyCubeGrid grid)
        {
            LocalSymmetry.GetMirrors(grid, _found);
            bool same = _found.Count == _mirrors.Count;
            for (int i = 0; same && i < _found.Count; i++)
                same = _found[i].Translation == _mirrors[i].Translation &&
                       _found[i].Rotation.X == _mirrors[i].Rotation.X &&
                       _found[i].Rotation.Y == _mirrors[i].Rotation.Y &&
                       _found[i].Rotation.Z == _mirrors[i].Rotation.Z;
            if (same)
                return false;
            _mirrors.Clear();
            _mirrors.AddRange(_found);
            return true;
        }

        /// <summary>The blocks' copies in each mirror; touches no grid, so a worker thread may call it.</summary>
        public static List<List<MyObjectBuilder_CubeBlock>> Copies(List<MyObjectBuilder_CubeBlock> blocks,
            List<CellTransform> mirrors)
        {
            if (mirrors.Count == 0)
                return new List<List<MyObjectBuilder_CubeBlock>>();
            return Copies(blocks.ConvertAll(SourceBlock.From), mirrors, null);
        }

        static List<List<MyObjectBuilder_CubeBlock>> Copies(List<SourceBlock> blocks, List<CellTransform> mirrors,
            MirroredText text)
        {
            var copies = new List<List<MyObjectBuilder_CubeBlock>>(mirrors.Count);
            foreach (CellTransform mirror in mirrors)
            {
                var copy = new List<MyObjectBuilder_CubeBlock>(blocks.Count);
                foreach (SourceBlock block in blocks)
                    copy.Add(BlockTransform.Apply(block, mirror, true, text));
                copies.Add(copy);
            }
            return copies;
        }

        /// <summary>Shows a paste's copies in every mirror, with its texts kept readable.</summary>
        public void ShowPaste(IMyCubeGrid grid, List<MyObjectBuilder_CubeBlock> blocks)
        {
            _pasted.Clear();
            _text = null;
            if (_mirrors.Count > 0)
            {
                _pasted.AddRange(blocks.ConvertAll(SourceBlock.From));
                _text = MirroredText.Of(_pasted);
            }
            Show(grid, _mirrors, Copies(_pasted, _mirrors, _text));
        }

        /// <summary>Adds the grid's blocks in the way of the paste's copies.</summary>
        /// <param name="offset">As <see cref="SetOffset"/>.</param>
        public void GetPasteObstacles(IMyCubeGrid grid, Vector3I offset, HashSet<IMySlimBlock> obstacles)
        {
            if (_text == null)
                return;
            foreach (CellTransform mirror in _shown)
            {
                Vector3I moved = mirror.Rotation.Transform(offset);
                foreach (SourceBlock block in _pasted)
                {
                    BoundingBoxI cells = _text.Place(mirror, block.Min, block.Max);
                    GridBlocks.GetObstacles(grid, cells.Min + moved, cells.Max + moved, null, obstacles);
                }
            }
        }

        /// <param name="copies">The copy to show in each of <paramref name="mirrors"/>; an empty one shows nothing.</param>
        public void Show(IMyCubeGrid grid, List<CellTransform> mirrors, List<List<MyObjectBuilder_CubeBlock>> copies)
        {
            Clear();
            _shown = new List<CellTransform>(mirrors);
            while (_previews.Count < copies.Count)
                _previews.Add(new BlockPreview());
            for (int i = 0; i < copies.Count; i++)
                if (copies[i].Count > 0)
                    _previews[i].Show(grid, copies[i], null);
        }

        /// <summary>How far the placement itself has moved since it was shown.</summary>
        public void SetOffset(Vector3I offset)
        {
            for (int i = 0; i < _shown.Count && i < _previews.Count; i++)
                _previews[i].Offset = _shown[i].Rotation.Transform(offset);
        }

        public void Update()
        {
            foreach (BlockPreview preview in _previews)
                preview.Update();
        }

        public void CancelLoading()
        {
            foreach (BlockPreview preview in _previews)
                preview.CancelLoading();
        }

        public void Clear()
        {
            foreach (BlockPreview preview in _previews)
                preview.Clear();
        }

        public void Dispose()
        {
            foreach (BlockPreview preview in _previews)
                preview.Dispose();
            _previews.Clear();
        }
    }
}
