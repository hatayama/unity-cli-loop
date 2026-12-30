using System;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Installs reload on save with a fake Editor for the length of a test, and puts back the one of
    /// this Editor.
    /// </summary>
    internal sealed class HotReloadOnSaveTestScope : IDisposable
    {
        private readonly HotReloadOnSave _previous;

        internal HotReloadOnSaveTestScope()
        {
            _previous = HotReloadCompositionRoot.OnSave;
            HotReloadCompositionRoot.InstallOnSave(new HotReloadOnSave(Host));
        }

        /// <summary>The Editor and the disk the installed reload on save sees.</summary>
        internal HotReloadOnSaveFakeHost Host { get; } = new HotReloadOnSaveFakeHost();

        public void Dispose()
        {
            HotReloadCompositionRoot.InstallOnSave(_previous);
        }
    }
}
