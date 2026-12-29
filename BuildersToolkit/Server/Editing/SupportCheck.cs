using System.Collections.Generic;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Server.Jobs;
using Sandbox.Definitions;
using VRage.Game;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Server.Editing
{
    /// <summary>
    /// Finds a job's new blocks with no surface to attach to, before it changes the grid. The player is asked first
    /// (<see cref="JobOutcome.Asks"/>); the job sent again with their consent goes on without those blocks.
    /// </summary>
    sealed class SupportCheck
    {
        const string REMOVED = " will be removed if you continue.";
        const string KEPT = " will be left out if you continue, and what stands there now stays.";

        readonly HashSet<Vector3I> _leftOut = new HashSet<Vector3I>(Vector3I.Comparer);

        /// <summary>The job ends here; its outcome says why.</summary>
        internal bool Stops { get; private set; }

        internal bool LeavesOut(MyObjectBuilder_CubeBlock builder)
        {
            return _leftOut.Contains(builder.Min);
        }

        internal IEnumerable<JobStep> Run(JobContext context, IMyCubeGrid grid,
            List<MyObjectBuilder_CubeBlock> builders, ICollection<IMySlimBlock> removed, bool replaces = false)
        {
            var support = new SurfaceSupport();
            yield return JobStep.InBackground(() => support.Add(builders));
            support.Begin(grid, removed);
            for (int i = 0; i < support.Count; i++)
            {
                Vector3I min;
                if (!support.IsSupported(i, out min))
                    _leftOut.Add(min);
                yield return JobStep.Next;
            }

            int count = _leftOut.Count;
            if (count == 0)
                yield break;
            if (count == builders.Count)
            {
                Stops = true;
                context.Outcome = JobOutcome.Failed(SurfaceSupport.Reason(count));
            }
            else if (!context.LeaveUnsupported)
            {
                Stops = true;
                context.Outcome = JobOutcome.Ask(SurfaceSupport.Reason(count) + ". " +
                                                (count == 1 ? "This block" : "These blocks") +
                                                (replaces ? KEPT : REMOVED));
            }
        }

        // Drops the blocks left out, and spares the blocks only they would have replaced.
        internal void LeaveOut(IMyCubeGrid grid, List<MyObjectBuilder_CubeBlock> builders, List<string[]> groups,
            HashSet<IMySlimBlock> overridden)
        {
            if (_leftOut.Count == 0)
                return;
            var spared = new HashSet<IMySlimBlock>();
            var needed = new HashSet<IMySlimBlock>();
            int kept = 0;
            for (int i = 0; i < builders.Count; i++)
            {
                MyObjectBuilder_CubeBlock builder = builders[i];
                bool leftOut = LeavesOut(builder);
                MyCubeBlockDefinition definition;
                if (overridden != null &&
                    MyDefinitionManager.Static.TryGetCubeBlockDefinition(builder.GetId(), out definition))
                    GridBlocks.GetObstacles(grid, builder.Min, BlockFootprint.Max(builder.Min,
                        new MyBlockOrientation(builder.BlockOrientation.Forward, builder.BlockOrientation.Up),
                        definition), null, leftOut ? spared : needed);
                if (leftOut)
                    continue;
                builders[kept] = builder;
                if (groups != null)
                    groups[kept] = groups[i];
                kept++;
            }
            builders.RemoveRange(kept, builders.Count - kept);
            if (groups != null)
                groups.RemoveRange(kept, groups.Count - kept);
            if (overridden == null)
                return;
            spared.ExceptWith(needed);
            overridden.ExceptWith(spared);
        }
    }
}
