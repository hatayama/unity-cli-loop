using System;
using System.Threading;
using System.Threading.Tasks;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Waits for an Editor state that can only be read on the Unity main thread.
    /// </summary>
    internal static class RunTestsMainThreadPolling
    {
        /// <summary>
        /// Reads the state once per interval until it is reached or the timeout is over. Confirmed tells whether it
        /// was reached in the end, and TimedOut whether that took the whole timeout.
        /// </summary>
        // Why the delays are counted and not the clock: a single step of Unity's own work, such as opening a large
        // scene, can block the main thread for longer than the timeout, and nothing can be read in that time.
        public static async Task<(bool Confirmed, bool TimedOut)> WaitUntilAsync(
            Func<bool> isDone,
            Func<int, CancellationToken, Task> delayAsync,
            int timeoutMilliseconds,
            int pollIntervalMilliseconds,
            CancellationToken ct)
        {
            int elapsedMilliseconds = 0;
            while (elapsedMilliseconds < timeoutMilliseconds)
            {
                await MainThreadSwitcher.SwitchToMainThread(ct);
                if (isDone())
                {
                    return (true, false);
                }

                await delayAsync(pollIntervalMilliseconds, ct).ConfigureAwait(false);
                elapsedMilliseconds += pollIntervalMilliseconds;
            }

            await MainThreadSwitcher.SwitchToMainThread(ct);
            return (isDone(), true);
        }
    }
}
