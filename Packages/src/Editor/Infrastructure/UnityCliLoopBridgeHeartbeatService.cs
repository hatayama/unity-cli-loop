using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace io.github.hatayama.UnityCliLoop.Infrastructure
{
    /// <summary>
    /// Sends and stops project IPC heartbeat frames for an accepted client request.
    /// </summary>
    internal sealed class UnityCliLoopBridgeHeartbeatService
    {
        // How often the loop asks whether an early frame is due. Why half a second: an early frame is
        // sent at a two-second stall, so this keeps it within a fraction of that, and a poll that only
        // reads a counter costs nothing next to it.
        internal static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(500);

        /// <summary>
        /// Sends a heartbeat frame every interval, and at once whenever isEarlyFrameDue says one is due,
        /// checking every pollInterval until cancelled. Write failures end the loop silently because the
        /// connection teardown is owned by the read loop.
        /// </summary>
        internal async Task SendHeartbeatsAsync(
            Func<string> createHeartbeatJson,
            Func<bool> isEarlyFrameDue,
            Func<string, Task> writeFrameAsync,
            TimeSpan interval,
            TimeSpan pollInterval,
            CancellationToken ct)
        {
            Stopwatch sinceLastFrame = Stopwatch.StartNew();
            while (true)
            {
                try
                {
                    await Task.Delay(pollInterval, ct);
                    // Why ask on every poll even when the regular frame is due: the check keeps its own
                    // record of the stall, and skipping polls would let it miss the main thread running.
                    bool earlyFrameDue = isEarlyFrameDue();
                    if (!earlyFrameDue && sinceLastFrame.Elapsed < interval)
                    {
                        continue;
                    }

                    await writeFrameAsync(createHeartbeatJson());
                    sinceLastFrame.Restart();
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (IOException)
                {
                    return;
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
            }
        }

        internal async Task StopHeartbeatsAsync(
            Task heartbeatTask,
            CancellationTokenSource heartbeatCancellationSource)
        {
            if (heartbeatTask == null)
            {
                return;
            }

            heartbeatCancellationSource?.Cancel();
            await heartbeatTask;
        }
    }
}
