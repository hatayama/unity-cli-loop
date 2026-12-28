using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;

using io.github.hatayama.UnityCliLoop.ToolContracts;

using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The package files on disk and the Package Manager operations <see cref="EditedPackagesLoader"/> needs.
    /// Kept behind a port so tests can load packages without the Package Manager.
    /// </summary>
    internal interface IPackageManagerPort
    {
        string ReadPackageFilesFingerprint();

        Dictionary<string, LoadedPackage> ReadLoadedPackages();

        /// <summary>
        /// Whether Unity has loaded every package Packages/manifest.json names, and none of the loaded ones
        /// has an error. Unity loads the packages it can, so a load can end with some of them missing.
        /// </summary>
        bool AreAllPackagesLoaded();

        /// <summary>
        /// Makes Unity load the packages the files on disk ask for and waits until the import and the
        /// script compilation it causes are over. When Unity reloads the domain at the end, the call never
        /// returns.
        /// </summary>
        /// <param name="offline">True to take Unity's errors from the packages it can find without the network.
        /// That needs no registry, but calls a package "not found" when the registry could not be reached.</param>
        /// <param name="ct">Cancellation token.</param>
        Task<PackageLoadOutcome> LoadPackagesAsync(bool offline, CancellationToken ct);
    }

    /// <summary>
    /// Production port over UnityEditor.PackageManager.
    /// </summary>
    internal sealed class UnityPackageManagerPort : IPackageManagerPort
    {
        private static string PackagesDirectory => Path.Combine(UnityCliLoopPathResolver.GetProjectRoot(), "Packages");

        public string ReadPackageFilesFingerprint()
        {
            return PackageFilesFingerprint.Read(PackagesDirectory);
        }

        public Dictionary<string, LoadedPackage> ReadLoadedPackages()
        {
            return ToLoadedPackages(PackageInfo.GetAllRegisteredPackages());
        }

        private static Dictionary<string, LoadedPackage> ToLoadedPackages(IEnumerable<PackageInfo> packages)
        {
            return packages.ToDictionary(
                package => package.name,
                package => new LoadedPackage
                {
                    Version = package.version,
                    Source = $"{package.packageId}|{package.resolvedPath}"
                });
        }

        public bool AreAllPackagesLoaded()
        {
            PackageInfo[] packages = PackageInfo.GetAllRegisteredPackages();
            if (packages.Any(package => package.errors.Length > 0))
            {
                return false;
            }

            return ManifestDependencies.AreAllLoaded(
                File.ReadAllText(Path.Combine(PackagesDirectory, "manifest.json")),
                packages.Select(package => package.name).ToHashSet());
        }

        public async Task<PackageLoadOutcome> LoadPackagesAsync(bool offline, CancellationToken ct)
        {
            // Why here too: loading packages compiles scripts, and that compile can open the same Script
            // Updating Consent dialog the compile itself declines.
            CompileApiUpdaterConsentPatcher.Install();
            CompileApiUpdaterConsentState.BeginCliCompile();
            CompileStartPendingTracker startPendingTracker = new();
            Action<object> onCompilationStarted = _ => startPendingTracker.MarkStarted();
            startPendingTracker.Begin();
            CompilationPipeline.compilationStarted += onCompilationStarted;
            try
            {
                Client.Resolve();
                // Why a first List whose answer is not used: Resolve does not report its end, and Unity hands over
                // the results of Package Manager requests in order. The Package Manager may work on both at once
                // though, so this answer can be older than what Resolve loaded.
                ListRequest end = Client.List(offlineMode: true, includeIndirectDependencies: true);
                int pendingMs = await WaitAsync(end, startPendingTracker, ct).ConfigureAwait(false);
                // Requests are started and the Editor state is read on the main thread only.
                await MainThreadSwitcher.SwitchToMainThread(ct);
                if (pendingMs > 0)
                {
                    return PackageLoadOutcome.WithoutCompileStart(CompileStartPendingDiagnostics.Capture(pendingMs));
                }

                ListRequest wanted = Client.List(offline, includeIndirectDependencies: true);
                pendingMs = await WaitAsync(wanted, startPendingTracker, ct).ConfigureAwait(false);
                // The answer and the loaded packages may only be read on the main thread.
                await MainThreadSwitcher.SwitchToMainThread(ct);
                return pendingMs > 0
                    ? PackageLoadOutcome.WithoutCompileStart(CompileStartPendingDiagnostics.Capture(pendingMs))
                    : PackageLoadOutcome.Finished(ReadErrors(wanted));
            }
            finally
            {
                CompilationPipeline.compilationStarted -= onCompilationStarted;
                startPendingTracker.End();
                CompileApiUpdaterConsentState.EndCliCompile();
            }
        }

        private static Task<int> WaitAsync(
            ListRequest request,
            CompileStartPendingTracker startPendingTracker,
            CancellationToken ct)
        {
            PackageLoadWait wait = new(
                () => request.IsCompleted,
                () => EditorApplication.isCompiling,
                () => EditorApplication.isUpdating,
                pollCt => TimerDelay.Wait(UnityCliLoopConstants.COMPILE_START_POLL_INTERVAL_MS, pollCt),
                startPendingTracker);
            return wait.WaitAsync(ct);
        }

        /// <summary>
        /// Returns Unity's errors about the listed packages, or when it has none, where the loaded packages
        /// differ from them: Resolve writes its own failure only to the Console.
        /// </summary>
        private static string[] ReadErrors(ListRequest request)
        {
            if (request.Status == StatusCode.Failure)
            {
                return new[] { request.Error.message.Trim() };
            }

            string[] errors = request.Result
                .SelectMany(package => package.errors.Select(error => $"{package.name}: {error.message.Trim()}"))
                .ToArray();
            return errors.Length > 0
                ? errors
                : PackagesNotLoadedFinder.Find(
                    ToLoadedPackages(request.Result),
                    ToLoadedPackages(PackageInfo.GetAllRegisteredPackages()));
        }
    }
}
