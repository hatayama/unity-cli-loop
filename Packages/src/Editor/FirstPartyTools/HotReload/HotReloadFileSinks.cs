using System;
using System.Collections.Generic;
using System.Linq;

using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The output buffers every stage of one file's apply pipeline appends to.
    /// </summary>
    /// <remarks>
    /// Why separate from HotReloadApplyContext: these are the mutable half. Keeping them apart
    /// makes it visible at each call site which stage writes results and which only reads inputs.
    /// The injected collections span the whole run, not one file, so the caller owns them.
    /// </remarks>
    internal sealed class HotReloadFileSinks
    {
        internal HotReloadFileSinks(
            List<string> siblingDerivedWarnings,
            List<HotReloadOneShotCallerNoteCandidate> oneShotCallerNoteCandidates,
            HotReloadRunStaleSignatureWarnings staleSignatureWarnings,
            HotReloadRunDisplayedRemovedMembers displayedRemovedMembers = null)
        {
            Debug.Assert(siblingDerivedWarnings != null, "siblingDerivedWarnings must not be null.");
            Debug.Assert(staleSignatureWarnings != null, "staleSignatureWarnings must not be null.");

            Outcomes = new List<HotReloadMethodOutcome>();
            Warnings = new List<string>();
            SuppressedPausePointIds = new List<string>();
            RetargetedPausePointIds = new List<string>();
            AppliedEntries = new List<TransformWorkerEntryDto>();
            IntroducedTypes = new List<HotReloadIntroducedTypeOutcome>();
            SiblingDerivedWarnings = siblingDerivedWarnings;
            OneShotCallerNoteCandidates = oneShotCallerNoteCandidates;
            StaleSignatureWarnings = staleSignatureWarnings;
            DisplayedRemovedMembers = displayedRemovedMembers;
        }

        internal List<HotReloadMethodOutcome> Outcomes { get; }

        internal List<string> Warnings { get; }

        // Names the edits of the file that wait for a compile. Why the worker's list replaces what is
        // here: a file that was taken as unchanged brings those of its last reload, and the worker
        // says it anew when it reads the file after all.
        internal IReadOnlyList<string> UnappliedEdits { get; set; } = Array.Empty<string>();

        // For what only shows after the worker named its own: the gate and the apply stage know more.
        internal void AddUnappliedEdit(string text)
        {
            Debug.Assert(!string.IsNullOrEmpty(text), "text must not be empty.");
            UnappliedEdits = UnappliedEdits.Append(text).ToArray();
        }

        internal List<string> SuppressedPausePointIds { get; }

        internal List<string> RetargetedPausePointIds { get; }

        // The worker rows this file actually patched or added. Why recorded here instead of
        // derived from the outcomes: a partly applied file reports Patched rows next to Failed
        // and file-atomic Skipped rows, so only the apply loop knows which row reached Harmony.
        internal List<TransformWorkerEntryDto> AppliedEntries { get; }

        // The type declarations this file's stages reported on. Why the same per-file buffer as
        // the method outcomes: both builders of HotReloadFileProcessResult read this object, so a
        // group that ends unapplied still carries the rows the commit boundary wrote.
        internal List<HotReloadIntroducedTypeOutcome> IntroducedTypes { get; }

        // How many of Warnings are type notices, each saying its type needs a compile. Why counted
        // apart from the text: the response must not tell a run holding one that no warning has to
        // be cleared, and matching warning text would break with any rewording.
        internal int IntroducedTypeNoticeCount { get; set; }

        // Shared across the whole run so sibling-derived text can be deduped once at the end.
        internal List<string> SiblingDerivedWarnings { get; }

        // Shared across the whole run; null when the caller collects no one-shot caller notes.
        internal List<HotReloadOneShotCallerNoteCandidate> OneShotCallerNoteCandidates { get; }

        // Shared across the whole run so the warning reflects the patches active when it ends.
        internal HotReloadRunStaleSignatureWarnings StaleSignatureWarnings { get; }

        // Shared across the whole run so the removed-member record is written once the run ends;
        // null when the caller keeps no such record.
        internal HotReloadRunDisplayedRemovedMembers DisplayedRemovedMembers { get; }
    }
}
