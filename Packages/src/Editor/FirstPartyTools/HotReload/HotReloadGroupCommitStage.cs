using System;
using System.Collections.Generic;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The commit point of a group run: the last refusal a run can still take without having
    /// changed the domain, and everything the run does once it is past that point.
    /// </summary>
    internal sealed class HotReloadGroupCommitStage
    {
        private readonly HotReloadDomain _domain;
        private readonly HotReloadGroupProcessorDependencies _dependencies;
        private readonly HotReloadFileEntryApplier _fileEntryApplier;
        private readonly HotReloadEntryApplier _entryApplier;
        private readonly HotReloadGroupCommitPolicy _commitPolicy;
        private readonly HotReloadRetainedTypePatchReverter _retainedTypePatchReverter;

        internal HotReloadGroupCommitStage(
            HotReloadDomain domain,
            HotReloadGroupProcessorDependencies dependencies,
            HotReloadFileEntryApplier fileEntryApplier,
            HotReloadEntryApplier entryApplier,
            HotReloadGroupCommitPolicy commitPolicy,
            HotReloadRetainedTypePatchReverter retainedTypePatchReverter)
        {
            Debug.Assert(domain != null, "domain must not be null.");
            Debug.Assert(dependencies != null, "dependencies must not be null.");
            Debug.Assert(fileEntryApplier != null, "fileEntryApplier must not be null.");
            Debug.Assert(entryApplier != null, "entryApplier must not be null.");
            Debug.Assert(commitPolicy != null, "commitPolicy must not be null.");
            Debug.Assert(
                retainedTypePatchReverter != null,
                "retainedTypePatchReverter must not be null.");
            _domain = domain;
            _dependencies = dependencies;
            _fileEntryApplier = fileEntryApplier;
            _entryApplier = entryApplier;
            _commitPolicy = commitPolicy;
            _retainedTypePatchReverter = retainedTypePatchReverter;
        }

        internal bool HoldsUnresolvedFile(IReadOnlyList<HotReloadPreparedGroupFile> preparedFiles)
        {
            foreach (HotReloadPreparedGroupFile prepared in preparedFiles)
            {
                if (prepared.Kind == HotReloadGroupFilePreparationKind.ResolutionFailed)
                {
                    return true;
                }
            }

            return false;
        }

        // The group result of a run the preflight refused: the file that failed reports the same
        // resolution failure the apply step would have reported for it, and every sibling is left
        // unapplied because the group is atomic on this side of the commit point.
        internal List<HotReloadFileProcessResult> BuildResolutionFailedResults(
            HotReloadApplyContext context,
            IReadOnlyList<HotReloadPreparedGroupFile> preparedFiles)
        {
            HotReloadFileEntryApplier.MarkGroupRefused(context.Files);
            List<HotReloadFileProcessResult> results =
                new List<HotReloadFileProcessResult>(preparedFiles.Count);
            foreach (HotReloadPreparedGroupFile prepared in preparedFiles)
            {
                if (prepared.Kind == HotReloadGroupFilePreparationKind.ResolutionFailed)
                {
                    results.Add(_fileEntryApplier.BuildResolutionFailedResult(
                        context, prepared.File, prepared.Resolution));
                    continue;
                }

                results.Add(_fileEntryApplier.BuildUnappliedResult(prepared.File));
            }

            return results;
        }

        /// <summary>
        /// The commit point of a group run and everything that follows it: the introduced types
        /// become active, the patches this run supersedes are peeled, and the resolved entries are
        /// applied. A failure after the commit point leaves the types active and fails methods.
        /// A run that leaves a body the prepared artifact stubs unpatched is refused before it.
        /// </summary>
        internal IReadOnlyList<HotReloadFileProcessResult> Commit(
            HotReloadApplyContext context,
            HotReloadSignatureChangeGate.SignatureChangeGateResult gateResult,
            HotReloadGroupCompileResult compile,
            IReadOnlyList<HotReloadPreparedGroupFile> preparedFiles)
        {
            IReadOnlyList<HotReloadGroupFile> files = context.Files;
            HotReloadPreparedIntroducedTypes prepared = context.PreparedIntroducedTypes;
            if (prepared != null)
            {
                // Why here and not per file: whether a stub is patched depends on every file of
                // the group, and this is the last point at which refusing changes nothing.
                List<HotReloadIntroducedTypeOutcome> uncoveredTypes =
                    HotReloadStubbedMemberCoverage.FindUncoveredTypes(prepared.Artifact, preparedFiles);
                if (uncoveredTypes.Count > 0)
                {
                    HotReloadIntroducedTypeOutcomeSink.Append(files, uncoveredTypes);
                    return _fileEntryApplier.BuildRefusedGroupResults(files);
                }

                _domain.IntroducedTypes.Activate(prepared.Artifact);
                // Why after the activation and not at preparation: only a type the boundary
                // published is introduced, so a run that never reached here must report none.
                HotReloadIntroducedTypeOutcomeSink.Append(files, BuildIntroducedRows(prepared.Artifact));
            }

            bool commitsIntroducedTypes =
                _commitPolicy.CommitsIntroducedTypes(prepared, files[0].AssemblyName);
            if (commitsIntroducedTypes)
            {
                _entryApplier.RevertUnchangedPatchesPerFile(
                    files,
                    HotReloadWorkerRowsByFile.Build(context.WorkerOutput, context.ProjectRelativePaths));
                // Why two peels and not one: a method whose body the compiled assembly already
                // runs is an unchanged method of this run's worker output, but a method whose body
                // a retained artifact already runs belongs to a declaration the preparation bound,
                // so the leftover patches of the two are known from different places.
                _retainedTypePatchReverter.RevertRestoredBodiesPerFile(
                    files,
                    context.WorkerInput.targetAssemblyName,
                    context.WorkerInput.targetAssemblyMvid);
            }

            if (preparedFiles == null)
            {
                // The empty-entries generation clear a run that commits types deferred past the
                // commit point, because clearing it before the boundary would mutate the domain
                // a failed recheck can no longer undo. A run without types already cleared.
                if (commitsIntroducedTypes)
                {
                    _commitPolicy.ClearEmptyFileGenerations(context);
                }

                return _fileEntryApplier.BuildUnappliedGroupResults(files);
            }

            IReadOnlyList<HotReloadFileProcessResult> results = _dependencies.ApplyPreparedEntries(
                context,
                compile.CompileResult,
                preparedFiles);
            RecordSupersededSignaturesAfterApply(context, gateResult.GatedReplacementMethodKeys);
            return results;
        }

        private List<HotReloadIntroducedTypeOutcome> BuildIntroducedRows(
            HotReloadIntroducedTypeArtifact artifact)
        {
            List<HotReloadIntroducedTypeOutcome> rows =
                new List<HotReloadIntroducedTypeOutcome>(artifact.Descriptors.Count);
            foreach (HotReloadIntroducedTypeDescriptor descriptor in artifact.Descriptors)
            {
                rows.Add(
                    HotReloadIntroducedTypeOutcome.Introduced(
                        descriptor.MetadataName.Value,
                        descriptor.OriginalAssemblyName,
                        descriptor.OwnerProjectRelativePath));
            }

            return rows;
        }

        // Why per file: a group applies file by file, so only the rows that actually reached
        // Harmony may claim their removed signatures were superseded. A partly applied file
        // patches some rows and leaves the rest failed or file-atomically skipped.
        private void RecordSupersededSignaturesAfterApply(
            HotReloadApplyContext context,
            IReadOnlyCollection<string> gatedReplacementMethodKeys)
        {
            for (int index = 0; index < context.Files.Count; index++)
            {
                HotReloadGroupFile file = context.Files[index];
                Debug.Assert(file.FileOutput != null, "Every file must carry its worker output row.");
                HotReloadSupersededSignatureRecorder.RecordFromAppliedEntries(
                    _domain,
                    file.ProjectRelativePath,
                    file.Sinks.AppliedEntries,
                    file.FileOutput.removedMethodSignatures
                        ?? Array.Empty<TransformWorkerRemovedMethodSignatureDto>(),
                    gatedReplacementMethodKeys);
            }
        }
    }
}
