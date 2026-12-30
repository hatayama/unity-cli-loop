using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Applies one file of a group: preflight resolution, generation start, added-field commit,
    /// Harmony patch/register, and that file's result.
    /// </summary>
    internal sealed class HotReloadFileEntryApplier
    {
        private readonly HotReloadDomain _domain;
        private readonly HotReloadPatcher _patcher;
        private readonly HotReloadInlinedCallers _inlinedCallers;

        internal HotReloadFileEntryApplier(
            HotReloadDomain domain,
            HotReloadPatcher patcher,
            HotReloadInlinedCallers inlinedCallers)
        {
            Debug.Assert(domain != null, "domain must not be null.");
            Debug.Assert(patcher != null, "patcher must not be null.");
            Debug.Assert(inlinedCallers != null, "inlinedCallers must not be null.");
            _domain = domain;
            _patcher = patcher;
            _inlinedCallers = inlinedCallers;
        }

        // Why the resolution is passed in: preflight for the whole group runs before any file
        // is mutated, so a match/bind/CheckPatchable failure cannot replace this file's shim or
        // added-member generation.
        internal HotReloadFileProcessResult ApplyResolvedFileAndBuildResult(
            HotReloadApplyContext context,
            HotReloadGroupFile file,
            HotReloadShimCompileResult compileResult,
            TransformWorkerEntryDto[] fileEntries,
            HotReloadEntryResolution.Result resolution)
        {
            Debug.Assert(context != null, "context must not be null.");
            Debug.Assert(file != null, "file must not be null.");
            Debug.Assert(fileEntries.Length > 0, "An applied file must hold an entry.");
            Debug.Assert(resolution != null && resolution.AllResolved, "resolution must be resolved.");

            // Why before the generation starts: BeginGeneration drops the added-field ledger,
            // and with it the initializers and declarations the previous reload committed.
            List<string> staleAddedFieldWarnings = CollectStaleAddedFieldWarnings(
                file.ProjectRelativePath,
                file.AddedFieldNames,
                file.AddedFieldInitializers,
                file.AddedFieldDeclarations);
            _domain.BeginGeneration(
                file.ProjectRelativePath,
                compileResult.AssemblyBytes,
                compileResult.PdbBytes,
                compileResult.Assembly,
                Path.GetFullPath(file.WorkerSourcePath),
                file.FileOutput.sourceContentSha256);
            CommitAddedFieldsForFile(
                file.ProjectRelativePath,
                file.AddedFieldNames,
                file.AddedFieldInitializers,
                file.AddedFieldDeclarations);
            file.Sinks.Warnings.AddRange(staleAddedFieldWarnings);
            List<string> unforwardedUnityMessageLabels = new List<string>();
            int patchedCount = ApplyResolvedEntries(
                resolution.ResolvedEntries,
                fileEntries,
                file,
                context.AssemblyName,
                unforwardedUnityMessageLabels);

            return FinishFileResult(
                context,
                file,
                patchedCount,
                applied: true,
                unforwardedUnityMessageLabels);
        }

        /// <summary>
        /// The result of a file whose preflight resolution failed: its failure outcomes are
        /// reported and nothing of this file is applied.
        /// </summary>
        internal HotReloadFileProcessResult BuildResolutionFailedResult(
            HotReloadApplyContext context,
            HotReloadGroupFile file,
            HotReloadEntryResolution.Result resolution)
        {
            Debug.Assert(context != null, "context must not be null.");
            Debug.Assert(file != null, "file must not be null.");
            Debug.Assert(resolution != null, "resolution must not be null.");

            file.Sinks.Outcomes.AddRange(resolution.FailureOutcomes);
            return FinishFileResult(context, file, patchedCount: 0, applied: false);
        }

        /// <summary>
        /// Drops the file's stale added members when the run left it with no entry to patch.
        /// </summary>
        /// <remarks>
        /// Why the added-member-only start: this file contributed no body to the shim assembly,
        /// so it has no shim generation to replace.
        /// </remarks>
        internal void ClearFileGeneration(HotReloadApplyContext context, HotReloadGroupFile file)
        {
            Debug.Assert(context != null, "context must not be null.");
            Debug.Assert(file != null, "file must not be null.");

            IReadOnlyList<string> addedLabelsAtClear =
                _domain.ListActiveAddedMethodKeys(file.ProjectRelativePath);
            HotReloadOrchestratorLog.LogHotReloadEmptyEntriesClear(addedLabelsAtClear, context.CorrelationId);
            // Why AddedFieldNames first: a retry (gate or isolation) replaces this file's added
            // field names, and committing the first-pass names would resurrect a field the
            // retry no longer emits. The worker row is the first-pass fallback.
            string[] addedFieldNames = file.AddedFieldNames ?? file.FileOutput.addedFieldNames;
            string[] addedFieldInitializers =
                file.AddedFieldInitializers ?? file.FileOutput.addedFieldInitializers;
            TransformWorkerAddedFieldDeclarationDto[] addedFieldDeclarations =
                file.AddedFieldDeclarations ?? file.FileOutput.addedFieldDeclarations;
            List<string> staleAddedFieldWarnings = CollectStaleAddedFieldWarnings(
                file.ProjectRelativePath,
                addedFieldNames,
                addedFieldInitializers,
                addedFieldDeclarations);
            _domain.BeginAddedMemberOnlyGeneration(file.ProjectRelativePath);
            CommitAddedFieldsForFile(
                file.ProjectRelativePath,
                addedFieldNames,
                addedFieldInitializers,
                addedFieldDeclarations);
            file.Sinks.Warnings.AddRange(staleAddedFieldWarnings);
            // Why recorded: a file that only declares an added member has no entry of its own,
            // yet a sibling file's applied body uses that field, so the run must report it.
            file.ClearedAddedFieldNames = addedFieldNames;
            // Why after the clear: a still-declared added method can be worker-skipped
            // (virtual/generic), leaving entries empty while the registry drop is real.
            HotReloadAppliedSourceLifecycle.AppendDeactivatedPatchesWarning(
                _domain,
                file.Sinks.Warnings,
                file.SnapshotLabels,
                file.SnapshotAddedLabels,
                file.SnapshotForwardedUnityMessageLabels,
                file.ProjectRelativePath,
                context.WorkerOutput,
                file.Sinks.Outcomes);
        }

        /// <summary>
        /// The result of a file the group never applied: a group-level failure, a preflight
        /// failure of another stage, or a file left with no entry to patch. It reports added
        /// field names only when the clear path committed them.
        /// </summary>
        // Why only here and the empty-entries deactivation: a failed worker or shim compile
        // returns empty AddedFieldNames while leaving existing patches, so writing the ledger
        // from the run response would wipe added fields that are still live.
        private void CommitAddedFieldsForFile(
            string projectRelativePath,
            string[] addedFieldNames,
            string[] addedFieldInitializers,
            TransformWorkerAddedFieldDeclarationDto[] addedFieldDeclarations)
        {
            _domain.FindGeneration(projectRelativePath)?.ReplaceAddedFields(
                addedFieldNames ?? Array.Empty<string>(),
                addedFieldInitializers,
                HotReloadAddedFieldDeclarationConversion.FromWorkerRows(addedFieldDeclarations),
                HotReloadAddedFieldDeclarationConversion.ListSerializedFields(addedFieldDeclarations));
        }

        // The warnings about fields a previous reload already added and this run declares with a
        // different initializer or a different type. Read from the generation the run is about to
        // replace, so the caller has to collect before it starts the new one.
        private List<string> CollectStaleAddedFieldWarnings(
            string projectRelativePath,
            string[] addedFieldNames,
            string[] addedFieldInitializers,
            TransformWorkerAddedFieldDeclarationDto[] addedFieldDeclarations)
        {
            List<string> warnings = new List<string>();
            HotReloadFileGeneration generation = _domain.FindGeneration(projectRelativePath);
            if (generation == null)
            {
                return warnings;
            }

            List<string> initializerChangedFields = new List<string>();
            generation.CollectAddedFieldsWithChangedInitializer(
                addedFieldNames,
                addedFieldInitializers,
                initializerChangedFields);
            AppendNamedFieldsWarning(
                warnings,
                HotReloadConstants.AddedFieldInitializerChangedWarningFormat,
                initializerChangedFields);
            List<string> typeChangedFields = new List<string>();
            generation.CollectAddedFieldsWithChangedDeclaredType(
                HotReloadAddedFieldDeclarationConversion.FromWorkerRows(addedFieldDeclarations),
                typeChangedFields);
            AppendNamedFieldsWarning(
                warnings,
                HotReloadConstants.AddedFieldDeclaredTypeChangedWarningFormat,
                typeChangedFields);
            return warnings;
        }

        // Why one line for the whole file: the reader's next step is the same for every field
        // named, and a line per field would bury the rest of the run's warnings.
        private static void AppendNamedFieldsWarning(
            List<string> warnings,
            string format,
            List<string> fieldNames)
        {
            if (fieldNames.Count == 0)
            {
                return;
            }

            warnings.Add(string.Format(format, string.Join(", ", fieldNames)));
        }

        internal HotReloadFileProcessResult BuildUnappliedResult(HotReloadGroupFile file)
        {
            Debug.Assert(file != null, "file must not be null.");

            HotReloadFileSinks sinks = file.Sinks;
            // Why here too: a run the signature-change gate left without a single entry never
            // reaches FinishFileResult, and a skip that keeps an earlier patch alive is exactly
            // what that run produces.
            HotReloadAppliedSourceLifecycle.AppendSkippedKeepsEarlierPatchWarning(
                _domain,
                sinks.Warnings,
                file.SnapshotLabels,
                file.SnapshotAddedLabels,
                file.ProjectRelativePath,
                sinks.Outcomes);
            return new HotReloadFileProcessResult(
                outcomes: sinks.Outcomes,
                warnings: sinks.Warnings,
                patchedCount: 0,
                suppressedPausePointIds: sinks.SuppressedPausePointIds,
                unchangedMethodCount: file.UnchangedMethodCount,
                retargetedPausePointIds: sinks.RetargetedPausePointIds,
                addedFieldNames: file.ClearedAddedFieldNames,
                sourceContentSha256: file.FileOutput != null ? file.FileOutput.sourceContentSha256 : null,
                revertedUnchangedCount: file.RevertedUnchangedCount,
                introducedTypes: sinks.IntroducedTypes,
                newSourceMembershipEvidence: file.NewSourceMembershipEvidence,
                introducedTypeNoticeCount: sinks.IntroducedTypeNoticeCount,
                addedEnumMemberNames: file.FileOutput != null ? file.FileOutput.addedEnumMemberNames : null,
                workerSourcePath: Path.GetFullPath(file.WorkerSourcePath),
                unappliedEdits: sinks.UnappliedEdits,
                refusedAssemblyName: file.IsGroupRefused ? file.AssemblyName : null);
        }

        /// <summary>
        /// The results of a group no file of which was applied, one unapplied result per file.
        /// </summary>
        internal List<HotReloadFileProcessResult> BuildUnappliedGroupResults(
            IReadOnlyList<HotReloadGroupFile> files)
        {
            List<HotReloadFileProcessResult> results =
                new List<HotReloadFileProcessResult>(files.Count);
            foreach (HotReloadGroupFile file in files)
            {
                results.Add(BuildUnappliedResult(file));
            }

            return results;
        }

        /// <summary>
        /// The results of a group hot reload refused as a whole: the files that are the cause have
        /// their rows by now, and the others only say that their group was refused.
        /// </summary>
        internal List<HotReloadFileProcessResult> BuildRefusedGroupResults(
            IReadOnlyList<HotReloadGroupFile> files)
        {
            MarkGroupRefused(files);
            return BuildUnappliedGroupResults(files);
        }

        internal static void MarkGroupRefused(IReadOnlyList<HotReloadGroupFile> files)
        {
            foreach (HotReloadGroupFile file in files)
            {
                file.IsGroupRefused = true;
            }
        }

        private HotReloadFileProcessResult FinishFileResult(
            HotReloadApplyContext context,
            HotReloadGroupFile file,
            int patchedCount,
            bool applied,
            List<string> unforwardedUnityMessageLabels = null)
        {
            HotReloadFileSinks sinks = file.Sinks;
            if (unforwardedUnityMessageLabels != null && unforwardedUnityMessageLabels.Count > 0)
            {
                sinks.AddUnappliedEdit(HotReloadUnityMessageNotes.FormatNotForwardedWarning(unforwardedUnityMessageLabels));
            }

            // Why here as well as the empty-entries return: apply can drop a still-declared
            // added member by not re-Registering it after BeginFileGeneration.
            HotReloadAppliedSourceLifecycle.AppendDeactivatedPatchesWarning(
                _domain,
                sinks.Warnings,
                file.SnapshotLabels,
                file.SnapshotAddedLabels,
                file.SnapshotForwardedUnityMessageLabels,
                file.ProjectRelativePath,
                context.WorkerOutput,
                sinks.Outcomes);
            HotReloadAppliedSourceLifecycle.AppendSkippedKeepsEarlierPatchWarning(
                _domain,
                sinks.Warnings,
                file.SnapshotLabels,
                file.SnapshotAddedLabels,
                file.ProjectRelativePath,
                sinks.Outcomes);
            return new HotReloadFileProcessResult(
                outcomes: sinks.Outcomes,
                warnings: sinks.Warnings,
                patchedCount: patchedCount,
                suppressedPausePointIds: sinks.SuppressedPausePointIds,
                unforwardedUnityMessageLabels:
                    unforwardedUnityMessageLabels ?? new List<string>(),
                unchangedMethodCount: file.UnchangedMethodCount,
                retargetedPausePointIds: sinks.RetargetedPausePointIds,
                addedFieldNames: applied ? file.AddedFieldNames : null,
                sourceContentSha256: file.FileOutput.sourceContentSha256,
                addedConstNames: applied ? file.AddedConstNames : null,
                revertedUnchangedCount: file.RevertedUnchangedCount,
                introducedTypes: sinks.IntroducedTypes,
                newSourceMembershipEvidence: file.NewSourceMembershipEvidence,
                introducedTypeNoticeCount: sinks.IntroducedTypeNoticeCount,
                addedEnumMemberNames: file.FileOutput != null ? file.FileOutput.addedEnumMemberNames : null,
                workerSourcePath: Path.GetFullPath(file.WorkerSourcePath),
                unappliedEdits: sinks.UnappliedEdits,
                refusedAssemblyName: file.IsGroupRefused ? file.AssemblyName : null);
        }

        private int ApplyResolvedEntries(
            IReadOnlyList<HotReloadEntryResolution.ResolvedEntry> resolvedEntries,
            TransformWorkerEntryDto[] entriesToPatch,
            HotReloadGroupFile file,
            string assemblyName,
            List<string> unforwardedUnityMessageLabels)
        {
            HotReloadFileSinks sinks = file.Sinks;
            List<HotReloadMethodOutcome> outcomes = sinks.Outcomes;
            List<string> warnings = sinks.Warnings;
            int patchedCount = 0;
            int appliedThisRun = 0;
            for (int index = 0; index < resolvedEntries.Count; index++)
            {
                HotReloadMethodOutcome outcome = ApplyResolvedEntry(
                    resolvedEntries[index],
                    file.ProjectRelativePath,
                    unforwardedUnityMessageLabels,
                    sinks.SuppressedPausePointIds,
                    sinks.RetargetedPausePointIds);
                outcomes.Add(outcome);
                AppendOneShotCallerNoteCandidate(
                    resolvedEntries[index],
                    outcome,
                    assemblyName,
                    sinks.OneShotCallerNoteCandidates);
                if (outcome.Kind == HotReloadMethodOutcomeKind.Patched
                    || outcome.Kind == HotReloadMethodOutcomeKind.Added)
                {
                    appliedThisRun++;
                    sinks.AppliedEntries.Add(resolvedEntries[index].Entry);
                    if (outcome.Kind == HotReloadMethodOutcomeKind.Patched)
                    {
                        patchedCount++;
                    }

                    continue;
                }

                if (outcome.Kind != HotReloadMethodOutcomeKind.Failed)
                {
                    continue;
                }

                HotReloadEntryResolution.AppendAtomicSkipOutcomes(
                    outcomes,
                    entriesToPatch,
                    index + 1,
                    file.AssemblyResolvePath);
                if (appliedThisRun >= 1)
                {
                    warnings.Add(
                        string.Format(
                            HotReloadConstants.PartialApplyAfterPatchEngineFailureWarningFormat,
                            appliedThisRun));
                }

                break;
            }

            return patchedCount;
        }

        private void AppendOneShotCallerNoteCandidate(
            HotReloadEntryResolution.ResolvedEntry resolved,
            HotReloadMethodOutcome outcome,
            string assemblyName,
            List<HotReloadOneShotCallerNoteCandidate> candidates)
        {
            if (candidates == null)
            {
                return;
            }

            if ((outcome.Kind != HotReloadMethodOutcomeKind.Patched
                    && outcome.Kind != HotReloadMethodOutcomeKind.Added)
                || !string.IsNullOrEmpty(outcome.LifecycleNote))
            {
                return;
            }

            HotReloadCompiledMethodIdentity identity =
                new HotReloadCompiledMethodIdentity(
                    assemblyName,
                    new HotReloadMetadataTypeName(resolved.Entry.typeMetadataName),
                    resolved.Entry.methodName,
                    resolved.Entry.parameterTypeFullNames ?? Array.Empty<string>(),
                    resolved.Entry.genericArity);
            candidates.Add(new HotReloadOneShotCallerNoteCandidate(identity, outcome));
        }

        private HotReloadMethodOutcome ApplyResolvedEntry(
            HotReloadEntryResolution.ResolvedEntry resolved,
            string projectRelativePath,
            List<string> unforwardedUnityMessageLabels,
            List<string> suppressedPausePointIds,
            List<string> retargetedPausePointIds)
        {
            HotReloadFileGeneration generation =
                _domain.FindGeneration(projectRelativePath);
            Debug.Assert(generation != null, "The file's generation must have started before its entries apply.");
            if (resolved.IsAddedMethod)
            {
                generation.RegisterAddedMethod(
                    resolved.MethodLabel,
                    resolved.ShimMethod,
                    resolved.FilePath,
                    resolved.Entry.methodName,
                    resolved.Entry.typeMetadataName,
                    resolved.InvocationCounter,
                    resolved.Entry.sourceStartLine,
                    resolved.Entry.sourceEndLine,
                    resolved.CalledAddedMembers);
                return HotReloadMethodOutcome.Added(
                    resolved.MethodLabel,
                    resolved.FilePath,
                    ResolveAddedLifecycleNote(resolved, unforwardedUnityMessageLabels));
            }

            // Why before Apply: Apply notifies OnHotReloadPatchStateChanged(true) after the
            // ledger write; registration must already expose this method's shim for retarget.
            generation.RegisterShimMethod(
                resolved.OriginalMethod,
                new HotReloadShimMethodEntry(
                    resolved.ShimMethod,
                    resolved.PatchShape == HotReloadPatchShape.Delegation,
                    resolved.Entry.sourceStartLine,
                    resolved.Entry.sourceEndLine));
            HotReloadPatchResult patchResult = _patcher.Apply(
                resolved.OriginalMethod,
                resolved.ShimMethod,
                resolved.PatchShape,
                projectRelativePath,
                resolved.CalledAddedMembers);
            if (!patchResult.Success)
            {
                generation.RemoveShimMethod(resolved.OriginalMethod);
                return HotReloadMethodOutcome.Failed(
                    resolved.MethodLabel,
                    patchResult.ErrorMessage,
                    resolved.FilePath);
            }

            AppendPausePointTransitionIds(
                resolved.OriginalMethod,
                suppressedPausePointIds,
                retargetedPausePointIds);

            _inlinedCallers.NotePatched(resolved.OriginalMethod);

            return HotReloadMethodOutcome.Patched(
                resolved.MethodLabel,
                resolved.FilePath,
                resolved.Entry.lifecycleNote);
        }

        // The note an added method's row carries. A Unity message needs its own answer because the
        // worker cannot give one: whether the engine reaches the method is decided here, from the
        // shim's receiver type and its signature.
        private static string ResolveAddedLifecycleNote(
            HotReloadEntryResolution.ResolvedEntry resolved,
            List<string> unforwardedUnityMessageLabels)
        {
            HotReloadUnityMessageDetector.Classification classification =
                HotReloadUnityMessageDetector.Classify(resolved.ShimMethod, out Type _);
            if (classification == HotReloadUnityMessageDetector.Classification.Forwarded)
            {
                return HotReloadUnityMessageDetector.ResolveMemberName(resolved.ShimMethod) == "Start"
                    ? HotReloadUnityMessageNotes.ForwardedStart
                    : HotReloadUnityMessageNotes.Forwarded;
            }

            if (classification == HotReloadUnityMessageDetector.Classification.NotForwarded)
            {
                unforwardedUnityMessageLabels.Add(resolved.MethodLabel);
                return HotReloadUnityMessageNotes.NotForwarded;
            }

            return resolved.Entry.lifecycleNote;
        }

        // What: after Apply (+ retarget handler), splits armed markers into retargeted vs suppressed.
        // Expired skips are recorded as a pending-drain event inside SourcePausePointPatcher and
        // surfaced from HotReloadTools.BuildApplyResponse (same pattern as line-drift warnings).
        private void AppendPausePointTransitionIds(
            MethodBase method,
            List<string> suppressedPausePointIds,
            List<string> retargetedPausePointIds)
        {
            IPausePointHotReloadPort pausePointSide = HotReloadPausePointCoordination.PausePointSide;
            IReadOnlyList<string> armedIds = pausePointSide?.GetArmedMarkerIdsOnMethod(method);
            if (armedIds == null || armedIds.Count == 0)
            {
                return;
            }

            IReadOnlyList<string> suppressedIds =
                pausePointSide.GetSuppressedMarkerIdsOnMethod(method) ?? Array.Empty<string>();

            // The same method can be patched twice in one run (duplicate file inputs,
            // re-applied edits); the aggregated warning must list each marker id once.
            foreach (string armedId in armedIds)
            {
                bool suppressed = false;
                for (int index = 0; index < suppressedIds.Count; index++)
                {
                    if (suppressedIds[index] == armedId)
                    {
                        suppressed = true;
                        break;
                    }
                }

                if (suppressed)
                {
                    if (!suppressedPausePointIds.Contains(armedId))
                    {
                        suppressedPausePointIds.Add(armedId);
                    }
                }
                else if (!retargetedPausePointIds.Contains(armedId))
                {
                    retargetedPausePointIds.Add(armedId);
                }
            }
        }

    }
}
