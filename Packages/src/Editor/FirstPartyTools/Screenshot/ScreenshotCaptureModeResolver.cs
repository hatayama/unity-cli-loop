using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Resolves CaptureMode.auto to window or rendering from the request and the current Editor state.
    /// </summary>
    internal static class ScreenshotCaptureModeResolver
    {
        /// <summary>
        /// Returns window or rendering. auto captures a named window other than the game's as a window, and the game by
        /// rendering it, except outside Play Mode with a Play Mode view open, whose tab it captures. GameView is an
        /// explicit rendering alias.
        /// </summary>
        internal static CaptureMode Resolve(ScreenshotSchema request, bool isPlaying, bool hasPlayModeView)
        {
            if (request.CaptureMode == CaptureMode.GameView)
            {
                return CaptureMode.rendering;
            }

            if (request.CaptureMode != CaptureMode.auto)
            {
                return request.CaptureMode;
            }

            // Why before the window name: these options need the game's picture, so another window's name is an error
            // the validator reports, not a window capture that ignores them.
            if (ScreenshotGameOnlyOptions.FindFirst(request) != null)
            {
                return CaptureMode.rendering;
            }

            if (ScreenshotWindowNameResolver.NamesAnotherWindow(request.WindowName))
            {
                return CaptureMode.window;
            }

            if (isPlaying || !hasPlayModeView)
            {
                return CaptureMode.rendering;
            }

            return CaptureMode.window;
        }

        /// <summary>
        /// Returns the wire name for a resolved capture mode ("window" or "rendering").
        /// </summary>
        internal static string ToWireName(CaptureMode resolved)
        {
            Debug.Assert(
                resolved == CaptureMode.window || resolved == CaptureMode.rendering,
                "ToWireName requires a resolved capture mode; auto and GameView must be resolved first.");
            if (resolved == CaptureMode.window)
            {
                return UnityCliLoopConstants.SCREENSHOT_RESOLVED_CAPTURE_MODE_WINDOW;
            }

            return UnityCliLoopConstants.SCREENSHOT_RESOLVED_CAPTURE_MODE_RENDERING;
        }
    }
}
