using System;
using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Aggregated outcome of a hot-reload orchestrator run across one or more files.
    /// </summary>
    internal sealed class HotReloadOrchestratorResult
    {
        public IReadOnlyList<HotReloadMethodOutcome> Methods { get; }
        public IReadOnlyList<string> Warnings { get; }
        public int PatchedTotal { get; }
        public int ActivePatchTotal { get; }
        public IReadOnlyList<string> SuppressedPausePointIds { get; }
        public IReadOnlyList<string> RetargetedPausePointIds { get; }
        public int UnchangedTotal { get; }
        public int RevertedUnchangedTotal { get; }
        public string[] AddedFields { get; }
        public string[] AddedConsts { get; }
        public bool AutoRefreshHeld { get; }
        public bool AutoRefreshHoldNewlyArmed { get; }
        public bool AutoRefreshHoldReleaseDeferred { get; }
        public string AutoRefreshHoldSceneRefreshWarning { get; }
        public IReadOnlyList<string> ReappliedSiblingPaths { get; }

        // The part of ReappliedSiblingPaths that came back to re-apply their active changes, as
        // opposed to a retry after an earlier Skip or a companion.
        public IReadOnlyList<string> ActivePatchSiblingPaths { get; }
        public IReadOnlyList<HotReloadIntroducedTypeOutcome> IntroducedTypes { get; }

        // The part of Warnings about files nobody asked for: which came back beside the requested ones,
        // which of them have no baseline, and which did not come back and why. It is for a caller who
        // chose the files of the run by hand.
        public IReadOnlyList<string> SiblingWarnings { get; }

        // How many of Warnings are type notices, each saying its type needs a compile.
        public int IntroducedTypeNoticeCount { get; }

        // The serialized added fields this run's warning named for the first time.
        public IReadOnlyList<string> SerializedAddedFieldsReported { get; }

        // Every file the run worked on, the requested ones first; a file given twice is in it twice.
        public IReadOnlyList<HotReloadRunFile> Files { get; }

        // Milliseconds per phase of the run; null when the run was not measured.
        public HotReloadTimingBreakdown Timing { get; }

        public HotReloadOrchestratorResult(
            IReadOnlyList<HotReloadMethodOutcome> methods,
            IReadOnlyList<string> warnings,
            int patchedTotal,
            int activePatchTotal,
            IReadOnlyList<string> suppressedPausePointIds = null,
            int unchangedTotal = 0,
            IReadOnlyList<string> retargetedPausePointIds = null,
            string[] addedFields = null,
            string[] addedConsts = null,
            int revertedUnchangedTotal = 0,
            HotReloadAutoRefreshHoldSyncResult autoRefreshHold = null,
            IReadOnlyList<string> reappliedSiblingPaths = null,
            IReadOnlyList<HotReloadIntroducedTypeOutcome> introducedTypes = null,
            bool autoRefreshHoldNewlyArmed = false,
            int introducedTypeNoticeCount = 0,
            IReadOnlyList<string> serializedAddedFieldsReported = null,
            IReadOnlyList<string> activePatchSiblingPaths = null,
            IReadOnlyList<HotReloadRunFile> files = null,
            HotReloadTimingBreakdown timing = null,
            IReadOnlyList<string> siblingWarnings = null)
        {
            Methods = methods;
            Warnings = warnings;
            PatchedTotal = patchedTotal;
            ActivePatchTotal = activePatchTotal;
            SuppressedPausePointIds = suppressedPausePointIds ?? Array.Empty<string>();
            UnchangedTotal = unchangedTotal;
            RetargetedPausePointIds = retargetedPausePointIds ?? Array.Empty<string>();
            AddedFields = addedFields ?? Array.Empty<string>();
            AddedConsts = addedConsts ?? Array.Empty<string>();
            RevertedUnchangedTotal = revertedUnchangedTotal;
            AutoRefreshHeld = autoRefreshHold != null && autoRefreshHold.Held;
            // Why a separate argument and not autoRefreshHold.NewlyArmed: only the caller knows
            // whether the hold was already armed before its run, and one Sync call cannot tell a
            // run that armed the hold from one that found the reconcile had.
            AutoRefreshHoldNewlyArmed = autoRefreshHoldNewlyArmed;
            AutoRefreshHoldReleaseDeferred = autoRefreshHold != null && autoRefreshHold.ReleaseDeferred;
            AutoRefreshHoldSceneRefreshWarning =
                autoRefreshHold != null ? autoRefreshHold.SceneRefreshWarning : null;
            ReappliedSiblingPaths = reappliedSiblingPaths ?? Array.Empty<string>();
            IntroducedTypes = introducedTypes ?? Array.Empty<HotReloadIntroducedTypeOutcome>();
            IntroducedTypeNoticeCount = introducedTypeNoticeCount;
            SerializedAddedFieldsReported = serializedAddedFieldsReported ?? Array.Empty<string>();
            ActivePatchSiblingPaths = activePatchSiblingPaths ?? Array.Empty<string>();
            Files = files ?? Array.Empty<HotReloadRunFile>();
            Timing = timing;
            SiblingWarnings = siblingWarnings ?? Array.Empty<string>();
        }
    }
}
