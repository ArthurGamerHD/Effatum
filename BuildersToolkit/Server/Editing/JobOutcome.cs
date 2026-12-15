namespace BuildersToolkit.Server.Editing
{
    /// <summary>How a job went, for the player who sent it.</summary>
    public struct JobOutcome
    {
        public bool Success;

        public string Message;

        public bool IsError;

        public static JobOutcome Done(string message = null)
        {
            return new JobOutcome { Success = true, Message = message };
        }

        /// <summary>Done, but with a problem worth a red message (blocks that could not be placed).</summary>
        public static JobOutcome DoneWithError(string message)
        {
            return new JobOutcome { Success = true, Message = message, IsError = true };
        }

        public static JobOutcome Failed(string message)
        {
            return new JobOutcome { Message = message, IsError = true };
        }

        /// <summary>Nothing changed, nothing went wrong (e.g. nothing to erase).</summary>
        public static JobOutcome Nothing(string message)
        {
            return new JobOutcome { Message = message };
        }
    }
}
