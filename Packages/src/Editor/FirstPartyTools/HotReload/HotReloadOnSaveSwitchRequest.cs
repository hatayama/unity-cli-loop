using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Answers --on-save: switches reload on save for the project, and says what that means now.
    /// </summary>
    internal static class HotReloadOnSaveSwitchRequest
    {
        private const string CombinedMessage = "--on-save cannot be combined with other options of hot-reload.";

        private const string ActiveMessage =
            "Reload on save is on for this project, and saved scripts go live by themselves from now on. "
            + "Edits that were saved before go live too.";

        private const string WaitingMessage =
            "Reload on save is on for this project. It works in Play Mode only, and not in one that a test run "
            + "started; outside Play Mode Unity compiles saved scripts as usual.";

        private const string OffMessage =
            "Reload on save is off for this project. What it brought live stays live until the next compile; "
            + "bring later edits live with 'uloop hot-reload'.";

        /// <summary>
        /// Why the request cannot be carried out, or null. The switch goes alone, because one response
        /// could not say what became of both it and a reload.
        /// </summary>
        internal static HotReloadValidationFailure Validate(HotReloadSchema parameters)
        {
            bool isCombined = parameters.Status
                || parameters.RevertAll
                || parameters.CompileOnSkip != HotReloadCompileOnSkip.auto
                || (parameters.Files != null && parameters.Files.Length > 0);
            if (!isCombined)
            {
                return null;
            }

            return new HotReloadValidationFailure(
                CombinedMessage,
                HotReloadValidationErrorCodes.OnSaveConflict,
                new[]
                {
                    "Run 'uloop hot-reload --on-save " + parameters.OnSave + "' with no other options.",
                    "Pass the other options in a request of their own."
                });
        }

        /// <summary>
        /// Switches the mode and builds the response.
        /// </summary>
        internal static HotReloadResponse Execute(
            HotReloadOnSave onSave,
            HotReloadDomain domain,
            HotReloadOnSaveSwitch requested)
        {
            HotReloadOnSaveState state = onSave.Switch(requested == HotReloadOnSaveSwitch.on);
            // Why at once: Unity would otherwise compile, or go on holding back a compile, until the
            // hold is aligned the next time.
            HotReloadAutoRefreshHoldSyncResult hold = HotReloadAutoRefreshHold.SyncToActiveChanges();
            List<string> warnings = new List<string>();
            HotReloadAutoRefreshHoldResponseEnricher.AppendDeferredWarning(warnings, hold.ReleaseDeferred);
            HotReloadAutoRefreshHoldResponseEnricher.AppendSceneRefreshWarning(warnings, hold.SceneRefreshWarning);
            HotReloadActiveChangeSnapshot snapshot = domain.CountActiveChanges();
            return new HotReloadResponse
            {
                Success = true,
                ActivePatchTotal = snapshot.PatchAndAddedMemberCount,
                ActiveIntroducedTypeTotal = snapshot.IntroducedTypeCount,
                AutoRefreshHeld = hold.Held,
                OnSave = HotReloadOnSaveStatus.From(state),
                Message = Describe(state),
                Warnings = warnings
            };
        }

        private static string Describe(HotReloadOnSaveState state)
        {
            if (!state.IsOn)
            {
                return OffMessage;
            }

            return state.IsActive ? ActiveMessage : WaitingMessage;
        }
    }
}
