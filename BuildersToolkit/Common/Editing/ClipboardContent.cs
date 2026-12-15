using System.Collections.Generic;
using BuildersToolkit.Common.Grids;
using Sandbox.Common.ObjectBuilders;
using VRage.Game;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Common.Editing
{
    /// <summary>
    /// The blocks a Ctrl+C took: those lying entirely inside the selection, read at that moment and kept relative to
    /// the selection's lowest corner, so they paste the same on any grid of their size, whatever happened since to
    /// the grid they came from. The server keeps one per player for the pastes; the client its own, for the preview.
    /// </summary>
    public sealed class ClipboardContent
    {
        public readonly MyCubeSize GridSize;

        /// <summary>The selection's cells, from (0, 0, 0).</summary>
        public readonly BoundingBoxI Box;

        public readonly List<SourceBlock> Blocks = new List<SourceBlock>();

        ClipboardContent(MyCubeSize gridSize, Vector3I size)
        {
            GridSize = gridSize;
            Box = new BoundingBoxI(Vector3I.Zero, size - Vector3I.One);
        }

        public static ClipboardContent Capture(IMyCubeGrid grid, BoundingBoxI selection)
        {
            var content = new ClipboardContent(grid.GridSizeEnum, selection.Max - selection.Min + Vector3I.One);
            var blocks = new List<IMySlimBlock>();
            GridBlocks.GetContained(grid, selection, blocks);
            foreach (var block in blocks)
                content.Blocks.Add(Rebased(SourceBlock.Capture(block), selection.Min));
            return content;
        }

        /// <summary>Puts the box's lowest corner at <paramref name="anchor"/>, turned or flipped by <paramref name="rotation"/>.</summary>
        public CellTransform Placement(GridRotation rotation, Vector3I anchor)
        {
            return CellTransform.About(rotation, Box, anchor);
        }

        // The block no longer belongs to its grid: a paste builds it from the builder alone. Joints to grids that were
        // not copied are dropped, so a pasted rotor or hinge does not reach for the original's top.
        static SourceBlock Rebased(SourceBlock block, Vector3I origin)
        {
            block.Block = null;
            block.Min -= origin;
            block.Max -= origin;
            var joint = block.Builder as MyObjectBuilder_MechanicalConnectionBlock;
            if (joint != null)
                joint.TopBlockId = null;
            var top = block.Builder as MyObjectBuilder_AttachableTopBlockBase;
            if (top != null)
                top.ParentEntityId = 0;
            return block;
        }
    }
}
