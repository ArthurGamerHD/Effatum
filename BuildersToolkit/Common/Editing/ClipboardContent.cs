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
    /// With Copy Empty (Axiom's Copy Air), the selection's empty cells are copied too: a paste clears the blocks they
    /// land on, as the placement tools' empty cells do.
    /// </summary>
    public sealed class ClipboardContent
    {
        public readonly MyCubeSize GridSize;

        /// <summary>The selection's bounds, from (0, 0, 0).</summary>
        public readonly BoundingBoxI Box;

        public readonly List<SourceBlock> Blocks = new List<SourceBlock>();

        /// <summary>The selection's boxes, relative to <see cref="Box"/>'s origin, as <see cref="Box"/>.</summary>
        public readonly List<BoundingBoxI> Regions = new List<BoundingBoxI>();

        /// <summary>The selection's empty cells were copied too.</summary>
        public readonly bool HasAir;

        // The cells a block of the source took when copied, whether it was copied or reached out of the selection:
        // only the others are air.
        readonly HashSet<Vector3I> _filled = new HashSet<Vector3I>();

        ClipboardContent(MyCubeSize gridSize, Vector3I size, bool hasAir)
        {
            GridSize = gridSize;
            Box = new BoundingBoxI(Vector3I.Zero, size - Vector3I.One);
            HasAir = hasAir;
        }

        public static ClipboardContent Capture(IMyCubeGrid grid, BoundingBoxI selection)
        {
            return Capture(grid, new[] { selection }, false);
        }

        /// <param name="regions">The selection's boxes, which may touch but not overlap.</param>
        /// <param name="copyAir">Copy the selection's empty cells too.</param>
        /// <param name="taken">Gets the grid's blocks the copy took, when given.</param>
        public static ClipboardContent Capture(IMyCubeGrid grid, IList<BoundingBoxI> regions, bool copyAir,
            List<IMySlimBlock> taken = null)
        {
            BoundingBoxI bounds = Bounds(regions);
            var content = new ClipboardContent(grid.GridSizeEnum, bounds.Max - bounds.Min + Vector3I.One, copyAir);
            foreach (BoundingBoxI region in regions)
                content.Regions.Add(new BoundingBoxI(region.Min - bounds.Min, region.Max - bounds.Min));
            var blocks = new List<IMySlimBlock>();
            GridBlocks.GetIntersecting(grid, regions, blocks);
            foreach (var block in blocks)
            {
                if (IsInside(block, regions))
                {
                    content.Blocks.Add(Rebased(SourceBlock.Capture(block), bounds.Min));
                    taken?.Add(block);
                }
                if (!copyAir)
                    continue;
                Vector3I min = Vector3I.Max(block.Min, bounds.Min);
                Vector3I max = Vector3I.Min(block.Max, bounds.Max);
                for (int x = min.X; x <= max.X; x++)
                for (int y = min.Y; y <= max.Y; y++)
                for (int z = min.Z; z <= max.Z; z++)
                    content._filled.Add(new Vector3I(x, y, z) - bounds.Min);
            }
            return content;
        }

        public static BoundingBoxI Bounds(IList<BoundingBoxI> regions)
        {
            BoundingBoxI bounds = regions[0];
            for (int i = 1; i < regions.Count; i++)
                bounds = new BoundingBoxI(Vector3I.Min(bounds.Min, regions[i].Min), Vector3I.Max(bounds.Max, regions[i].Max));
            return bounds;
        }

        static bool IsInside(IMySlimBlock block, IList<BoundingBoxI> regions)
        {
            if (regions.Count == 1)
                return regions[0].Contains(block.Min) == ContainmentType.Contains &&
                       regions[0].Contains(block.Max) == ContainmentType.Contains;
            for (int x = block.Min.X; x <= block.Max.X; x++)
            for (int y = block.Min.Y; y <= block.Max.Y; y++)
            for (int z = block.Min.Z; z <= block.Max.Z; z++)
                if (!InAny(regions, new Vector3I(x, y, z)))
                    return false;
            return true;
        }

        static bool InAny(IList<BoundingBoxI> regions, Vector3I cell)
        {
            foreach (BoundingBoxI region in regions)
                if (region.Contains(cell) == ContainmentType.Contains)
                    return true;
            return false;
        }

        /// <summary>Whether the copy's <paramref name="cell"/> (from <see cref="Box"/>'s origin) is copied air.</summary>
        public bool IsAir(Vector3I cell)
        {
            return HasAir && !_filled.Contains(cell) && InAny(Regions, cell);
        }

        /// <summary>
        /// Adds the blocks of <paramref name="grid"/> that a paste by <paramref name="placement"/> lands air on: those
        /// with a cell where the copy has air. Nothing without <see cref="HasAir"/>.
        /// </summary>
        public void GetClearedByAir(IMyCubeGrid grid, CellTransform placement, ICollection<IMySlimBlock> result)
        {
            if (!HasAir)
                return;
            var destinations = new List<BoundingBoxI>(Regions.Count);
            foreach (BoundingBoxI region in Regions)
                destinations.Add(placement.Transform(region.Min, region.Max));
            var blocks = new List<IMySlimBlock>();
            GridBlocks.GetIntersecting(grid, destinations, blocks);
            foreach (var block in blocks)
                if (LandsOnAir(block, placement))
                    result.Add(block);
        }

        bool LandsOnAir(IMySlimBlock block, CellTransform placement)
        {
            for (int x = block.Min.X; x <= block.Max.X; x++)
            for (int y = block.Min.Y; y <= block.Max.Y; y++)
            for (int z = block.Min.Z; z <= block.Max.Z; z++)
                if (IsAir(placement.InverseTransform(new Vector3I(x, y, z))))
                    return true;
            return false;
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
