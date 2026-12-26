using System;
using System.Diagnostics;
using System.Threading;
using UnityEditor;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Infrastructure
{
    /// <summary>
    /// Lets a batch Editor that uloop launched rest between main-loop turns while it has nothing to do.
    /// Why Unity's own idle time is not enough: it is a preference of the machine, meant for an Editor somebody works
    /// in. Under No Throttling it is zero, and a batch Editor then runs its loop as fast as the CPU allows even in Edit
    /// Mode and while Play Mode is paused.
    /// </summary>
    internal sealed class IdleBatchEditorRest
    {
        // Unity's own idle time per turn under its default Interaction Mode, so an idle batch Editor turns as often as
        // it does on a machine with that setting.
        private static readonly TimeSpan IdleTurn = TimeSpan.FromMilliseconds(4);

        private readonly EditorExecutionActivity _executionActivity;
        private readonly Stopwatch _turn = new Stopwatch();

        private IdleBatchEditorRest(EditorExecutionActivity executionActivity)
        {
            UnityEngine.Debug.Assert(executionActivity != null, "executionActivity must not be null");

            _executionActivity = executionActivity ?? throw new ArgumentNullException(nameof(executionActivity));
        }

        /// <summary>
        /// Starts resting in this Editor domain. It does nothing in an Editor that is not a batch Editor uloop launched.
        /// </summary>
        internal static void RegisterForEditorStartup(EditorExecutionActivity executionActivity)
        {
            if (!UloopBatchEditor.IsThisProcess())
            {
                return;
            }

            EditorApplication.update += new IdleBatchEditorRest(executionActivity).RestIfIdle;
        }

        /// <summary>
        /// Returns how long to rest after a main-loop turn of this length.
        /// </summary>
        internal static int CalculateRestMilliseconds(TimeSpan turn, bool isGameRunning, bool isCommandRunning)
        {
            // Why not while a command runs: many commands wait for a number of turns, and each would take longer.
            if (isGameRunning || isCommandRunning || turn >= IdleTurn)
            {
                return 0;
            }

            // Why round down: Unity's own idle time ends a little short of 4 ms, and rounding up would add to it.
            return (int)(IdleTurn - turn).TotalMilliseconds;
        }

        private void RestIfIdle()
        {
            int rest = CalculateRestMilliseconds(
                _turn.Elapsed,
                EditorApplication.isPlaying && !EditorApplication.isPaused,
                _executionActivity.IsHeld);
            if (rest > 0)
            {
                Thread.Sleep(rest);
            }

            _turn.Restart();
        }
    }
}
