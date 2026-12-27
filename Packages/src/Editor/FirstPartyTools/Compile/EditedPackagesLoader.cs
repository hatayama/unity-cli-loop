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
            // Why PackagesBeforeLoad too: an unknown fingerprint during a load must stay unknown after the
            // domain reload that load caused.
            if (_state.LoadedFingerprint != null || _state.PackagesBeforeLoad != null)
            {
                return;
            }

            _state.LoadedFingerprint = _packageManager.ReadPackageFilesFingerprint();
        }

        /// <summary>
        /// Whether the package files differ from the ones Unity has loaded. Only reads files.
        /// </summary>
        internal bool HasEditedPackages()
        {
            return _state.LoadedFingerprint != _packageManager.ReadPackageFilesFingerprint();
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
            // Why before the load: a failed load can still have loaded or dropped some packages, so not even
            // the files from before the edit are known to match what Unity has loaded then.
            _state.LoadedFingerprint = null;

            for (int load = 0; load < MaxLoads; load++)
            {
                string fingerprintBefore = _packageManager.ReadPackageFilesFingerprint();
                string[] errors = await _packageManager.LoadPackagesAsync(ct).ConfigureAwait(false);
                // The loaded packages and the kept state may only be read and written on the main thread.
                await MainThreadSwitcher.SwitchToMainThread(ct);
                if (errors.Length > 0)
                {
                    return EditedPackagesLoadResult.Failed(errors, TakeUnreportedWarning());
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

        private string TakeUnreportedWarning()
        {
            string warning = _state.UnreportedWarning;
            _state.UnreportedWarning = null;
            return warning;
        }
    }
}
