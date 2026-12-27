using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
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
        /// Makes Unity load the packages the files on disk ask for and waits until the import and the
        /// script compilation it causes are over. Returns Unity's reason for every package it could not
        /// load, empty when it loaded them all. When Unity reloads the domain at the end, the call never
        /// returns.
        /// </summary>
        Task<string[]> LoadPackagesAsync(CancellationToken ct);
    }

    /// <summary>
    /// Production port over UnityEditor.PackageManager.
    /// </summary>
    internal sealed class UnityPackageManagerPort : IPackageManagerPort
    {
        private const int PollIntervalMilliseconds = 50;

        public string ReadPackageFilesFingerprint()
        {
            return PackageFilesFingerprint.Read(Path.Combine(UnityCliLoopPathResolver.GetProjectRoot(), "Packages"));
        }

        public Dictionary<string, LoadedPackage> ReadLoadedPackages()
        {
            return PackageInfo.GetAllRegisteredPackages().ToDictionary(
                package => package.name,
                package => new LoadedPackage
                {
                    Version = package.version,
                    Source = $"{package.packageId}|{package.resolvedPath}"
                });
        }

        public async Task<string[]> LoadPackagesAsync(CancellationToken ct)
        {
            // Why here too: loading packages compiles scripts, and that compile can open the same Script
            // Updating Consent dialog the compile itself declines.
            CompileApiUpdaterConsentPatcher.Install();
            CompileApiUpdaterConsentState.BeginCliCompile();
            try
            {
                Client.Resolve();
                // Why a List after Resolve: Resolve reports neither its end nor its errors. Unity handles
                // Package Manager requests in order, so this one ends after the packages were loaded, and
                // it carries the errors Resolve only writes to the Console.
                string[] errors = await ListErrorsAsync(offlineMode: true, ct).ConfigureAwait(false);
                // The second request below has to start on the main thread, like the first one.
                await MainThreadSwitcher.SwitchToMainThread(ct);
                if (errors.Length == 0)
                {
                    return errors;
                }

                // Why ask again online: an offline list calls a package "not found" when the registry
                // could not be reached. Asking online first would need the network even when every
                // package is already in the cache.
                return await ListErrorsAsync(offlineMode: false, ct).ConfigureAwait(false);
            }
            finally
            {
                CompileApiUpdaterConsentState.EndCliCompile();
            }
        }

        private static async Task<string[]> ListErrorsAsync(bool offlineMode, CancellationToken ct)
        {
            ListRequest request = Client.List(offlineMode, includeIndirectDependencies: true);
            while (!request.IsCompleted || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                await TimerDelay.Wait(PollIntervalMilliseconds, ct).ConfigureAwait(false);
                // Why switch each poll: the request and the Editor state are main-thread only.
                await MainThreadSwitcher.SwitchToMainThread(ct);
            }

            if (request.Status == StatusCode.Failure)
            {
                return new[] { request.Error.message.Trim() };
            }

            return request.Result
                .SelectMany(package => package.errors.Select(error => $"{package.name}: {error.message.Trim()}"))
                .ToArray();
        }
    }
}
