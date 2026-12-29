using System.Collections.Generic;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Server.Jobs;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ObjectBuilders;
using VRageMath;

namespace BuildersToolkit.Server.Editing
{
    /// <summary>One block placed whole in a grid, touching it or not (the Angel build mode).</summary>
    public static class PlaceBlockEdit
    {
        const string LABEL = "Place";

        public static IEnumerable<JobStep> Run(JobContext context, IMyCubeGrid grid, MyCubeBlockDefinition definition,
            Vector3I min, MyBlockOrientation orientation, Vector3 colorMaskHsv, long identity, IMySlimBlock source)
        {
            Vector3I max = BlockFootprint.Max(min, orientation, definition);
            if (!GridBlocks.IsFree(grid, min, max, null))
            {
                RemoveSource(source);
                context.Outcome = JobOutcome.Nothing("Something is in the way");
                yield break;
            }

            var support = new SurfaceSupport();
            support.Add(definition, min, orientation);
            support.Begin(grid, IsLive(source) ? new[] { source } : null);
            Vector3I cell;
            if (support.Count > 0 && !support.IsSupported(0, out cell))
            {
                RemoveSource(source);
                context.Outcome = JobOutcome.Failed(SurfaceSupport.Reason(1));
                yield break;
            }

            foreach (var step in context.History.Snapshot(grid, LABEL, new[] { new BoundingBoxI(min, max) }))
                yield return step;
            yield return JobStep.InBackground(context.History.OffloadOld);

            // The vanilla block, as the game built it (paint and the skin it let the player use), or a new one.
            MyObjectBuilder_CubeBlock builder;
            if (IsLive(source))
            {
                builder = source.GetObjectBuilder(true);
                builder.EntityId = 0;
            }
            else
            {
                builder = MyObjectBuilderSerializer.CreateNewObject(definition.Id) as MyObjectBuilder_CubeBlock;
                if (builder != null)
                {
                    builder.ColorMaskHSV = colorMaskHsv;
                    builder.Owner = identity;
                    builder.BuiltBy = identity;
                    builder.ShareMode = MyOwnershipShareModeEnum.Faction;
                }
            }
            if (builder == null || grid.Closed)
            {
                RemoveSource(source);
                context.Outcome = JobOutcome.Failed("The block could not be placed");
                yield break;
            }
            builder.Min = min;
            builder.BlockOrientation = orientation;
            builder.IntegrityPercent = 1f;
            builder.BuildPercent = 1f;
            RemoveSource(source);
            context.Outcome = GridSync.AddBlock(grid, builder) != null
                ? JobOutcome.Done()
                : JobOutcome.Failed("The block could not be placed");
        }

        static bool IsLive(IMySlimBlock block)
        {
            return block != null && !block.CubeGrid.MarkedForClose && block.CubeGrid.GetCubeBlock(block.Position) == block;
        }

        // A grid of that block alone (the placer's new grid) is closed; otherwise the block is removed, which the
        // game sends on to the clients.
        static void RemoveSource(IMySlimBlock source)
        {
            if (!IsLive(source))
                return;
            IMyCubeGrid grid = source.CubeGrid;
            if (((MyCubeGrid)grid).BlocksCount == 1)
                grid.Close();
            else
                grid.RemoveBlock(source, true);
        }
    }
}
