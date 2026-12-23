using System;
using System.Collections.Generic;
using System.Diagnostics;
using Adk.Utils;
using BuildersToolkit.Server.Editing;
using ParallelTasks;
using Sandbox.ModAPI;
using VRage.Utils;

namespace BuildersToolkit.Server.Jobs
{
    /// <summary>
    /// Runs the players' jobs one at a time, a few milliseconds of main-thread work per tick, so a big edit spreads
    /// over frames instead of freezing the game (and the client shows its waiting wheel, even offline).
    /// </summary>
    public static class JobRunner
    {
        const double BUDGET_MS = 4.0;
        const int MAX_QUEUED_PER_PLAYER = 4;

        // Well inside the client's timeout (JobClient), so a long job or a long queue is not given up on.
        static readonly TimeSpan StillWorkingEvery = TimeSpan.FromSeconds(10);

        sealed class QueuedJob
        {
            public ulong Sender;
            public string RequestId;
            public bool IsUndo;
            public JobContext Context;
            public Func<JobContext, IEnumerable<JobStep>> Start;
            public IEnumerator<JobStep> Steps;
            public Task Background;
            public bool HasBackground;
        }

        static readonly Queue<QueuedJob> Queue = new Queue<QueuedJob>();
        static readonly Stopwatch Clock = new Stopwatch();
        static QueuedJob _current;
        static DateTime _lastStillWorking;

        /// <summary>A job ended: answer its sender.</summary>
        public static event Action<ulong, string, bool, JobOutcome> Finished;

        /// <summary>Every few seconds, for each job running or waiting: tell its sender it is not lost.</summary>
        public static event Action<ulong, string> StillWorking;

        /// <summary>A job of more than one step went on to the next: tell its sender (step, steps).</summary>
        public static event Action<ulong, string, int, int> Stepped;

        public static bool IsBusy => _current != null || Queue.Count > 0;

        /// <returns>False when the player already has too many jobs waiting.</returns>
        public static bool Enqueue(ulong sender, string requestId, bool isUndo, UndoHistory history,
            Func<JobContext, IEnumerable<JobStep>> job)
        {
            int queued = _current != null && _current.Sender == sender ? 1 : 0;
            foreach (var waiting in Queue)
                if (waiting.Sender == sender)
                    queued++;
            if (queued >= MAX_QUEUED_PER_PLAYER)
                return false;

            Queue.Enqueue(new QueuedJob
            {
                Sender = sender, RequestId = requestId, IsUndo = isUndo,
                Context = new JobContext { History = history }, Start = job
            });
            return true;
        }

        public static void Clear()
        {
            Queue.Clear();
            _current = null;
            Finished = null;
            StillWorking = null;
            Stepped = null;
        }

        public static void Update()
        {
            ReportStillWorking();
            Clock.Restart();
            while (Clock.Elapsed.TotalMilliseconds < BUDGET_MS)
            {
                if (_current == null)
                {
                    if (Queue.Count == 0)
                        return;
                    _current = Queue.Dequeue();
                }

                QueuedJob running = _current;
                bool goesOn = Step(running);
                ReportStep(running);
                if (!goesOn)
                    return;
            }
        }

        static void ReportStep(QueuedJob job)
        {
            JobContext context = job.Context;
            if (!context.StepChanged)
                return;
            context.StepChanged = false;
            var stepped = Stepped;
            if (stepped != null && context.StepCount > 1)
                stepped(job.Sender, job.RequestId, context.CurrentStep, context.StepCount);
        }

        static void ReportStillWorking()
        {
            DateTime now = MyAPIGateway.Session.GameDateTime;
            if (!IsBusy)
            {
                _lastStillWorking = now;
                return;
            }
            if (now - _lastStillWorking < StillWorkingEvery)
                return;
            _lastStillWorking = now;
            var stillWorking = StillWorking;
            if (stillWorking == null)
                return;
            if (_current != null)
                stillWorking(_current.Sender, _current.RequestId);
            foreach (var waiting in Queue)
                stillWorking(waiting.Sender, waiting.RequestId);
        }

        // False when the job waits on its worker thread.
        static bool Step(QueuedJob job)
        {
            try
            {
                if (job.HasBackground)
                {
                    if (!job.Background.IsComplete)
                        return false;
                    job.HasBackground = false;
                    if (job.Background.Exceptions != null && job.Background.Exceptions.Length > 0)
                        throw job.Background.Exceptions[0];
                }

                if (job.Steps == null)
                    job.Steps = job.Start(job.Context).GetEnumerator();

                if (job.Steps.MoveNext())
                {
                    JobStep step = job.Steps.Current;
                    if (step.Background != null)
                    {
                        job.Background = MyAPIGateway.Parallel.Start(step.Background);
                        job.HasBackground = true;
                    }

                    return true;
                }
            }
            catch (Exception e)
            {
                LogHelper.Log(MyLogSeverity.Warning,"BuildersToolkit: job from " + job.Sender + " failed: " + e);
                job.Context.Outcome = JobOutcome.Failed("The edit failed on the server");
            }

            End(job);
            return true;
        }

        static void End(QueuedJob job)
        {
            if (job.Steps != null)
                job.Steps.Dispose();
            _current = null;
            var finished = Finished;
            if (finished != null)
                finished(job.Sender, job.RequestId, job.IsUndo, job.Context.Outcome);
        }
    }
}
