using System;
using System.Collections.Generic;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Where reload on save stands, for a reader who asks for it.
    /// </summary>
    public sealed class HotReloadOnSaveState
    {
        internal HotReloadOnSaveState(
            bool isOn,
            bool isActive,
            HotReloadOnSaveLastReload lastReload,
            IReadOnlyList<SavedEditNotLive> notLive,
            string message)
        {
            IsOn = isOn;
            IsActive = isActive;
            LastReload = lastReload;
            NotLive = notLive ?? throw new ArgumentNullException(nameof(notLive));
            Message = message ?? throw new ArgumentNullException(nameof(message));
        }

        /// <summary>Whether the mode is switched on.</summary>
        public bool IsOn { get; }

        /// <summary>
        /// Whether a saved script goes live by itself now: the mode is on, and the Editor is in a Play
        /// Mode that no test run started.
        /// </summary>
        public bool IsActive { get; }

        /// <summary>The latest reload that ran by itself in this Play Mode, or null before the first.</summary>
        public HotReloadOnSaveLastReload LastReload { get; }

        /// <summary>The saved scripts whose previous code still runs, each with its full reason.</summary>
        public IReadOnlyList<SavedEditNotLive> NotLive { get; }

        /// <summary>Why saved edits are not even tried; empty when they are.</summary>
        public string Message { get; }
    }

    /// <summary>
    /// What became of the latest reload that ran by itself.
    /// </summary>
    public sealed class HotReloadOnSaveLastReload
    {
        internal HotReloadOnSaveLastReload(
            double secondsAgo,
            IReadOnlyList<string> applied,
            IReadOnlyList<string> notLive,
            IReadOnlyList<string> warnings)
        {
            SecondsAgo = secondsAgo;
            Applied = applied ?? throw new ArgumentNullException(nameof(applied));
            NotLive = notLive ?? throw new ArgumentNullException(nameof(notLive));
            Warnings = warnings ?? throw new ArgumentNullException(nameof(warnings));
        }

        public double SecondsAgo { get; }

        /// <summary>The scripts it brought live.</summary>
        public IReadOnlyList<string> Applied { get; }

        /// <summary>The scripts it could not bring live.</summary>
        public IReadOnlyList<string> NotLive { get; }

        public IReadOnlyList<string> Warnings { get; }
    }
}
