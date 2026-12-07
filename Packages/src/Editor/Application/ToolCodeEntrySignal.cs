using System.Threading;

namespace io.github.hatayama.UnityCliLoop.Application
{
    /// <summary>
    /// Records whether the tool code of one CLI request has started, so the request's heartbeats can
    /// tell the CLI that a main-thread stall from then on happens inside the command and not before it.
    /// Written by the execution path and read by the heartbeat loop on another thread.
    /// </summary>
    internal sealed class ToolCodeEntrySignal
    {
        private int _entered;

        internal bool HasEntered => Volatile.Read(ref _entered) == 1;

        internal void MarkEntered()
        {
            Volatile.Write(ref _entered, 1);
        }
    }
}
