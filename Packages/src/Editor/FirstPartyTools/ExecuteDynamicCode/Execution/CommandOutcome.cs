namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// How one command ended, seen from the scenes it may have changed.
    /// </summary>
    internal enum CommandOutcome
    {
        Succeeded,
        Failed,

        /// <summary>The request was cancelled, but the command never looked at its token and goes on.</summary>
        CancelledButRunning
    }
}
