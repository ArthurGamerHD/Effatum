using System;
using BuildersToolkit.Server.Editing;

namespace BuildersToolkit.Server.Jobs
{
    /// <summary>
    /// What a running job yields: a checkpoint after one piece of main-thread work (the runner may continue next
    /// tick), or work for a worker thread, which must not touch the game (grids, entities): the job resumes once it
    /// is done.
    /// </summary>
    public struct JobStep
    {
        public Action Background;

        public static readonly JobStep Next = new JobStep();

        public static JobStep InBackground(Action work)
        {
            return new JobStep { Background = work };
        }
    }

    public sealed class JobContext
    {
        public UndoHistory History;
        public JobOutcome Outcome;
    }
}
