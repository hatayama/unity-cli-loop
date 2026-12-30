using System;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Installs reload on save with a fake Editor for the length of a test, together with an Auto
    /// Refresh hold that leaves this Editor alone, and puts both back.
    /// </summary>
    internal sealed class HotReloadOnSaveTestScope : IDisposable
    {
        private readonly HotReloadOnSave _previousOnSave;
        private readonly HotReloadAutoRefreshHoldService _previousHold;

        internal HotReloadOnSaveTestScope()
        {
            _previousOnSave = HotReloadCompositionRoot.OnSave;
            _previousHold = HotReloadAutoRefreshHold.OverrideServiceForTesting;
            HotReloadAutoRefreshHold.OverrideServiceForTesting = new HotReloadAutoRefreshHoldService(
                () => IsAutoRefreshHeld,
                isHeld => IsAutoRefreshHeld = isHeld,
                () => false,
                () => Host.IsPlaying,
                () => { },
                () => { },
                () => (true, string.Empty, Array.Empty<string>()),
                () => { });
            HotReloadCompositionRoot.InstallOnSave(new HotReloadOnSave(Host));
        }

        /// <summary>The Editor and the disk the installed reload on save sees.</summary>
        internal HotReloadOnSaveFakeHost Host { get; } = new HotReloadOnSaveFakeHost();

        internal bool IsAutoRefreshHeld { get; private set; }

        public void Dispose()
        {
            HotReloadCompositionRoot.InstallOnSave(_previousOnSave);
            HotReloadAutoRefreshHold.OverrideServiceForTesting = _previousHold;
        }
    }
}
