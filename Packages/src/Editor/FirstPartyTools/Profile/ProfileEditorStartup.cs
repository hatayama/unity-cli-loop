using System;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Registers the Editor hooks of the profile tool at package startup.
    /// </summary>
    internal static class ProfileEditorStartup
    {
        internal static void Initialize(Func<IDisposable> holdFullSpeed)
        {
            ProfileService.InitializeForEditorStartup(holdFullSpeed);
        }
    }
}
