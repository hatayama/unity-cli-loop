using System;
using System.Threading;
using System.Threading.Tasks;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// A cancellation that ended the wait for a command before the command itself has ended.
    /// </summary>
    internal sealed class AbandonedCommandException : OperationCanceledException
    {
        internal AbandonedCommandException(Task command, CancellationToken cancellationToken)
            : base(cancellationToken)
        {
            Command = command;
        }

        internal Task Command { get; }
    }
}
