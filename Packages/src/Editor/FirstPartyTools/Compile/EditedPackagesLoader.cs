using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Notices that the package files on disk are not the ones Unity has loaded, and makes Unity load them.
    /// Unity itself looks at these files only when its window gets the focus.
    /// </summary>
    internal sealed class EditedPackagesLoader
    {
        // Unity rewrites the lock file while it loads, so the second load is the first that can find the
        // files unchanged; a third covers one edit made in the meantime.
        private const int MaxLoads = 3;

        /// <summary>
        /// Remembered in place of a fingerprint when no files are known to match what Unity has loaded. Equals no
        /// fingerprint, so the packages count as edited until a load succeeds.
        /// </summary>
        internal const string UnknownFiles = "unknown";

        private const string FilesKeepChangingError =
            "Packages/manifest.json, Packages/packages-lock.json or a package folder kept changing while Unity loaded the packages.";
        private readonly IPackageManagerPort _packageManager;
        private readonly IEditedPackagesStateStore _state;

        internal EditedPackagesLoader(IPackageManagerPort packageManager, IEditedPackagesStateStore state)
        {
            Debug.Assert(packageManager != null, "packageManager must not be null");
            Debug.Assert(state != null, "state must not be null");

            _packageManager = packageManager ?? throw new ArgumentNullException(nameof(packageManager));
            _state = state ?? throw new ArgumentNullException(nameof(state));
        }

        /// <summary>
        /// Takes the package files as loaded when nothing is remembered yet, because an Editor loads them
        /// before it runs any script. Call it once per domain load.
        /// </summary>
        internal void RememberFilesLoadedAtEditorStart()
        {
            if (_state.LoadedFingerprint != null)
            {
                return;
            }

            _state.LoadedFingerprint = _packageManager.ReadPackageFilesFingerprint();
        }

        /// <summary>
        /// Notes which package files Unity is loading. Call it when Unity begins to register packages, which it
        /// also does by itself: when its window gets the focus, or for the Package Manager window.
        /// </summary>
        internal void NoteRegistrationStarted()
        {
            _state.RegisteringFingerprint = _packageManager.ReadPackageFilesFingerprint();
        }

        /// <summary>
        /// Takes the package files as loaded after Unity registered packages, or as unknown when it could not
        /// load all of them. Call it when Unity has registered packages, which is after the domain reload when
        /// the packages cause one.
        /// </summary>
        internal void RememberRegisteredFiles()
        {
            string files = _packageManager.ReadPackageFilesFingerprint();
            // Why compare with the start: an edit made while Unity imported the packages is not loaded. The first
            // registration of an Editor starts before any script runs, so there the files at its start count.
            string filesAtStart = _state.RegisteringFingerprint ?? _state.LoadedFingerprint;
            bool isLoaded = files == filesAtStart && _packageManager.AreAllPackagesLoaded();
            _state.LoadedFingerprint = isLoaded ? files : UnknownFiles;
        }

        /// <summary>
        /// Whether the package files differ from the ones Unity has loaded. Only reads files.
        /// </summary>
        internal bool HasEditedPackages()
        {
            return _state.LoadedFingerprint != _packageManager.ReadPackageFilesFingerprint();
        }

        /// <summary>
        /// Whether a compile has to call <see cref="LoadAsync"/> first: packages were edited, or an earlier
        /// load has not been confirmed and reported yet.
        /// </summary>
        internal bool MustLoad()
        {
            return _state.PackagesBeforeLoad != null || HasEditedPackages();
        }

        /// <summary>
        /// Loads the packages the files on disk ask for. Loading them usually ends in a domain reload, which
        /// ends this call without a result; the next call then finds nothing left to load, confirms that
        /// Unity had no errors, and reports the changes of both together.
        /// </summary>
        /// <param name="warning">The Warning the compile that needs the packages carries, or null.</param>
        /// <param name="ct">Cancellation token.</param>
        internal async Task<EditedPackagesLoadResult> LoadAsync(string warning, CancellationToken ct)
        {
            _state.PackagesBeforeLoad ??= _packageManager.ReadLoadedPackages();
            _state.UnreportedWarning = warning ?? _state.UnreportedWarning;

            for (int load = 0; load < MaxLoads; load++)
            {
                string fingerprintBefore = _packageManager.ReadPackageFilesFingerprint();
                // Why unknown before the load: a failed load can still have loaded or dropped some packages, so
                // not even the files from before the edit are known to match what Unity has loaded then.
                _state.LoadedFingerprint = UnknownFiles;
                PackageLoadOutcome outcome = await LoadOnceAsync(ct).ConfigureAwait(false);
                // The loaded packages and the kept state may only be read and written on the main thread.
                await MainThreadSwitcher.SwitchToMainThread(ct);
                if (outcome.CompileNotStarted != null)
                {
                    return EditedPackagesLoadResult.CompileNotStarted(
                        outcome.CompileNotStarted,
                        TakeUnreportedWarning());
                }

                if (outcome.HasErrors)
                {
                    return EditedPackagesLoadResult.Failed(outcome.Errors, TakeUnreportedWarning());
                }

                if (_packageManager.ReadPackageFilesFingerprint() != fingerprintBefore)
                {
                    continue;
                }

                string changes = LoadedPackageChangeDescriber.Describe(
                    _state.PackagesBeforeLoad,
                    _packageManager.ReadLoadedPackages());
                _state.LoadedFingerprint = fingerprintBefore;
                _state.PackagesBeforeLoad = null;
                return EditedPackagesLoadResult.ReadyToCompile(changes, TakeUnreportedWarning());
            }

            return EditedPackagesLoadResult.Failed(new[] { FilesKeepChangingError }, TakeUnreportedWarning());
        }

        /// <summary>
        /// Loads the packages without the network when that is enough, and once more with it when it is not.
        /// </summary>
        private async Task<PackageLoadOutcome> LoadOnceAsync(CancellationToken ct)
        {
            PackageLoadOutcome offline =
                await _packageManager.LoadPackagesAsync(offline: true, ct).ConfigureAwait(false);
            if (!offline.HasErrors)
            {
                return offline;
            }

            // The Package Manager may only be used on the main thread.
            await MainThreadSwitcher.SwitchToMainThread(ct);
            // Why load again and not only ask again: a registry that is reachable by now answers without errors
            // about packages the first load could not get.
            return await _packageManager.LoadPackagesAsync(offline: false, ct).ConfigureAwait(false);
        }

        private string TakeUnreportedWarning()
        {
            string warning = _state.UnreportedWarning;
            _state.UnreportedWarning = null;
            return warning;
        }
    }
}
