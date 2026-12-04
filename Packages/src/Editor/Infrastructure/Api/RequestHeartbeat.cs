using System;

using io.github.hatayama.UnityCliLoop.Application;

namespace io.github.hatayama.UnityCliLoop.Infrastructure
{
    /// <summary>
    /// The heartbeat of one accepted request: builds its frames and tells the heartbeat loop when a frame
    /// is due before the regular interval. That early frame goes out once per main-thread stall, when the
    /// request's tool code has started and the main thread has stayed still past EarlyFrameStallSeconds
    /// even after being woken, so the CLI can look for a dialog without waiting for the regular frame.
    /// Used by one heartbeat loop at a time.
    /// </summary>
    internal sealed class RequestHeartbeat
    {
        // Why wake before deciding: an idle Editor's loop sleeps and its stall counter grows with nothing
        // wrong. Waking it at one second and waiting one more (the time MainThreadEntryWatchdog allows a
        // woken loop to run) tells a sleeping loop from a blocked one.
        internal const double WakeStallSeconds = 1;
        internal const double WokenLoopGraceSeconds = 1;
        // Pairs with startedCommandDialogStallThresholdSeconds in the CLI, which looks for a dialog from
        // this stall. Short enough that a dialog is found within seconds, long enough that an ordinary
        // main-thread step of a running command does not send a frame.
        internal const double EarlyFrameStallSeconds = 2;

        private readonly object _requestId;
        private readonly ToolCodeEntrySignal _toolCodeEntry;
        private readonly Func<double> _secondsSinceLastMainThreadTick;
        private readonly Func<long> _lastMainThreadTick;
        private readonly Action _wakeMainThread;
        private bool _armed = true;
        private bool _woken;
        private double _stallAtWake;
        private long _lastTickSeen;

        internal RequestHeartbeat(
            object requestId,
            ToolCodeEntrySignal toolCodeEntry,
            Func<double> secondsSinceLastMainThreadTick,
            Func<long> lastMainThreadTick,
            Action wakeMainThread)
        {
            _requestId = requestId;
            _toolCodeEntry = toolCodeEntry ?? throw new ArgumentNullException(nameof(toolCodeEntry));
            _secondsSinceLastMainThreadTick = secondsSinceLastMainThreadTick ??
                                              throw new ArgumentNullException(nameof(secondsSinceLastMainThreadTick));
            _lastMainThreadTick = lastMainThreadTick ?? throw new ArgumentNullException(nameof(lastMainThreadTick));
            _wakeMainThread = wakeMainThread ?? throw new ArgumentNullException(nameof(wakeMainThread));
        }

        internal string CreateFrame()
        {
            return JsonRpcResponseFactory.CreateHeartbeatResponse(
                _requestId,
                _secondsSinceLastMainThreadTick(),
                _toolCodeEntry.HasEntered);
        }

        // Called on every poll of the heartbeat loop. Why only a started request: one that has not
        // started is answered by Unity itself (MainThreadEntryWatchdog), so the CLI does not look for it.
        internal bool IsEarlyFrameDue()
        {
            if (!_toolCodeEntry.HasEntered)
            {
                return false;
            }

            // Why the last tick and not a shorter stall tells that the main thread ran: a late poll can
            // already read a stall longer than the one before it. Why read it before the stall: a run
            // between the two reads then shows next poll instead of pairing a new tick with an old stall.
            long lastTick = _lastMainThreadTick();
            double stallSeconds = _secondsSinceLastMainThreadTick();
            if (lastTick != _lastTickSeen)
            {
                _lastTickSeen = lastTick;
                _woken = false;
                _armed = true;
            }

            if (stallSeconds < WakeStallSeconds || !_armed)
            {
                return false;
            }

            if (!_woken)
            {
                _woken = true;
                _stallAtWake = stallSeconds;
                _wakeMainThread();
                return false;
            }

            if (stallSeconds < EarlyFrameStallSeconds || stallSeconds - _stallAtWake < WokenLoopGraceSeconds)
            {
                return false;
            }

            _armed = false;
            return true;
        }
    }
}
