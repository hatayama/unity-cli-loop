using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;

using io.github.hatayama.UnityCliLoop.ToolContracts;

using UnityCompilationAssembly = UnityEditor.Compilation.Assembly;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Looks for saved scripts on another thread, after it has read on the main thread what only that
    /// one may read.
    /// </summary>
    internal sealed class HotReloadSavedSourceLook
    {
        // Named in the log entries of the source snapshot capture, next to the triggers in
        // HotReloadConstants.
        private const string SnapshotCaptureTrigger = "on_save";

        private readonly string _projectRoot;
        private readonly Task _assemblyListReady;
        private readonly Func<HotReloadServices> _getServices;
        private readonly Func<IReadOnlyList<UnityCompilationAssembly>> _readAssemblies;
        private readonly Func<HotReloadCompileStart> _readCompileStart;
        private readonly Func<Func<HotReloadSavedSources>, Task<HotReloadSavedSources>> _runInBackground;
        private readonly HotReloadSavedSourceFinder _finder;

        private IReadOnlyList<UnityCompilationAssembly> _assemblies;
        private HotReloadCompiledScripts _compiled;

        /// <param name="projectRoot">The absolute root of the project.</param>
        /// <param name="assemblyListReady">Ends when the domain's attempt to rebuild the assembly list has ended, and never fails.</param>
        /// <param name="getServices">The hot-reload services installed now.</param>
        /// <param name="readAssemblies">The assemblies of the last compile, the same list as long as there was no other one; empty while Unity compiles.</param>
        /// <param name="readCompileStart">When that compile started.</param>
        /// <param name="runInBackground">Runs the comparison on another thread.</param>
        internal HotReloadSavedSourceLook(
            string projectRoot,
            Task assemblyListReady,
            Func<HotReloadServices> getServices,
            Func<IReadOnlyList<UnityCompilationAssembly>> readAssemblies,
            Func<HotReloadCompileStart> readCompileStart,
            Func<Func<HotReloadSavedSources>, Task<HotReloadSavedSources>> runInBackground)
        {
            _projectRoot = projectRoot ?? throw new ArgumentNullException(nameof(projectRoot));
            _assemblyListReady = assemblyListReady ?? throw new ArgumentNullException(nameof(assemblyListReady));
            _getServices = getServices ?? throw new ArgumentNullException(nameof(getServices));
            _readAssemblies = readAssemblies ?? throw new ArgumentNullException(nameof(readAssemblies));
            _readCompileStart = readCompileStart ?? throw new ArgumentNullException(nameof(readCompileStart));
            _runInBackground = runInBackground ?? throw new ArgumentNullException(nameof(runInBackground));
            _finder = new HotReloadSavedSourceFinder(projectRoot, () => DateTime.UtcNow);
        }

        /// <summary>
        /// Looks once. Call it on the main thread, and again only when the look before has ended.
        /// </summary>
        internal async Task<HotReloadSavedSources> FindAsync()
        {
            // Why wait: asking for the list before it is rebuilt makes Unity build it on the main thread.
            await _assemblyListReady.ConfigureAwait(false);
            await MainThreadSwitcher.SwitchToMainThread();
            HotReloadServices services = _getServices();
            await services.SourceSnapshotCapture.EnsureCapturedAsync(SnapshotCaptureTrigger).ConfigureAwait(false);
            await MainThreadSwitcher.SwitchToMainThread();
            HotReloadCompiledScripts compiled = ReadCompiledScripts();
            IReadOnlyCollection<string> reloadedPaths = ListReloadedPaths(services.Domain);
            HotReloadSavedSources found = await _runInBackground(() => Compare(compiled, reloadedPaths)).ConfigureAwait(false);
            // Why end on the main thread, although nothing here needs it: the switch wakes an Editor in
            // the background, whose next update could otherwise be a tenth of a second away.
            await MainThreadSwitcher.SwitchToMainThread();
            return found;
        }

        // Why the files with active changes too: hot reload keeps no record of a file of which only a new
        // type is live.
        private static IReadOnlyCollection<string> ListReloadedPaths(HotReloadDomain domain)
        {
            HashSet<string> paths = new HotReloadDomainCarriedInLookup(domain).ListActivePaths();
            paths.UnionWith(domain.AppliedSources.ListAppliedSourcePaths());
            return paths;
        }

        // Why by the identity of the list: it is dropped when a compile starts or an import changes
        // the scripts, and is otherwise the same one.
        private HotReloadCompiledScripts ReadCompiledScripts()
        {
            IReadOnlyList<UnityCompilationAssembly> assemblies = _readAssemblies();
            // Why the last compile stays: Unity names no assemblies while it compiles, and compared with
            // none every edit that is not live would look taken back.
            bool isCompiling = assemblies.Count == 0 && _compiled != null;
            if (!isCompiling && !ReferenceEquals(assemblies, _assemblies))
            {
                _compiled = HotReloadCompiledScripts.Read(_projectRoot, assemblies, _readCompileStart());
                _assemblies = assemblies;
            }

            return _compiled;
        }

        private HotReloadSavedSources Compare(
            HotReloadCompiledScripts compiled,
            IReadOnlyCollection<string> reloadedPaths)
        {
            Stopwatch watch = Stopwatch.StartNew();
            IReadOnlyList<HotReloadSavedSource> found = _finder.Find(compiled, reloadedPaths);
            return new HotReloadSavedSources(found, watch.Elapsed.TotalSeconds);
        }
    }
}
