using UnityEditor.PackageManager;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    // Keeps compile startup wiring inside the compile assembly so the composition
    // root only depends on the bundled-tool facade.
    internal static class CompileEditorStartup
    {
        public static void Initialize()
        {
            ExternalSceneChangeCoordination.ResolveBeforeRefresh =
                reloadExternalSceneChanges =>
                    ExternalSceneChangeTracker.ResolveForCompile(reloadExternalSceneChanges);
            EditedPackagesLoader editedPackages =
                new(new UnityPackageManagerPort(), new SessionEditedPackagesStateStore());
            editedPackages.RememberFilesLoadedAtEditorStart();
            // Why subscribe: Unity also loads packages without compile, and those are loaded for compile too.
            Events.registeringPackages += _ => editedPackages.NoteRegistrationStarted();
            Events.registeredPackages += _ => editedPackages.RememberRegisteredFiles();
        }
    }
}
