using System;
using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// What one reload made of the scripts it was given.
    /// </summary>
    public sealed class HotReloadOnSaveRun
    {
        /// <param name="outcomes">One entry per script of the reload, and one per other script whose earlier change it had to take off.</param>
        /// <param name="warnings">What the reload has to say beyond the outcomes.</param>
        /// <param name="isEditorNotReady">Whether the reload was refused only because Unity was compiling or importing, so that the same reload may work later.</param>
        public HotReloadOnSaveRun(
            IReadOnlyList<HotReloadOnSaveOutcome> outcomes,
            IReadOnlyList<string> warnings,
            bool isEditorNotReady)
        {
            Outcomes = outcomes ?? throw new ArgumentNullException(nameof(outcomes));
            Warnings = warnings ?? throw new ArgumentNullException(nameof(warnings));
            IsEditorNotReady = isEditorNotReady;
        }

        public IReadOnlyList<HotReloadOnSaveOutcome> Outcomes { get; }

        public IReadOnlyList<string> Warnings { get; }

        public bool IsEditorNotReady { get; }
    }
}
