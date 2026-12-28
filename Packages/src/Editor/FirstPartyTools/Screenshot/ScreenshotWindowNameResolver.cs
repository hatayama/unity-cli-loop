using System;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Tells whether a requested window name means the game, and which Editor window title a window capture takes.
    /// </summary>
    internal static class ScreenshotWindowNameResolver
    {
        /// <summary>
        /// True when the name asks for a window other than the game's, which only a window capture can show.
        /// An empty name asks for no window.
        /// </summary>
        internal static bool NamesAnotherWindow(string requestedWindowName)
        {
            if (string.IsNullOrEmpty(requestedWindowName))
            {
                return false;
            }

            return !string.Equals(
                    requestedWindowName,
                    UnityCliLoopConstants.SCREENSHOT_DEFAULT_WINDOW_NAME,
                    StringComparison.OrdinalIgnoreCase)
                && !string.Equals(
                    requestedWindowName,
                    UnityCliLoopConstants.SCREENSHOT_SIMULATOR_WINDOW_NAME,
                    StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Decide whether to retry with the Device Simulator title after a Game window miss.
        /// why: CLI default window name is Game, but Device Simulator replaces that tab so the title is Simulator.
        /// </summary>
        internal static bool ShouldFallbackToSimulator(
            string requestedWindowName,
            WindowMatchMode matchMode,
            int matchCount)
        {
            if (matchCount > 0)
            {
                return false;
            }

            // why: only the default Game exact lookup means "capture the play view chrome"
            if (matchMode != WindowMatchMode.exact)
            {
                return false;
            }

            return string.Equals(
                requestedWindowName,
                UnityCliLoopConstants.SCREENSHOT_DEFAULT_WINDOW_NAME,
                StringComparison.OrdinalIgnoreCase);
        }

        internal static string ResolveCaptureWindowName(
            string requestedWindowName,
            WindowMatchMode matchMode,
            int primaryMatchCount)
        {
            if (ShouldFallbackToSimulator(requestedWindowName, matchMode, primaryMatchCount))
            {
                return UnityCliLoopConstants.SCREENSHOT_SIMULATOR_WINDOW_NAME;
            }

            return requestedWindowName;
        }
    }
}
