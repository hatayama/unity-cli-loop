using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Runs a reload together with the steps that have to follow every one of them, whoever started
    /// it.
    /// </summary>
    internal static class HotReloadApplyRunner
    {
        /// <summary>
        /// Applies <paramref name="files"/>. Call it on the main thread; it also ends there. Report
        /// everything it returns: what could not be restored is named by one run only.
        /// </summary>
        /// <param name="isDefaultSelection">Whether the files were chosen because they changed, not named by somebody.</param>
        /// <param name="excludedSiblingPaths">The files the reload must not bring back by itself.</param>
        internal static async Task<HotReloadApplyRun> RunAsync(
            HotReloadServices services,
            IReadOnlyList<string> files,
            bool isDefaultSelection,
            IReadOnlyCollection<string> excludedSiblingPaths,
            CancellationToken ct)
        {
            HotReloadOrchestratorResult result = await services.Orchestrator
                .RunAsync(
                    files,
                    contentPathOverride: null,
                    ct,
                    isDefaultSelection: isDefaultSelection,
                    excludedSiblingPaths: excludedSiblingPaths)
                .ConfigureAwait(false);
            // Why switch back: SessionState for Play-entry drop recovery is a Unity Editor API.
            await MainThreadSwitcher.SwitchToMainThread(ct);
            IReadOnlyList<string> rewireFields = HotReloadPlayModeEntryDropRecorder.NotifyApplyRecovered(
                result.Methods,
                result.IntroducedTypes,
                result.AddedFields);
            HotReloadCompanionSourceSessionStore.Save(services.Domain.CompanionSources);
            // Refreshed for the same reason --status refreshes, and only after the switch above:
            // resolving a host reads the loaded scenes, which only the main thread may do.
            services.WiredValueRestoreRefresh.Run();
            return new HotReloadApplyRun(
                result,
                rewireFields,
                services.WiredValuePersistence.TakeUnreportedFailures());
        }
    }

    /// <summary>
    /// What a reload did, and what it leaves for whoever reads its answer to do.
    /// </summary>
    internal sealed class HotReloadApplyRun
    {
        internal HotReloadApplyRun(
            HotReloadOrchestratorResult result,
            IReadOnlyList<string> rewireFields,
            IReadOnlyList<HotReloadWiredValueRestoreFailure> unrestoredWiredValues)
        {
            Result = result ?? throw new ArgumentNullException(nameof(result));
            RewireFields = rewireFields ?? throw new ArgumentNullException(nameof(rewireFields));
            UnrestoredWiredValues = unrestoredWiredValues ?? throw new ArgumentNullException(nameof(unrestoredWiredValues));
        }

        internal HotReloadOrchestratorResult Result { get; }

        /// <summary>The added fields whose wired values a domain reload has discarded.</summary>
        internal IReadOnlyList<string> RewireFields { get; }

        internal IReadOnlyList<HotReloadWiredValueRestoreFailure> UnrestoredWiredValues { get; }
    }
}
