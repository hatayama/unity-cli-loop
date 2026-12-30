using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// End-to-end hot-reload pipeline: resolve every file's assembly, group the files of one
    /// assembly, run each group, and merge the per-file results in input order.
    /// </summary>
    internal sealed class HotReloadOrchestrator : IHotReloadOrchestrator
    {
        private readonly HotReloadGroupProcessor _groupProcessor;
        private readonly HotReloadInputFileResolver _inputFileResolver;
        private readonly HotReloadDeferredInputClassifier _deferredInputClassifier;
        private readonly HotReloadSiblingRebindReporter _siblingRebindReporter;
        private readonly IHotReloadPackageRootCapture _packageRootCapture;
        private readonly HotReloadDomain _domain;
        private readonly HotReloadPatcher _patcher;
        private readonly HotReloadUnityMessageForwarding _unityMessageForwarding;
        private readonly HotReloadWarmUp _warmUp;
        private readonly HotReloadCompiledCallers _compiledCallers;
        private readonly HotReloadInlinedCallers _inlinedCallers;

        internal HotReloadOrchestrator(
            HotReloadDomain domain,
            HotReloadPatcher patcher,
            HotReloadGroupProcessor groupProcessor,
            HotReloadInputFileResolver inputFileResolver,
            HotReloadDeferredInputClassifier deferredInputClassifier,
            HotReloadSiblingRebindReporter siblingRebindReporter,
            IHotReloadPackageRootCapture packageRootCapture,
            HotReloadUnityMessageForwarding unityMessageForwarding,
            HotReloadWarmUp warmUp,
            HotReloadCompiledCallers compiledCallers,
            HotReloadInlinedCallers inlinedCallers)
        {
            Debug.Assert(domain != null, "domain must not be null.");
            Debug.Assert(patcher != null, "patcher must not be null.");
            Debug.Assert(groupProcessor != null, "groupProcessor must not be null.");
            Debug.Assert(inputFileResolver != null, "inputFileResolver must not be null.");
            Debug.Assert(deferredInputClassifier != null, "deferredInputClassifier must not be null.");
            Debug.Assert(siblingRebindReporter != null, "siblingRebindReporter must not be null.");
            Debug.Assert(packageRootCapture != null, "packageRootCapture must not be null.");
            Debug.Assert(
                unityMessageForwarding != null, "unityMessageForwarding must not be null.");
            Debug.Assert(warmUp != null, "warmUp must not be null.");
            Debug.Assert(compiledCallers != null, "compiledCallers must not be null.");
            Debug.Assert(inlinedCallers != null, "inlinedCallers must not be null.");
            _domain = domain;
            _patcher = patcher;
            _groupProcessor = groupProcessor;
            _inputFileResolver = inputFileResolver;
            _deferredInputClassifier = deferredInputClassifier;
            _siblingRebindReporter = siblingRebindReporter;
            _packageRootCapture = packageRootCapture;
            _unityMessageForwarding = unityMessageForwarding;
            _warmUp = warmUp;
            _compiledCallers = compiledCallers;
            _inlinedCallers = inlinedCallers;
        }

        /// <summary>
        /// Runs hot reload for each path in <paramref name="files"/>.
        /// <paramref name="contentPathOverride"/> is test-only: when set, the worker reads that
        /// path while assembly resolution still uses <paramref name="files"/> (so edited copies
        /// can live under <c>Library/UloopHotReload/TestSources/</c> without provoking AssetDatabase).
        /// <paramref name="contentPathOverrideByFile"/> is the per-file form of that hook, keyed by
        /// the entry in <paramref name="files"/>; it wins over the single override.
        /// <paramref name="isDefaultSelection"/> marks every input as chosen from compile snapshots,
        /// which lets a group leave out a selected file the caller never named.
        /// <paramref name="excludedSiblingPaths"/> names files that are not brought back even if they
        /// hold active changes.
        /// </summary>
        public async Task<HotReloadOrchestratorResult> RunAsync(
            IReadOnlyList<string> files,
            string contentPathOverride,
            CancellationToken ct,
            IReadOnlyDictionary<string, string> contentPathOverrideByFile = null,
            bool isDefaultSelection = false,
            IReadOnlyCollection<string> excludedSiblingPaths = null)
        {
            Debug.Assert(files != null, "files must not be null.");
            Debug.Assert(files.Count > 0, "files must not be empty.");

            string correlationId = VibeLogger.GenerateCorrelationId();
            Stopwatch total = Stopwatch.StartNew();
            HotReloadRunTiming timing = new HotReloadRunTiming();
            using HotReloadCompiledCallersRun compiledCallersRun =
                await BeginCompiledCallersRunAsync(timing).ConfigureAwait(false);

            using (timing.MeasureDetail(HotReloadConstants.TimingDetailStepMainThreadSwitch))
            {
                // CompilationPipeline / Application.dataPath require the Unity main thread, and the
                // groups cannot be planned before every file knows which assembly it compiles into.
                await MainThreadSwitcher.SwitchToMainThread(ct);
            }

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            using (timing.MeasureDetail(HotReloadConstants.TimingDetailStepPackageRoots))
            {
                // Why after the switch: PackageInfo is main-thread only, and script paths are
                // normalized against these roots later on the background threads this run switches to.
                _packageRootCapture.CaptureCurrent();
            }

            // Why after the switch: the accumulator has to read the Auto Refresh hold flag out of
            // SessionState, which is a main-thread API.
            HotReloadRunAccumulator run =
                new HotReloadRunAccumulator(
                    _domain,
                    _patcher,
                    _unityMessageForwarding,
                    HotReloadAutoRefreshHold.IsHeld);

            HotReloadInputResolutionSlot[] slots = new HotReloadInputResolutionSlot[files.Count];
            for (int index = 0; index < slots.Length; index++)
            {
                slots[index] = new HotReloadInputResolutionSlot();
            }

            List<(int InputIndex, string AssemblyName, string ProjectRelativePath)> plannerInput =
                new List<(int InputIndex, string AssemblyName, string ProjectRelativePath)>();
            using (timing.MeasureDetail(HotReloadConstants.TimingDetailStepResolveInputs))
            {
                for (int index = 0; index < files.Count; index++)
                {
                    ct.ThrowIfCancellationRequested();
                    _inputFileResolver.ResolveInputFile(
                        files[index],
                        index,
                        contentPathOverride,
                        contentPathOverrideByFile,
                        correlationId,
                        run,
                        slots[index],
                        plannerInput);
                }
            }

            using (timing.MeasureDetail(HotReloadConstants.TimingDetailStepWarmUpTargets))
            {
                // Why here: the assembly names are known once the inputs are resolved, and the next
                // domain's warm-up reads them before any run of that domain.
                HotReloadWarmUpTargetLedger.Record(projectRoot, CollectDistinctAssemblyNames(plannerInput));
            }

            IReadOnlyList<HotReloadFileGroupPlan> plans;
            // Why the excluded files count as in the run: a file that is in it is not brought back.
            HashSet<string> pathsInRun = new HashSet<string>(
                excludedSiblingPaths ?? Array.Empty<string>(),
                HotReloadSourcePathNormalizer.ProjectRelativePathComparer());
            IReadOnlyList<HotReloadDeferredInputPlan> classifiedPlans;
            using (timing.MeasureDetail(HotReloadConstants.TimingDetailStepPlan))
            {
                MarkDefaultSelectedInputs(slots, isDefaultSelection);
                plans = HotReloadFileGroupPlanner.Plan(plannerInput);
                for (int pathIndex = 0; pathIndex < slots.Length; pathIndex++)
                {
                    if (!string.IsNullOrEmpty(slots[pathIndex].ResultPath))
                    {
                        pathsInRun.Add(slots[pathIndex].ResultPath);
                    }
                }

                classifiedPlans = _deferredInputClassifier.ClassifyAllDeferredPlans(plans, slots);
            }

            List<(string Path, HotReloadFileProcessResult Result)> extraResults =
                new List<(string Path, HotReloadFileProcessResult Result)>();
            int groupCount = 0;
            for (int planIndex = 0; planIndex < plans.Count; planIndex++)
            {
                ct.ThrowIfCancellationRequested();
                HotReloadFileGroupPlan plan = plans[planIndex];
                if (classifiedPlans[planIndex].IsAllDeferred)
                {
                    continue;
                }

                bool isLastChangedGroup;
                List<int> inputIndexes = new List<int>(plan.InputIndexes);
                using (timing.MeasureDetail(HotReloadConstants.TimingDetailStepPlan))
                {
                    isLastChangedGroup = _siblingRebindReporter.IsLastChangedPlanForAssembly(
                        plans,
                        classifiedPlans,
                        planIndex);
                    if (isLastChangedGroup)
                    {
                        _deferredInputClassifier.AppendUniqueDeferredInputIndexes(
                            plans,
                            classifiedPlans,
                            planIndex,
                            slots,
                            inputIndexes);
                    }
                }

                groupCount++;
                await ProcessPlannedGroupAsync(
                        inputIndexes,
                        slots,
                        correlationId,
                        timing,
                        ct,
                        pathsInRun,
                        contentPathOverrideByFile,
                        isLastChangedGroup,
                        extraResults,
                        run,
                        compiledCallersRun)
                    .ConfigureAwait(false);
            }

            // Why after every changed plan: an earlier all-deferred plan must not fill its
            // slots before the last changed group can absorb its unique callers.
            using (timing.MeasureDetail(HotReloadConstants.TimingDetailStepPlan))
            {
                for (int planIndex = 0; planIndex < plans.Count; planIndex++)
                {
                    if (classifiedPlans[planIndex].IsAllDeferred)
                    {
                        _deferredInputClassifier.ApplyDeferredAlreadyActive(plans[planIndex], slots);
                    }
                }
            }

            for (int index = 0; index < files.Count; index++)
            {
                run.Add(slots[index].ResultPath, slots[index].Result);
            }

            for (int extraIndex = 0; extraIndex < extraResults.Count; extraIndex++)
            {
                run.AddReappliedSibling(extraResults[extraIndex].Path, extraResults[extraIndex].Result);
            }

            using (timing.MeasureDetail(HotReloadConstants.TimingDetailStepRecordSourceHashes))
            {
                run.RecordAppliedSourceHashes();
            }

            using (timing.MeasureDetail(HotReloadConstants.TimingDetailStepRemovedMembers))
            {
                run.DisplayedRemovedMembers.ApplyTo(_patcher);
            }

            using (timing.MeasureDetail(HotReloadConstants.TimingDetailStepMainThreadSwitch))
            {
                await MainThreadSwitcher.SwitchToMainThread(ct);
            }

            using (timing.MeasureDetail(HotReloadConstants.TimingDetailStepInlinedCallers))
            {
                // Why after the last group: a caller rebuilt before every edit is in place would copy
                // a body that a later group is about to patch.
                run.InlinedCallersWarning =
                    _inlinedCallers.Refresh(projectRoot, compiledCallersRun, correlationId);
            }

            using (timing.MeasureDetail(HotReloadConstants.TimingDetailStepCallerNotes))
            {
                run.ApplyOneShotCallerNotes(
                    requests => compiledCallersRun.BuildOneShotCallerNotes(projectRoot, requests, correlationId));
            }

            using (timing.MeasureDetail(HotReloadConstants.TimingDetailStepMainThreadSwitch))
            {
                await MainThreadSwitcher.SwitchToMainThread(ct);
            }

            HotReloadTimingBreakdown breakdown = timing.Complete(total.ElapsedMilliseconds);
            HotReloadOrchestratorLog.LogHotReloadTimingDetail(
                HotReloadTimingDetailPayload.Build(breakdown, timing.Details, groupCount),
                correlationId);
            HotReloadOrchestratorResult result = run.BuildResult(correlationId, breakdown);
            compiledCallersRun.End(correlationId);
            return result;
        }

        // Yields to the background work that may be reading a dll this run is about to read, and
        // begins the compiled-caller run once nothing reads any more.
        private async Task<HotReloadCompiledCallersRun> BeginCompiledCallersRunAsync(HotReloadRunTiming timing)
        {
            using (timing.MeasureDetail(HotReloadConstants.TimingDetailStepWarmUpYield))
            {
                // Why first: the warm-up may be reading a dll this run is about to read; waiting for
                // that one item here is cheaper than contending for the cache lock inside the run.
                await _warmUp.YieldToRunAsync().ConfigureAwait(false);
                return await _compiledCallers.BeginRunAsync().ConfigureAwait(false);
            }
        }

        // Why on the inputs only: a re-applied sibling joins a group later and was never selected,
        // so it keeps the flag unset even in a default-selection run.
        private static List<string> CollectDistinctAssemblyNames(
            List<(int InputIndex, string AssemblyName, string ProjectRelativePath)> plannerInput)
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            List<string> names = new List<string>();
            foreach ((int InputIndex, string AssemblyName, string ProjectRelativePath) input in plannerInput)
            {
                if (!string.IsNullOrEmpty(input.AssemblyName) && seen.Add(input.AssemblyName))
                {
                    names.Add(input.AssemblyName);
                }
            }

            return names;
        }

        private void MarkDefaultSelectedInputs(HotReloadInputResolutionSlot[] slots, bool isDefaultSelection)
        {
            foreach (HotReloadInputResolutionSlot slot in slots)
            {
                // An input that failed resolution has no group file and never joins a group.
                if (slot.GroupFile != null)
                {
                    slot.GroupFile.IsDefaultSelected = isDefaultSelection;
                }
            }
        }

        private async Task ProcessPlannedGroupAsync(
            IReadOnlyList<int> inputIndexes,
            HotReloadInputResolutionSlot[] slots,
            string correlationId,
            HotReloadRunTiming timing,
            CancellationToken ct,
            HashSet<string> pathsInRun,
            IReadOnlyDictionary<string, string> contentPathOverrideByFile,
            bool isLastGroupOfAssembly,
            List<(string Path, HotReloadFileProcessResult Result)> extraResults,
            HotReloadRunAccumulator run,
            HotReloadCompiledCallersRun compiledCallersRun)
        {
            Debug.Assert(inputIndexes != null && inputIndexes.Count > 0, "A group must hold a file.");
            List<HotReloadGroupFile> filesOfGroup = new List<HotReloadGroupFile>(inputIndexes.Count);
            foreach (int inputIndex in inputIndexes)
            {
                filesOfGroup.Add(slots[inputIndex].GroupFile);
            }

            int inputCount = inputIndexes.Count;
            using (timing.MeasureDetail(HotReloadConstants.TimingDetailStepActiveSiblings))
            {
                if (isLastGroupOfAssembly)
                {
                    _siblingRebindReporter.AppendActiveSiblingsToGroup(
                        filesOfGroup,
                        pathsInRun,
                        contentPathOverrideByFile,
                        run,
                        _inputFileResolver);
                }
            }

            // Why ConfigureAwait(false): UnityCliLoopTool forbids capturing Unity's
            // SynchronizationContext across awaits — while Play Mode is paused that context
            // does not run continuations, so a true resume would hang the tool forever.
            // ProcessGroupAsync switches back via MainThreadSwitcher (EditorApplication.update
            // queue) before any main-thread-only editor API or Harmony patch.
            IReadOnlyList<HotReloadFileProcessResult> groupResults =
                await _groupProcessor.ProcessGroupAsync(filesOfGroup, compiledCallersRun, correlationId, timing, ct)
                    .ConfigureAwait(false);
            Debug.Assert(
                groupResults.Count == filesOfGroup.Count,
                "A group must report one result per file, including re-applied siblings.");
            for (int position = 0; position < inputIndexes.Count; position++)
            {
                slots[inputIndexes[position]].Result = groupResults[position];
            }

            for (int position = inputCount; position < filesOfGroup.Count; position++)
            {
                extraResults.Add((filesOfGroup[position].ProjectRelativePath, groupResults[position]));
            }

            if (isLastGroupOfAssembly)
            {
                _siblingRebindReporter.AddSiblingRebindResultWarnings(
                    filesOfGroup,
                    inputCount,
                    groupResults,
                    run);
            }
        }
    }
}
