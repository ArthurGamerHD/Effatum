using System;
using System.Collections.Generic;
using BuildersToolkit.Client.Hud;
using BuildersToolkit.Common.Networking;
using Generated;
using Sandbox.ModAPI;
using VRage.Game;

namespace BuildersToolkit.Client.Networking
{
    /// <summary>
    /// Sends the tools' jobs to the server, which edits the grids, and shows its answers. The same path runs offline:
    /// the game loops the messages back.
    /// </summary>
    public static class JobClient
    {
        // Answers are matched to the jobs this client sent; anything else is dropped.
        static readonly Dictionary<string, PendingJob> Pending = new Dictionary<string, PendingJob>();

        // Offline the answer is immediate: the wheel shows only for a wait the player can notice.
        static readonly TimeSpan ShowWaitingAfter = TimeSpan.FromMilliseconds(250);

        // The server reports a job still working every 10 seconds (JobRunner): three reports missed.
        static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

        struct PendingJob
        {
            public Action<JobResultPacket> OnResult;
            // Sent again when the server asks (JobResultPacket.Asks) and the player says yes.
            public Action Confirm;
            public bool ShowsSuccess;
            public DateTime Sent;
            public DateTime Heard;
            public int Step;
            public int Steps;
        }

        /// <summary>How far a long job sent from here has gone, as the server last said ("Running job 2/9"), or null.</summary>
        public static string Progress
        {
            get
            {
                foreach (var job in Pending.Values)
                    if (job.Steps > 1)
                        return "Running job " + job.Step + "/" + job.Steps;
                return null;
            }
        }

        public static bool IsWaiting
        {
            get
            {
                DateTime now = MyAPIGateway.Session.GameDateTime;
                foreach (var job in Pending.Values)
                    if (now - job.Sent >= ShowWaitingAfter)
                        return true;
                return false;
            }
        }

        /// <summary>Each frame: a job the server never answered fails, so the tool waiting on it carries on.</summary>
        public static void Update()
        {
            if (Pending.Count == 0)
                return;
            DateTime now = MyAPIGateway.Session.GameDateTime;
            List<string> expired = null;
            foreach (var pair in Pending)
                if (now - pair.Value.Heard > Timeout)
                    (expired ?? (expired = new List<string>())).Add(pair.Key);
            if (expired == null)
                return;

            foreach (string id in expired)
                Complete(new JobResultPacket
                {
                    RequestId = id, Message = "The server did not answer", IsError = true, UndoCount = UndoCount,
                    RedoCount = RedoCount
                });
        }

        /// <summary>Edits the server can still undo for this player.</summary>
        public static int UndoCount { get; private set; }

        /// <summary>Undos the server can still redo for this player; a new edit clears them.</summary>
        public static int RedoCount { get; private set; }

        /// <summary>An undo changed a grid: tools drop state that referred to its blocks.</summary>
        public static event Action Undone;

        /// <param name="onResult">Called with the server's answer, after its message is shown.</param>
        /// <param name="showsSuccess">
        /// The caller shows the message of a job that went through without error itself; errors are still notified.
        /// </param>
        public static void Send<T>(T job, Action<JobResultPacket> onResult = null, bool showsSuccess = false)
            where T : NetworkPackage, IJobPacket
        {
            job.RequestId = Expect(onResult, showsSuccess);
            var build = job as IBuildJobPacket;
            if (build != null)
            {
                PendingJob pending = Pending[job.RequestId];
                pending.Confirm = () =>
                {
                    build.LeaveUnsupported = true;
                    Send(job, onResult, showsSuccess);
                };
                Pending[job.RequestId] = pending;
            }
            Transmit(job);
        }

        /// <summary>Jobs sent and not answered yet.</summary>
        public static int PendingCount => Pending.Count;

        /// <summary>A message to the server that is not a job: no answer is expected.</summary>
        public static void Notify(NetworkPackage message)
        {
            Transmit(message);
        }

        public static void Undo()
        {
            Send(new UndoJobPacket());
        }

        public static void Redo()
        {
            Send(new UndoJobPacket { Redo = true });
        }

        public static void Unload()
        {
            Undone = null;
            UndoCount = 0;
            RedoCount = 0;
            Pending.Clear();
        }

        // Registered before the job is sent: offline, the answer arrives before Transmit returns.
        static string Expect(Action<JobResultPacket> onResult, bool showsSuccess = false)
        {
            string id = Guid.NewGuid().ToString("N");
            DateTime now = MyAPIGateway.Session.GameDateTime;
            Pending[id] = new PendingJob { OnResult = onResult, ShowsSuccess = showsSuccess, Sent = now, Heard = now };
            return id;
        }

        // sendToSender: offline and on a listen host the local player is the server, whose own messages are dropped
        // without it.
        static void Transmit(NetworkPackage job)
        {
            NetworkManager.Instance.TransmitToServer(job, false, true);
        }

        [NetworkCallback(typeof(JobResultPacket), NetworkCallbackFilter.FromServer | NetworkCallbackFilter.IsClient)]
        internal static void OnResult(ReceivedPacketEventArgs args)
        {
            Complete(args.UnWrap<JobResultPacket>());
        }

        [NetworkCallback(typeof(JobStillWorkingPacket), NetworkCallbackFilter.FromServer | NetworkCallbackFilter.IsClient)]
        internal static void OnStillWorking(ReceivedPacketEventArgs args)
        {
            var report = args.UnWrap<JobStillWorkingPacket>();
            PendingJob job;
            if (report == null || report.RequestId == null || !Pending.TryGetValue(report.RequestId, out job))
                return;
            job.Heard = MyAPIGateway.Session.GameDateTime;
            Pending[report.RequestId] = job;
        }

        [NetworkCallback(typeof(JobStepPacket), NetworkCallbackFilter.FromServer | NetworkCallbackFilter.IsClient)]
        internal static void OnStep(ReceivedPacketEventArgs args)
        {
            var report = args.UnWrap<JobStepPacket>();
            PendingJob job;
            if (report == null || report.RequestId == null || !Pending.TryGetValue(report.RequestId, out job))
                return;
            job.Heard = MyAPIGateway.Session.GameDateTime;
            job.Step = report.Step;
            job.Steps = report.Steps;
            Pending[report.RequestId] = job;
        }

        static void Complete(JobResultPacket result)
        {
            PendingJob job;
            if (result == null || result.RequestId == null || !Pending.TryGetValue(result.RequestId, out job))
                return;
            Pending.Remove(result.RequestId);

            UndoCount = result.UndoCount;
            RedoCount = result.RedoCount;
            if (result.Asks && job.Confirm != null)
            {
                SurfaceWarning.Ask(result.Message, job.Confirm, () => Finish(job, result));
                return;
            }
            Finish(job, result);
        }

        static void Finish(PendingJob job, JobResultPacket result)
        {
            bool shownBySender = job.ShowsSuccess && result.Success && !result.IsError;
            if (result.IsError)
                FailureToast.Show(result.Message, result.Success);
            else if (!string.IsNullOrEmpty(result.Message) && !result.Asks && !shownBySender)
                MyAPIGateway.Utilities.ShowNotification(result.Message, 2000, MyFontEnum.White);
            if (result.IsUndo && result.Success && Undone != null)
                Undone();
            if (job.OnResult != null)
                job.OnResult(result);
        }
    }
}
