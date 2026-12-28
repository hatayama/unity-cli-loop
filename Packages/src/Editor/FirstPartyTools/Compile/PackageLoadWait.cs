using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Waits until Unity has finished one package load, and gives up when Unity accepts the script compilation
    /// of that load without starting it. The pending time is published and limited as it is for a compile.
    /// </summary>
    internal sealed class PackageLoadWait
    {
        private readonly Func<bool> _isAnswered;
        private readonly Func<bool> _isEditorCompiling;
        private readonly Func<bool> _isEditorUpdating;
        private readonly Func<CancellationToken, Task> _waitForPollAsync;
        private readonly CompileStartPendingTracker _startPendingTracker;

        /// <param name="isAnswered">Whether the Package Manager has answered.</param>
        /// <param name="isEditorCompiling">Reads EditorApplication.isCompiling.</param>
        /// <param name="isEditorUpdating">Reads EditorApplication.isUpdating.</param>
        /// <param name="waitForPollAsync">Waits for one COMPILE_START_POLL_INTERVAL_MS.</param>
        /// <param name="startPendingTracker">The tracker of this load, already begun.</param>
        internal PackageLoadWait(
            Func<bool> isAnswered,
            Func<bool> isEditorCompiling,
            Func<bool> isEditorUpdating,
            Func<CancellationToken, Task> waitForPollAsync,
            CompileStartPendingTracker startPendingTracker)
        {
            Debug.Assert(isAnswered != null, "isAnswered must not be null");
            Debug.Assert(isEditorCompiling != null, "isEditorCompiling must not be null");
            Debug.Assert(isEditorUpdating != null, "isEditorUpdating must not be null");
            Debug.Assert(waitForPollAsync != null, "waitForPollAsync must not be null");
            Debug.Assert(startPendingTracker != null, "startPendingTracker must not be null");

            _isAnswered = isAnswered;
            _isEditorCompiling = isEditorCompiling;
            _isEditorUpdating = isEditorUpdating;
            _waitForPollAsync = waitForPollAsync;
            _startPendingTracker = startPendingTracker;
        }

        /// <summary>
        /// Returns zero when the load is over, or the milliseconds the compilation stayed pending when
        /// that reached COMPILE_START_PENDING_TIMEOUT_MS.
        /// </summary>
        internal async Task<int> WaitAsync(CancellationToken ct)
        {
            int pendingMs = 0;
            while (!_isAnswered() || _isEditorCompiling() || _isEditorUpdating())
            {
                bool isStartPending = _isEditorCompiling() && !_startPendingTracker.HasCompilationStarted;
                await _waitForPollAsync(ct).ConfigureAwait(false);
                // Why switch each poll: the request and the Editor state are main-thread only.
                await MainThreadSwitcher.SwitchToMainThread(ct);
                // Why count polls: a blocked main thread must not look like a compile Unity withholds.
                if (!isStartPending || _startPendingTracker.HasCompilationStarted)
                {
                    continue;
                }

                pendingMs += UnityCliLoopConstants.COMPILE_START_POLL_INTERVAL_MS;
                _startPendingTracker.ReportPending(pendingMs);
                if (pendingMs >= UnityCliLoopConstants.COMPILE_START_PENDING_TIMEOUT_MS)
                {
                    return pendingMs;
                }
            }

            return 0;
        }
    }
}
