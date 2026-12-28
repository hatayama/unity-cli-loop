using System;
using System.Threading;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

using Debug = UnityEngine.Debug;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Wakes the Editor at a fixed rate until the returned timer is disposed, so a recording or a measurement keeps its
    /// frame rate while Unity is behind other applications. On some Unity versions the wake-ups have no effect;
    /// EditorBackgroundThrottle measures that after the start.
    /// Why needed: an unfocused Editor runs its update about 10 times a second in Edit Mode, and in Play Mode with
    /// Run In Background off, so a 30 fps recording would capture every third frame and miss short glitches.
    /// Why not bring Unity to the front instead: that takes the screen away from what the user is doing.
    /// </summary>
    internal static class EditorWaker
    {
        /// <summary>
        /// Starts the wake-ups on a timer of its own.
        /// </summary>
        internal static IDisposable StartOnTimer(int frameRate)
        {
            return Start(frameRate, EditorApplicationTickBridge.SignalTick, StartTimer);
        }

        /// <summary>
        /// Starts the wake-ups. <paramref name="startTimer"/> gets the callback and the interval in milliseconds, and
        /// must run the callback off the main thread: a wake-up sent from there does not bring the next update forward.
        /// </summary>
        internal static IDisposable Start(int frameRate, Action wakeEditor, Func<Action, int, IDisposable> startTimer)
        {
            Debug.Assert(frameRate > 0 && frameRate <= 1000, "frameRate must be between 1 and 1000");
            Debug.Assert(wakeEditor != null, "wakeEditor must not be null");
            Debug.Assert(startTimer != null, "startTimer must not be null");

            return startTimer(wakeEditor, 1000 / frameRate);
        }

        // Disposing the timer does not wait for a callback that is already running. That is fine here: a late wake-up
        // only makes the Editor run its next update sooner.
        private static IDisposable StartTimer(Action callback, int intervalMilliseconds)
        {
            return new Timer(_ => callback(), null, intervalMilliseconds, intervalMilliseconds);
        }
    }
}
