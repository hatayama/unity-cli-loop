using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Runs hot reload for a set of files end to end. The tool depends on this rather than on the
    /// production pipeline, so a test can put the tool through a run it decides the result of.
    /// </summary>
    internal interface IHotReloadOrchestrator
    {
        /// <param name="isDefaultSelection">True when the files were chosen from compile snapshots
        /// because the caller omitted them.</param>
        /// <param name="excludedSiblingPaths">The project-relative paths of files the run must not bring
        /// back by itself, also when they hold active changes, which then stay as they are; null for none.</param>
        Task<HotReloadOrchestratorResult> RunAsync(
            IReadOnlyList<string> files,
            string contentPathOverride,
            CancellationToken ct,
            IReadOnlyDictionary<string, string> contentPathOverrideByFile = null,
            bool isDefaultSelection = false,
            IReadOnlyCollection<string> excludedSiblingPaths = null);
    }
}
