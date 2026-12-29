using System.Collections.Generic;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Server.Jobs;
using Sandbox.Definitions;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;

namespace BuildersToolkit.Server.Editing
{
    /// <summary>
    /// The editor's text placement on the server: a symbol block for each of the text's characters. Cells already
    /// taken are left as they are (Keep Existing), or their blocks are replaced.
    /// </summary>
    public static class TextEdit
    {
        const string LABEL = "Text";

        /// <param name="cells">The text's characters and those of its copies in the symmetry mirrors.</param>
        /// <param name="blocks">The block of each character of the text.</param>
        public static IEnumerable<JobStep> Run(JobContext context, IMyCubeGrid grid, BoundingBoxI[] regions,
            List<TextCell> cells, Dictionary<char, MyCubeBlockDefinition> blocks, Vector3 colorMaskHsv,
            MyStringHash skin, long identity, bool keepExisting)
        {
            var builders = new List<MyObjectBuilder_CubeBlock>(cells.Count);
            var overridden = new HashSet<IMySlimBlock>();
            int skipped = 0;
            foreach (TextCell cell in cells)
            {
                IMySlimBlock existing = grid.GetCubeBlock(cell.Cell);
                if (existing != null && keepExisting)
                {
                    skipped++;
                    continue;
                }
                if (existing != null)
                    overridden.Add(existing);
                MyObjectBuilder_CubeBlock builder = CellBuild.Builder(blocks[cell.Character], cell.Cell, cell.Orientation,
                    colorMaskHsv, skin, identity);
                if (builder == null)
                {
                    context.Outcome = JobOutcome.Failed("The block could not be placed");
                    yield break;
                }
                builders.Add(builder);
            }
            if (builders.Count == 0)
            {
                context.Outcome = JobOutcome.Nothing("Nothing to build: the text's space is taken");
                yield break;
            }

            foreach (var step in CellBuild.Run(context, grid, LABEL, regions, builders,
                         overridden, skipped))
                yield return step;
        }
    }
}
