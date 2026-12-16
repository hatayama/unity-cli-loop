using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;

using Debug = UnityEngine.Debug;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Tells whether a recording that has just started will miss frames because Unity updates too slowly behind other
    /// windows. The caller can then bring Unity to the front for that recording only.
    /// Why measured on every recording: the wake-ups of RecordingEditorWaker are enough on some Unity versions and have
    /// no effect on others, and Run In Background can be on while the game still runs slowly.
    /// </summary>
    internal static class RecordingBackgroundThrottle
    {
        /// <summary>
        /// Must be called on the main thread. <paramref name="gameFrameRateLimit"/> is the limit the running game set for
        /// itself, zero or less for none. The clock and the update subscription are injected for tests.
        /// </summary>
        internal static async Task<bool> IsThrottledAsync(
            IEditorFocusStateProvider focusState,
            int frameRate,
            int gameFrameRateLimit,
            Func<double> clock,
            Action<EditorApplication.CallbackFunction> subscribeUpdate,
            Action<EditorApplication.CallbackFunction> unsubscribeUpdate,
            CancellationToken ct)
        {
            Debug.Assert(focusState != null, "focusState must not be null");
            Debug.Assert(clock != null, "clock must not be null");
            Debug.Assert(subscribeUpdate != null, "subscribeUpdate must not be null");
            Debug.Assert(unsubscribeUpdate != null, "unsubscribeUpdate must not be null");
            ct.ThrowIfCancellationRequested();

            // Neither is slowed down for being behind other windows, so a slow one is slow for another reason.
            if (focusState.IsFocused || focusState.IsBatchMode)
            {
                return false;
            }

            int reachableFrameRate = gameFrameRateLimit > 0 ? Math.Min(frameRate, gameFrameRateLimit) : frameRate;
            RecordingPaceMeter meter = new RecordingPaceMeter(reachableFrameRate, clock());
            TaskCompletionSource<bool> keepsPace =
                new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            // Why the updates are watched and not awaited one by one: each wait would ask the Editor for an extra update
            // and make a slow one look faster.
            void ObserveUpdate()
            {
                if (!keepsPace.Task.IsCompleted)
                {
                    meter.Observe(clock());
                }

                if (meter.KeepsPace.HasValue)
                {
                    keepsPace.TrySetResult(meter.KeepsPace.Value);
                }

                // A cancellation completes the task on another thread, where the subscription must not be touched.
                if (keepsPace.Task.IsCompleted)
                {
                    unsubscribeUpdate(ObserveUpdate);
                }
            }

            subscribeUpdate(ObserveUpdate);
            using (ct.Register(() => keepsPace.TrySetCanceled(ct)))
            {
                return !await keepsPace.Task.ConfigureAwait(false);
            }
        }
    }
}
