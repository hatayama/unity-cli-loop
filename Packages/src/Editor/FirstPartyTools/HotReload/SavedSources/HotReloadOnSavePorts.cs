using System;
using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// What reload on save needs from the rest of the Editor side, which the hot-reload tool must not
    /// reference itself. Everything is asked on the main thread and at each use, because the other
    /// tools start after this one.
    /// </summary>
    internal sealed class HotReloadOnSavePorts
    {
        /// <param name="readMode">Whether the project has reload on save switched on.</param>
        /// <param name="storeMode">Keeps the switch with the project.</param>
        /// <param name="isCommandRunning">Whether a command is running.</param>
        /// <param name="isCompileHeldUntilPlayModeEnds">Whether Unity holds a compile back until Play Mode ends.</param>
        /// <param name="isTestRunActive">Whether a test run is going on, whoever started it.</param>
        /// <param name="sessions">What can go on between two commands and must not see other code meanwhile.</param>
        /// <param name="holdFullSpeed">Keeps the operating system from slowing the Editor down until the returned handle is disposed.</param>
        internal HotReloadOnSavePorts(
            Func<bool> readMode,
            Action<bool> storeMode,
            Func<bool> isCommandRunning,
            Func<bool> isCompileHeldUntilPlayModeEnds,
            Func<bool> isTestRunActive,
            IReadOnlyList<HotReloadOnSaveSession> sessions,
            Func<IDisposable> holdFullSpeed)
        {
            ReadMode = readMode ?? throw new ArgumentNullException(nameof(readMode));
            StoreMode = storeMode ?? throw new ArgumentNullException(nameof(storeMode));
            IsCommandRunning = isCommandRunning ?? throw new ArgumentNullException(nameof(isCommandRunning));
            IsCompileHeldUntilPlayModeEnds = isCompileHeldUntilPlayModeEnds
                ?? throw new ArgumentNullException(nameof(isCompileHeldUntilPlayModeEnds));
            IsTestRunActive = isTestRunActive ?? throw new ArgumentNullException(nameof(isTestRunActive));
            Sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
            HoldFullSpeed = holdFullSpeed ?? throw new ArgumentNullException(nameof(holdFullSpeed));
        }

        internal Func<bool> ReadMode { get; }

        internal Action<bool> StoreMode { get; }

        internal Func<bool> IsCommandRunning { get; }

        internal Func<bool> IsCompileHeldUntilPlayModeEnds { get; }

        internal Func<bool> IsTestRunActive { get; }

        internal IReadOnlyList<HotReloadOnSaveSession> Sessions { get; }

        internal Func<IDisposable> HoldFullSpeed { get; }
    }

    /// <summary>
    /// A recording or a measurement that one command of a tool starts and another one ends.
    /// </summary>
    internal sealed class HotReloadOnSaveSession
    {
        internal HotReloadOnSaveSession(string toolName, Func<bool> isOpen)
        {
            if (string.IsNullOrEmpty(toolName))
            {
                throw new ArgumentException("A session belongs to a tool.", nameof(toolName));
            }

            ToolName = toolName;
            IsOpen = isOpen ?? throw new ArgumentNullException(nameof(isOpen));
        }

        internal string ToolName { get; }

        internal Func<bool> IsOpen { get; }
    }
}
