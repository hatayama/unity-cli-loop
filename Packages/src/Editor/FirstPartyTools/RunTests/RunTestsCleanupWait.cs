using System;
using System.Threading;
using System.Threading.Tasks;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Waits after a finished run until the Test Framework has put the Editor back. It reports the result before it
    /// restores the scenes, so the next command would run into that work.
    /// </summary>
    internal static class RunTestsCleanupWait
    {
        public const int PollIntervalMilliseconds = 10;

        // Why far longer than a cleanup takes: an answer that comes too early makes the next command fail, for
        // example when it enters Play Mode, so only a run that never ends may reach this bound. Why not longer: it
        // must fit between the longest run timeout and the 30 minutes after which the CLI gives up.
        public const int MaxWaitMilliseconds = 30000;

        // The wait for a Test Framework that does not tell whether a run has ended.
        public const int FixedWaitMilliseconds = 3000;

        /// <summary>
        /// Returns as soon as isRunActive answers false. It is called on the Unity main thread and answers null when
        /// nothing can tell, which costs the fixed wait.
        /// </summary>
        public static async Task WaitAsync(
            Func<bool?> isRunActive,
            Func<int, CancellationToken, Task> delayAsync,
            CancellationToken ct)
        {
            await MainThreadSwitcher.SwitchToMainThread(ct);
            if (isRunActive() == null)
            {
                await delayAsync(FixedWaitMilliseconds, ct).ConfigureAwait(false);
                return;
            }

            (bool hasEnded, bool _) = await RunTestsMainThreadPolling.WaitUntilAsync(
                () => isRunActive() != true,
                delayAsync,
                MaxWaitMilliseconds,
                PollIntervalMilliseconds,
                ct).ConfigureAwait(false);
            if (!hasEnded)
            {
                VibeLogger.LogWarning(
                    "run_tests_cleanup_wait_exceeded",
                    "The Test Framework had not ended a finished run when the wait for its cleanup was over.");
            }
        }
    }
}
