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
        /// <param name="warnings">What the reload has to say beyond the outcomes, as every reload of the same scripts does for as long as it holds.</param>
        /// <param name="isEditorNotReady">Whether the reload was refused only because Unity was compiling or importing, so that the same reload may work later.</param>
        /// <param name="oneTimeWarnings">What has just happened. No later reload says it, so nobody hears of it unless it is passed on.</param>
        public HotReloadOnSaveRun(
            IReadOnlyList<HotReloadOnSaveOutcome> outcomes,
            IReadOnlyList<string> warnings,
            bool isEditorNotReady,
            IReadOnlyList<string> oneTimeWarnings = null)
        {
            Outcomes = outcomes ?? throw new ArgumentNullException(nameof(outcomes));
            Warnings = warnings ?? throw new ArgumentNullException(nameof(warnings));
            OneTimeWarnings = oneTimeWarnings ?? Array.Empty<string>();
            IsEditorNotReady = isEditorNotReady;
        }

        public IReadOnlyList<HotReloadOnSaveOutcome> Outcomes { get; }

        public IReadOnlyList<string> Warnings { get; }

        public IReadOnlyList<string> OneTimeWarnings { get; }

        public bool IsEditorNotReady { get; }
    }
}
