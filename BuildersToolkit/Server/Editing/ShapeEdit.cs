using System.Collections.Generic;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Server.Jobs;
using Sandbox.Definitions;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;

namespace BuildersToolkit.Server.Editing
{
    /// <summary>
    /// The editor's shape placement on the server: each of the shape's cells gets one block, smoothed edges an armor
    /// piece of the block's family turned to fit. Cells already taken are left as they are (Keep Existing), or their
    /// blocks are replaced, as a paste does.
    /// </summary>
    public static class ShapeEdit
    {
        const string LABEL = "Shape";

        public static IEnumerable<JobStep> Run(JobContext context, IMyCubeGrid grid, ShapeSpec spec,
            MyCubeBlockDefinition definition, Dictionary<MyCubeTopology, MyCubeBlockDefinition> family,
            MyCubeBlockDefinition column, Vector3 colorMaskHsv, MyStringHash skin, long identity, bool keepExisting,
            bool useSymmetry)
        {
            var blocks = new List<ShapeBlock>();
            List<ArmorPiece> pieces = ArmorShapes.Pieces(family.Keys);
            ShapeExtras extras = ArmorFamily.Extras(family);
            if (column == null)
                extras &= ~ShapeExtras.Columns;
            yield return JobStep.InBackground(() => ShapeCells.GetBlocks(spec, pieces, blocks, null, null, extras));
            var mirrors = new List<CellTransform>();
            GridSymmetry.GetMirrors(grid, useSymmetry, mirrors);
            long most = (long)blocks.Count * (mirrors.Count + 1);
            if (most > EditLimits.MAX_BLOCKS)
            {
                context.Outcome = JobOutcome.Failed("The shape has " + most + " blocks" +
                                                    (mirrors.Count > 0 ? " with its mirrors" : "") + ", more than " +
                                                    EditLimits.MAX_BLOCKS + " at once");
                yield break;
            }

            var shaped = new List<MyObjectBuilder_CubeBlock>((int)most);
            foreach (ShapeBlock block in blocks)
            {
                MyCubeBlockDefinition piece;
                if (block.Column)
                    piece = column;
                else if (!family.TryGetValue(block.Topology, out piece))
                    piece = definition;
                MyObjectBuilder_CubeBlock builder =
                    CellBuild.Builder(piece, block.Cell, block.Orientation, colorMaskHsv, skin, identity);
                if (builder == null)
                {
                    context.Outcome = JobOutcome.Failed("The block could not be placed");
                    yield break;
                }
                shaped.Add(builder);
            }
            // Where the shape crosses a plane its own block stands, not the mirrored one.
            if (mirrors.Count > 0)
                yield return JobStep.InBackground(() =>
                {
                    int count = shaped.Count;
                    var claimed = new HashSet<Vector3I>(Vector3I.Comparer);
                    foreach (MyObjectBuilder_CubeBlock builder in shaped)
                        claimed.Add(builder.Min);
                    foreach (CellTransform mirror in mirrors)
                        for (int i = 0; i < count; i++)
                            if (claimed.Add(mirror.Transform(shaped[i].Min)))
                                shaped.Add(BlockTransform.Mirrored(shaped[i], mirror));
                });

            var builders = new List<MyObjectBuilder_CubeBlock>(shaped.Count);
            var overridden = new HashSet<IMySlimBlock>();
            foreach (MyObjectBuilder_CubeBlock builder in shaped)
            {
                IMySlimBlock existing = grid.GetCubeBlock(builder.Min);
                if (existing != null && keepExisting)
                    continue;
                if (existing != null)
                    overridden.Add(existing);
                builders.Add(builder);
            }
            int skipped = shaped.Count - builders.Count;
            if (builders.Count == 0)
            {
                context.Outcome = JobOutcome.Nothing("Nothing to build: the shape's space is taken");
                yield break;
            }

            foreach (var step in CellBuild.Run(context, grid, LABEL,
                         GridSymmetry.Regions(ShapeCells.Bounds(spec), mirrors), builders, overridden, skipped))
                yield return step;
        }
    }
}
