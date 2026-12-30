using System;
using System.Threading.Tasks;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Reads why a task of the host ended without a result.
    /// </summary>
    internal static class HotReloadOnSaveFailure
    {
        internal static Exception Of(Task task)
        {
            return task.Exception?.GetBaseException() ?? new OperationCanceledException();
        }
    }
}
