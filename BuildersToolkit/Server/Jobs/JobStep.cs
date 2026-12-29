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

        /// <summary>The player was warned that the blocks with no surface to attach to are left out.</summary>
        public bool LeaveUnsupported;

        /// <summary>The step the job is on and how many it takes, from 1; none told while 0.</summary>
        public int CurrentStep { get; private set; }

        public int StepCount { get; private set; }

        /// <summary>Whether the step changed since the runner last told the player.</summary>
        public bool StepChanged;

        /// <summary>A long job tells the player how far it is: step <paramref name="step"/> of <paramref name="steps"/>.</summary>
        public void Step(int step, int steps)
        {
            step = Math.Max(1, Math.Min(step, steps));
            if (step == CurrentStep && steps == StepCount)
                return;
            CurrentStep = step;
            StepCount = steps;
            StepChanged = true;
        }
    }
}
