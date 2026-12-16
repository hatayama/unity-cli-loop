using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Builds the failure for a window capture whose window is not open.
    /// </summary>
    internal static class ScreenshotWindowNotFound
    {
        private const string OpenWindowAction = "Open the requested Unity window, then retry the screenshot.";

        // Why name the rendering capture: in Play Mode it captures the game without any window, which is how a batch
        // Editor captures by default.
        private const string CaptureWithoutWindowAction =
            "Or capture the game with `--capture-mode rendering` in Play Mode, which needs no window.";

        /// <summary>
        /// Failure response for a missing window. <paramref name="usedSimulatorFallback"/> is true when the default Game
        /// window was missing and the Simulator window was looked for as well.
        /// </summary>
        internal static ScreenshotResponse CreateResponse(
            string windowName,
            WindowMatchMode matchMode,
            bool usedSimulatorFallback,
            bool isBatchMode)
        {
            string message = usedSimulatorFallback
                ? "Neither Game nor Simulator window found; open the Game view or Device Simulator and retry"
                : $"Window '{windowName}' not found (MatchMode: {matchMode})";
            return new ScreenshotResponse
            {
                Success = false,
                Message = BatchEditorWindowGuidance.DescribeMissingWindow(message, isBatchMode),
                NextActions = ChooseNextActions(usedSimulatorFallback, isBatchMode)
            };
        }

        private static string[] ChooseNextActions(bool usedSimulatorFallback, bool isBatchMode)
        {
            if (!isBatchMode)
            {
                return new[] { OpenWindowAction };
            }

            if (usedSimulatorFallback)
            {
                return new[] { BatchEditorWindowGuidance.OpenGameViewAction, CaptureWithoutWindowAction };
            }

            return new[] { BatchEditorWindowGuidance.OpenWindowFromScriptAction };
        }
    }
}
