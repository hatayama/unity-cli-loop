using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Opens a hot-reload services replacement for a test that has to substitute one collaborator.
    /// </summary>
    /// <remarks>
    /// Why one place: the collaborators a test replaces are constructor arguments now, so every
    /// substitution builds a whole services graph. These helpers stay separate from
    /// <see cref="HotReloadDomainTestScope"/>: they substitute one collaborator on the installed
    /// graph, while the domain scope brings a whole graph of its own.
    /// </remarks>
    internal static class HotReloadServicesTestScope
    {
        /// <summary>Replaces the group-run stages, leaving every other collaborator production.</summary>
        internal static IDisposable BeginWithDependencies(
            Func<HotReloadGroupStageCollaborators, HotReloadGroupProcessorDependencies>
                buildDependencies)
        {
            HotReloadServices installed = HotReloadCompositionRoot.Services;
            return BeginWith(
                installed.EditorStateSnapshotCapture,
                installed.TransformWorkerClient.Host,
                buildDependencies,
                new HotReloadApplicationPlayModeQuery());
        }

        /// <summary>
        /// The production stages with <paramref name="beforeCommit"/> run between the compile of a reload and
        /// its commit, which is the last instant something else can invalidate a run that has applied nothing
        /// yet.
        /// </summary>
        internal static HotReloadGroupProcessorDependencies CreateDependenciesWithActionBeforeCommit(
            HotReloadGroupStageCollaborators collaborators,
            Action beforeCommit)
        {
            return HotReloadGroupProcessorDependencies.Create(
                files => HotReloadGroupProcessor.TryAppendNewSourceMembershipFailure(collaborators, files),
                (files, input, ct) =>
                    HotReloadIntroducedTypePreparation.PrepareAsync(collaborators, files, input, ct),
                HotReloadCompositionRoot.Services.TransformWorkerClient.RunAsync,
                async (context, ct) =>
                {
                    HotReloadGroupGateAndCompileResult gateAndCompile =
                        await HotReloadGroupProcessor.GateAndCompileAsync(collaborators, context, ct);
                    beforeCommit();
                    return gateAndCompile;
                },
                (context, compileResult, entriesToPatch) => HotReloadGroupEntryPreparation.PrepareGroup(
                    collaborators, context, compileResult, entriesToPatch),
                HotReloadCompositionRoot.Services.EntryApplier.ApplyPreparedEntries);
        }

        /// <summary>Replaces the Editor state the new-source admission path reads.</summary>
        internal static IDisposable BeginWithEditorState(IHotReloadEditorStateSnapshotCapture capture)
        {
            return BeginWith(
                capture,
                HotReloadCompositionRoot.Services.TransformWorkerClient.Host,
                HotReloadGroupProcessorDependencies.CreateProduction,
                new HotReloadApplicationPlayModeQuery());
        }

        /// <summary>Replaces the run the tool applies through.</summary>
        internal static IDisposable BeginWithOrchestrator(IHotReloadOrchestrator orchestrator)
        {
            return HotReloadCompositionRoot.BeginReplacement(
                HotReloadCompositionRoot.Services.WithOrchestrator(orchestrator));
        }

        /// <summary>Replaces the changed-file report the tool selects omitted files from.</summary>
        internal static IDisposable BeginWithChangeDetector(IHotReloadChangeDetector changeDetector)
        {
            return HotReloadCompositionRoot.BeginReplacement(
                HotReloadCompositionRoot.Services.WithChangeDetector(changeDetector));
        }

        /// <summary>Replaces the capture the tool makes sure of before it reads a source snapshot.</summary>
        internal static IDisposable BeginWithSourceSnapshotCapture(HotReloadSourceSnapshotCapture capture)
        {
            return HotReloadCompositionRoot.BeginReplacement(
                HotReloadCompositionRoot.Services.WithSourceSnapshotCapture(capture));
        }

        /// <summary>Replaces the transform worker host the client routes through.</summary>
        internal static IDisposable BeginWithWorkerHost(TransformWorkerHost host)
        {
            return BeginWith(
                HotReloadCompositionRoot.Services.EditorStateSnapshotCapture,
                host,
                HotReloadGroupProcessorDependencies.CreateProduction,
                new HotReloadApplicationPlayModeQuery());
        }

        /// <summary>
        /// Replaces the Play Mode the proxy attacher reads, so an EditMode test can watch the
        /// installed forwarding do what it does while the Editor is playing.
        /// </summary>
        internal static IDisposable BeginWithPlayModeQuery(IHotReloadPlayModeQuery playModeQuery)
        {
            return BeginWith(
                HotReloadCompositionRoot.Services.EditorStateSnapshotCapture,
                HotReloadCompositionRoot.Services.TransformWorkerClient.Host,
                HotReloadGroupProcessorDependencies.CreateProduction,
                playModeQuery);
        }

        /// <remarks>
        /// Why the installed domain, harmony and package roots: these helpers substitute a stage
        /// or a capture, not the patch engine, and a second domain would leave the test asserting
        /// against generations the run never touched. Why the helpers above pass the installed
        /// collaborators they do not replace: a scope opened inside another one would otherwise
        /// put the enclosing substitution back to production.
        /// </remarks>
        internal static IDisposable BeginWith(
            IHotReloadEditorStateSnapshotCapture editorStateSnapshotCapture,
            TransformWorkerHost transformWorkerHost,
            Func<HotReloadGroupStageCollaborators, HotReloadGroupProcessorDependencies>
                buildDependencies,
            IHotReloadPlayModeQuery playModeQuery)
        {
            HotReloadServices installed = HotReloadCompositionRoot.Services;
            // The capture is main-thread only, and a run inside the scope normalizes script paths
            // against these roots on the background threads it switches to.
            installed.PackageRootCapture.CaptureCurrent();
            // Why stop the installed warm-up: the scope's run yields to that same warm-up, but a
            // test that counts cache reads must not race one already running on a pool thread.
            _ = installed.WarmUp.Shutdown(HotReloadConstants.WarmUpShutdownTriggerTestScope);
            _ = installed.CompiledCallers.StopBackgroundReadsAsync(HotReloadConstants.WarmUpShutdownTriggerTestScope);
            return HotReloadCompositionRoot.BeginReplacement(
                HotReloadCompositionRoot.CreateServices(
                    installed.Domain,
                    installed.Harmony,
                    installed.PackageRootCapture,
                    editorStateSnapshotCapture,
                    transformWorkerHost,
                    buildDependencies,
                    playModeQuery,
                    installed.SourceSnapshotCapture,
                    installed.WarmUp,
                    installed.CompiledCallers));
        }
    }

    /// <summary>
    /// An Editor state a test decides, so the admission path can be shown refusing each state.
    /// </summary>
    internal sealed class HotReloadStubEditorStateSnapshotCapture : IHotReloadEditorStateSnapshotCapture
    {
        internal HotReloadStubEditorStateSnapshotCapture(Func<HotReloadEditorStateSnapshot> capture)
        {
            Capture = capture;
        }

        /// <summary>The state the next capture reports. Settable so a test can change it mid-run.</summary>
        internal Func<HotReloadEditorStateSnapshot> Capture { get; set; }

        public HotReloadEditorStateSnapshot CaptureCurrent()
        {
            return Capture();
        }
    }
    /// <summary>
    /// A changed-file report a test decides, so the omitted-files selection can be driven without
    /// a compile snapshot.
    /// </summary>
    internal sealed class HotReloadStubChangeDetector : IHotReloadChangeDetector
    {
        private readonly Func<HotReloadChangedFileAggregationResult> _detect;

        internal HotReloadStubChangeDetector(Func<HotReloadChangedFileAggregationResult> detect)
        {
            _detect = detect;
        }

        public HotReloadChangedFileAggregationResult Detect()
        {
            return _detect();
        }
    }

    /// <summary>
    /// A run a test decides the result of, so the tool's selection, response and recovery steps
    /// can be exercised without applying anything.
    /// </summary>
    internal sealed class HotReloadStubOrchestrator : IHotReloadOrchestrator
    {
        private readonly Func<IReadOnlyList<string>, CancellationToken, Task<HotReloadOrchestratorResult>> _run;

        internal HotReloadStubOrchestrator(
            Func<IReadOnlyList<string>, CancellationToken, Task<HotReloadOrchestratorResult>> run)
        {
            _run = run;
        }

        // Whether the last run was started as a default selection; null until a run starts.
        internal bool? ReceivedIsDefaultSelection { get; private set; }

        // The files the last run was told not to bring back.
        internal IReadOnlyCollection<string> ReceivedExcludedSiblingPaths { get; private set; }

        public Task<HotReloadOrchestratorResult> RunAsync(
            IReadOnlyList<string> files,
            string contentPathOverride,
            CancellationToken ct,
            IReadOnlyDictionary<string, string> contentPathOverrideByFile = null,
            bool isDefaultSelection = false,
            IReadOnlyCollection<string> excludedSiblingPaths = null)
        {
            ReceivedIsDefaultSelection = isDefaultSelection;
            ReceivedExcludedSiblingPaths = excludedSiblingPaths;
            return _run(files, ct);
        }
    }
}
