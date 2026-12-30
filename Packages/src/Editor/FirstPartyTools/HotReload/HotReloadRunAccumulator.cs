using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Merges per-file apply results into one run: outcome and warning lists, distinct pause-point
    /// and inline-risk ids, added-member names, totals, and the applied-source hashes to record.
    /// The orchestrator feeds it one <see cref="HotReloadFileProcessResult"/> per processed file
    /// and asks it for the final <see cref="HotReloadOrchestratorResult"/> once every file is done.
    /// </summary>
    internal sealed class HotReloadRunAccumulator
    {
        private readonly List<HotReloadMethodOutcome> _outcomes = new List<HotReloadMethodOutcome>();
        private readonly List<string> _warnings = new List<string>();
        private readonly List<string> _suppressedPausePointIds = new List<string>();
        private readonly List<string> _retargetedPausePointIds = new List<string>();
        private readonly List<string> _unforwardedUnityMessageLabels = new List<string>();
        private readonly List<string> _addedFields = new List<string>();
        private readonly List<string> _addedConsts = new List<string>();
        private readonly List<string> _siblingDerivedWarnings = new List<string>();
        private readonly List<string> _reappliedSiblingPaths = new List<string>();
        private readonly List<string> _pathsInRun = new List<string>();
        private readonly List<HotReloadRunFile> _files = new List<HotReloadRunFile>();
        private readonly HotReloadStaleAddedMemberCallers _staleAddedMemberCallers =
            new HotReloadStaleAddedMemberCallers();
        private readonly HotReloadSiblingBaselineNotices _siblingBaselineNotices =
            new HotReloadSiblingBaselineNotices();
        // Why appended without deduplication: one row per declaration is what the report means,
        // and two files declaring the same type is a mistake the run has to report against both.
        private readonly List<HotReloadIntroducedTypeOutcome> _introducedTypes =
            new List<HotReloadIntroducedTypeOutcome>();
        private readonly List<HotReloadOneShotCallerNoteCandidate> _oneShotCallerNoteCandidates =
            new List<HotReloadOneShotCallerNoteCandidate>();
        // Why staged (not recorded per file): duplicate paths in one run must still apply
        // twice; recording mid-run would short-circuit the second copy.
        // Why the last occurrence wins: only what the last copy landed is what the next run has
        // to compare against.
        private readonly Dictionary<string, StagedAppliedSource> _appliedSourceRecordByPath =
            new Dictionary<string, StagedAppliedSource>(StringComparer.Ordinal);
        // Why captured at construction: the 0.5s Auto Refresh reconcile can arm the hold while the
        // run is still awaited, so the sync at the end of the run cannot tell a run that armed the
        // hold from one that merely found it armed. What the caller promised is "the first apply
        // that arms the hold", which only the state before the run answers.
        private readonly bool _autoRefreshHeldAtStart;
        private readonly HotReloadDomain _domain;
        private readonly HotReloadPatcher _patcher;
        private readonly HotReloadUnityMessageForwarding _unityMessageForwarding;
        private readonly HotReloadRunSiblingLedgerUpdates _siblingLedgerUpdates;
        private int _patchedTotal;
        private int _unchangedTotal;
        private int _revertedUnchangedTotal;
        private int _introducedTypeNoticeCount;
        private IReadOnlyList<string> _serializedAddedFieldsReported = Array.Empty<string>();

        /// <param name="autoRefreshHeldAtStart">
        /// Whether the Auto Refresh hold was already armed when the run started. Read on the Unity
        /// main thread, because the flag lives in SessionState.
        /// </param>
        public HotReloadRunAccumulator(
            HotReloadDomain domain,
            HotReloadPatcher patcher,
            HotReloadUnityMessageForwarding unityMessageForwarding,
            bool autoRefreshHeldAtStart)
        {
            Debug.Assert(domain != null, "domain must not be null.");
            Debug.Assert(patcher != null, "patcher must not be null.");
            Debug.Assert(
                unityMessageForwarding != null, "unityMessageForwarding must not be null.");
            _domain = domain;
            _patcher = patcher;
            _unityMessageForwarding = unityMessageForwarding;
            _autoRefreshHeldAtStart = autoRefreshHeldAtStart;
            _siblingLedgerUpdates = new HotReloadRunSiblingLedgerUpdates(domain);
        }

        /// <summary>Warning sink shared with the per-file stage for sibling-derived notices.</summary>
        public List<string> SiblingDerivedWarnings => _siblingDerivedWarnings;

        /// <summary>The warnings of this run's files that only say which other files came back with them, or did not.</summary>
        public List<string> SiblingWarnings { get; } = new List<string>();

        /// <summary>Where each file stages the removed members it reported, recorded once per run.</summary>
        public HotReloadRunDisplayedRemovedMembers DisplayedRemovedMembers { get; } =
            new HotReloadRunDisplayedRemovedMembers();

        /// <summary>Where each group's gate records stale call sites, turned into warnings once per run.</summary>
        public HotReloadRunStaleSignatureWarnings StaleSignatureWarnings { get; } =
            new HotReloadRunStaleSignatureWarnings();

        /// <summary>Where re-applied siblings report a missing baseline, summarized once per run.</summary>
        public HotReloadSiblingBaselineNotices SiblingBaselineNotices => _siblingBaselineNotices;

        /// <summary>Names the callers an edit of a short method did not reach; null when it reached all.</summary>
        public string InlinedCallersWarning { get; set; }

        /// <summary>Candidate sink shared with the per-file stage for one-shot lifecycle notes.</summary>
        public List<HotReloadOneShotCallerNoteCandidate> OneShotCallerNoteCandidates =>
            _oneShotCallerNoteCandidates;

        /// <summary>Remembers why a sibling came back, for its report and its ledger updates.</summary>
        public void NoteSiblingInclusion(string projectRelativePath, HotReloadSiblingInclusionReason reason)
        {
            _siblingLedgerUpdates.NoteInclusion(projectRelativePath, reason);
        }

        /// <summary>Remembers a companion left out because its source changed, so the ledger forgets it.</summary>
        public void NoteChangedCompanion(string projectRelativePath, string assemblyName)
        {
            _siblingLedgerUpdates.NoteChangedCompanion(projectRelativePath, assemblyName);
        }

        /// <summary>Remembers a skipped file left out because it went back to its compiled source, so the ledgers forget it.</summary>
        public void NoteRevertedRetry(string projectRelativePath)
        {
            _siblingLedgerUpdates.NoteRevertedRetry(projectRelativePath);
        }

        public HotReloadSiblingInclusionReason SiblingInclusionReasonOf(string projectRelativePath)
        {
            return _siblingLedgerUpdates.ReasonOf(projectRelativePath);
        }

        /// <summary>Merges one processed file into the run.</summary>
        public void Add(string projectRelativePath, HotReloadFileProcessResult fileResult)
        {
            Debug.Assert(!string.IsNullOrEmpty(projectRelativePath), "projectRelativePath must not be null or empty.");
            Debug.Assert(fileResult != null, "fileResult must not be null.");

            _outcomes.AddRange(fileResult.Outcomes);
            _warnings.AddRange(fileResult.Warnings);
            // Why every merged file, short-circuited inputs and siblings included: a call left
            // running into a retired added member is reported on every run that touches either end.
            // Why the empty check: the run-wide path set skips an input that resolved to no path.
            if (!string.IsNullOrEmpty(projectRelativePath))
            {
                _pathsInRun.Add(projectRelativePath);
                _files.Add(new HotReloadRunFile(
                    projectRelativePath,
                    fileResult.SourceContentSha256,
                    HasChangedRunningCode(fileResult),
                    fileResult.UnappliedEdits,
                    fileResult.RefusedAssemblyName));
            }

            HotReloadOutcomeAggregation.AppendDistinct(_suppressedPausePointIds, fileResult.SuppressedPausePointIds);
            HotReloadOutcomeAggregation.AppendDistinct(_retargetedPausePointIds, fileResult.RetargetedPausePointIds);
            HotReloadOutcomeAggregation.AppendDistinct(
                _unforwardedUnityMessageLabels,
                fileResult.UnforwardedUnityMessageLabels);
            _patchedTotal += fileResult.PatchedCount;
            _unchangedTotal += fileResult.UnchangedMethodCount;
            _revertedUnchangedTotal += fileResult.RevertedUnchangedCount;
            _addedFields.AddRange(fileResult.AddedFieldNames);
            _addedConsts.AddRange(fileResult.AddedConstNames);
            _introducedTypes.AddRange(fileResult.IntroducedTypes);
            _introducedTypeNoticeCount += fileResult.IntroducedTypeNoticeCount;
            // Why the worker hash (not the orchestrator probe): the worker re-reads the file in
            // another process, so the bytes it compiled can differ from the probe if the file
            // changed mid-run.
            // Why the rows are staged with the decision: a Keep then leaves the earlier rows with the
            // earlier record, and a Forget drops them with it.
            _appliedSourceRecordByPath[projectRelativePath] = new StagedAppliedSource(
                HotReloadAppliedSourceRecordDecision.Decide(
                    fileResult.SourceContentSha256,
                    fileResult.Outcomes,
                    fileResult.AppliedAddedFieldsOrConsts),
                fileResult.NewSourceMembershipEvidence,
                fileResult.WorkerSourcePath,
                CollectUnappliedRows(fileResult.Outcomes),
                fileResult.UnappliedEdits);
            _siblingLedgerUpdates.Observe(projectRelativePath, fileResult);
        }

        /// <summary>
        /// Merges one auto-reapplied sibling file and records its project-relative path.
        /// </summary>
        public void AddReappliedSibling(string projectRelativePath, HotReloadFileProcessResult fileResult)
        {
            // Overloads are forbidden, so this distinct name both Adds and records extraResults
            // paths for continuing line-shift aggregation.
            Add(projectRelativePath, fileResult);
            _reappliedSiblingPaths.Add(projectRelativePath);
        }

        /// <summary>
        /// Writes the staged applied-source hashes and the run's sibling records to the domain.
        /// Call once after every file was added.
        /// </summary>
        public void RecordAppliedSourceHashes()
        {
            foreach (KeyValuePair<string, StagedAppliedSource> pair in _appliedSourceRecordByPath)
            {
                HotReloadAppliedSourceRecordDecision decision = pair.Value.Decision;
                if (decision.Kind == HotReloadAppliedSourceRecordKind.Keep)
                {
                    continue;
                }

                if (decision.Kind == HotReloadAppliedSourceRecordKind.Forget)
                {
                    _domain.AppliedSources.ClearAppliedSource(pair.Key);
                }
                else
                {
                    _domain.AppliedSources.RecordAppliedSource(
                        pair.Key,
                        decision.Hash,
                        decision.Kind == HotReloadAppliedSourceRecordKind.FullyApplied,
                        pair.Value.WorkerSourcePath,
                        pair.Value.UnappliedRows,
                        pair.Value.UnappliedEdits);
                }

                // Why a null evidence leaves the recorded one alone: a result that carries none is
                // a file the compiler lists, or one that ended before its target was resolved.
                // Overwriting with null would strand a new file that was applied in an earlier run.
                // Why also for a forgotten file: it can come back as a companion.
                if (pair.Value.Evidence != null)
                {
                    _domain.AppliedSources.RecordNewSourceMembershipEvidence(pair.Key, pair.Value.Evidence);
                }
            }

            _siblingLedgerUpdates.ApplyTo(_domain);
        }

        /// <summary>
        /// Attaches one-shot lifecycle notes to the merged outcomes; <paramref name="buildNotes"/> gets
        /// one request per candidate outcome that has no note yet and returns one note or null per request.
        /// </summary>
        public void ApplyOneShotCallerNotes(
            Func<IReadOnlyList<HotReloadOneShotCallerNoteRequest>, IReadOnlyList<string>> buildNotes)
        {
            Debug.Assert(buildNotes != null, "buildNotes must not be null.");
            HotReloadOneShotCallerNoteAttacher.Attach(_outcomes, _oneShotCallerNoteCandidates, buildNotes);
        }

        /// <summary>
        /// Appends the run-level warnings, logs the summary, syncs the Auto Refresh hold, and
        /// builds the final result. Requires the Unity main thread for the Auto Refresh sync.
        /// <paramref name="timing"/> is what the run measured per phase; null leaves it unmeasured.
        /// </summary>
        public HotReloadOrchestratorResult BuildResult(
            string correlationId,
            HotReloadTimingBreakdown timing = null)
        {
            // Why before anything reads the rows: the response copies each Skipped row's reason
            // into Warnings, so a step added later would reach the row but not its warning.
            ResolveSkippedNextSteps();
            // Why first: the per-file warnings of the re-applied files were merged last, so the
            // summary of their missing baselines lands right after them.
            List<string> onSiblingBaselines = new List<string>();
            _siblingBaselineNotices.AppendTo(onSiblingBaselines);
            _warnings.AddRange(onSiblingBaselines);
            SiblingWarnings.AddRange(onSiblingBaselines);
            // Why the patches active now rather than at each gate: a later group can patch a
            // caller in another assembly or peel its earlier patch, and only the state after the
            // last group says which callers still run the compiled body.
            StaleSignatureWarnings.AppendTo(_warnings, _patcher.DescribeActivePatches());
            if (InlinedCallersWarning != null)
            {
                _warnings.Add(InlinedCallersWarning);
            }

            AppendAddedFieldsLifetimeWarning();
            AppendSerializedAddedFieldWarning();
            AppendUnforwardedUnityMessageWarning();
            AppendStaleAddedMemberCallsWarnings();
            // Why at the end of the run and on the main thread: the added methods this run brought
            // in are in the domain by now, and building a proxy type touches Unity APIs that only
            // answer on the main thread. A type whose proxy cannot be built reports here, so the
            // run that introduced it is the one that says so.
            _unityMessageForwarding.Reconcile(_warnings);
            LogSummary(correlationId);
            HotReloadOutcomeAggregation.AppendSiblingDerivedWarnings(_warnings, _siblingDerivedWarnings);
            HotReloadAutoRefreshHoldSyncResult autoRefreshHold =
                HotReloadAutoRefreshHold.SyncToActiveChanges();
            // Why not autoRefreshHold.NewlyArmed: that reports whether this one Sync call armed
            // the hold, which the periodic reconcile can win. The run armed it whenever it started
            // with Auto Refresh allowed and ended with it held.
            bool newlyArmed = autoRefreshHold.Held && !_autoRefreshHeldAtStart;
            return new HotReloadOrchestratorResult(
                methods: _outcomes,
                warnings: _warnings,
                patchedTotal: _patchedTotal,
                activePatchTotal: _patcher.ActiveChangeCount,
                suppressedPausePointIds: _suppressedPausePointIds,
                unchangedTotal: _unchangedTotal,
                retargetedPausePointIds: _retargetedPausePointIds,
                addedFields: _addedFields.ToArray(),
                addedConsts: _addedConsts.ToArray(),
                revertedUnchangedTotal: _revertedUnchangedTotal,
                autoRefreshHold: autoRefreshHold,
                reappliedSiblingPaths: _reappliedSiblingPaths.ToArray(),
                introducedTypes: _introducedTypes,
                autoRefreshHoldNewlyArmed: newlyArmed,
                introducedTypeNoticeCount: _introducedTypeNoticeCount,
                serializedAddedFieldsReported: _serializedAddedFieldsReported,
                activePatchSiblingPaths: CollectActivePatchSiblingPaths(),
                files: _files.ToArray(),
                timing: timing,
                siblingWarnings: SiblingWarnings);
        }

        // Why the counts beside the rows: a field or constant that was added and a patch that was
        // taken off again write no row.
        private static bool HasChangedRunningCode(HotReloadFileProcessResult fileResult)
        {
            return fileResult.PatchedCount > 0
                || fileResult.RevertedUnchangedCount > 0
                || fileResult.AppliedAddedFieldsOrConsts
                || fileResult.Outcomes.Any(row => row.Kind == HotReloadMethodOutcomeKind.Added)
                || fileResult.IntroducedTypes.Any(type => type.Kind == HotReloadIntroducedTypeOutcomeKind.Introduced);
        }

        // Why only ActiveChanges: a sibling retried after an earlier Skip or brought in as a
        // companion carries edits that never applied, while one re-applied for its active changes
        // only re-states patches an earlier run already applied and reported, so its Skipped rows
        // leave those patches running. Its Failed rows still count at the compile fallback: a
        // failed run reverts those patches.
        private string[] CollectActivePatchSiblingPaths()
        {
            List<string> paths = new List<string>(_reappliedSiblingPaths.Count);
            foreach (string path in _reappliedSiblingPaths)
            {
                if (_siblingLedgerUpdates.ReasonOf(path) == HotReloadSiblingInclusionReason.ActiveChanges)
                {
                    paths.Add(path);
                }
            }

            return paths.ToArray();
        }

        private void ResolveSkippedNextSteps()
        {
            HotReloadSkippedNextStepResolver resolver = new HotReloadSkippedNextStepResolver(
                DescribeCarriedInState,
                _reappliedSiblingPaths);
            List<HotReloadMethodOutcome> resolved = resolver.Resolve(_outcomes);
            _outcomes.Clear();
            _outcomes.AddRange(resolved);
        }

        // Where the file stands once this run's sibling records are written. Valid only after
        // RecordAppliedSourceHashes.
        private HotReloadCarriedInState DescribeCarriedInState(string projectRelativePath)
        {
            return _siblingLedgerUpdates.DescribeAfterApply(new HotReloadDomainCarriedInLookup(_domain), projectRelativePath);
        }

        // Why after every group: which calls are stale depends on what the generations register, and
        // a later group of the same run can register a member again or retire it.
        private void AppendStaleAddedMemberCallsWarnings()
        {
            List<HotReloadAddedMemberCall> calls = new List<HotReloadAddedMemberCall>();
            _domain.CollectAddedMemberCalls(calls);
            _warnings.AddRange(_staleAddedMemberCallers.Describe(
                calls,
                _domain.DescribeAddedMembers(),
                _pathsInRun,
                _domain.IsFromEarlierContent));
        }

        // Why one line for the run and a note per method: the note says what the method itself
        // needs, and a caller that reads Warnings alone still has to learn that a compile is what
        // makes these messages run.
        private void AppendUnforwardedUnityMessageWarning()
        {
            if (_unforwardedUnityMessageLabels.Count == 0)
            {
                return;
            }

            _warnings.Add(HotReloadUnityMessageNotes.FormatNotForwardedWarning(_unforwardedUnityMessageLabels));
        }

        private void AppendAddedFieldsLifetimeWarning()
        {
            _addedFields.Sort(StringComparer.Ordinal);
            _addedConsts.Sort(StringComparer.Ordinal);
            if (_addedFields.Count == 0)
            {
                return;
            }

            // Why from this list: AddedFields and the lifetime warning must name the same
            // applied fields. Worker-side classified sets include unused and unavailable
            // declarations, and retry overwrites names without replacing first-pass warnings.
            _warnings.Add(
                string.Format(
                    CultureInfo.InvariantCulture,
                    HotReloadConstants.AddedFieldsLifetimeWarningFormat,
                    string.Join(", ", _addedFields)));
        }

        // Why from the domain rather than this run's files: only the fields the run left active
        // are named, and a field an earlier run already named is not repeated, so a failed or
        // skipped file cannot report a field that never reached the Editor.
        private void AppendSerializedAddedFieldWarning()
        {
            IReadOnlyList<string> unreported = _domain.TakeUnreportedSerializedAddedFields();
            // Why kept on the result: the response asks to pause Play Mode before wiring only when
            // it names fields to wire, and this warning is one of the places that names them.
            _serializedAddedFieldsReported = unreported;
            if (unreported.Count == 0)
            {
                return;
            }

            _warnings.Add(
                string.Format(
                    CultureInfo.InvariantCulture,
                    HotReloadConstants.SerializedAddedFieldWarningFormat,
                    string.Join(", ", unreported)));
        }

        // The Skipped and Failed rows of one file's result, in the order the result reports them.
        private static IReadOnlyList<HotReloadUnappliedRow> CollectUnappliedRows(
            IReadOnlyList<HotReloadMethodOutcome> outcomes)
        {
            List<HotReloadUnappliedRow> rows = new List<HotReloadUnappliedRow>();
            foreach (HotReloadMethodOutcome outcome in outcomes)
            {
                if (outcome.Kind == HotReloadMethodOutcomeKind.Skipped)
                {
                    rows.Add(new HotReloadUnappliedRow(outcome.Method, HotReloadUnappliedRowKind.Skipped));
                    continue;
                }

                if (outcome.Kind == HotReloadMethodOutcomeKind.Failed)
                {
                    rows.Add(new HotReloadUnappliedRow(outcome.Method, HotReloadUnappliedRowKind.Failed));
                }
            }

            return rows;
        }

        private void LogSummary(string correlationId)
        {
            HotReloadOutcomeTally tally = HotReloadOutcomeAggregation.CountMethodOutcomeKinds(_outcomes);
            HotReloadOrchestratorLog.LogHotReloadApplySummary(
                tally.PatchedCount,
                tally.FailedCount,
                tally.SkippedCount,
                tally.AlreadyActiveCount,
                tally.AddedCount,
                tally.StaleCount,
                !tally.HasFailure,
                correlationId);
        }

        // What one file's result stages for the end of the run.
        private sealed class StagedAppliedSource
        {
            internal StagedAppliedSource(
                HotReloadAppliedSourceRecordDecision decision,
                HotReloadNewSourceMembershipEvidence evidence,
                string workerSourcePath,
                IReadOnlyList<HotReloadUnappliedRow> unappliedRows,
                IReadOnlyList<string> unappliedEdits)
            {
                Decision = decision;
                Evidence = evidence;
                WorkerSourcePath = workerSourcePath;
                UnappliedRows = unappliedRows;
                UnappliedEdits = unappliedEdits;
            }

            internal HotReloadAppliedSourceRecordDecision Decision { get; }

            internal HotReloadNewSourceMembershipEvidence Evidence { get; }

            internal string WorkerSourcePath { get; }

            internal IReadOnlyList<HotReloadUnappliedRow> UnappliedRows { get; }

            internal IReadOnlyList<string> UnappliedEdits { get; }
        }
    }
}
