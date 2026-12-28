#nullable enable
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Knows the screenshot options that read the running game, so they need the game's picture and Play Mode.
    /// </summary>
    internal static class ScreenshotGameOnlyOptions
    {
        /// <summary>
        /// The first such option the request uses, spelled as the caller types it, or null when it uses none.
        /// </summary>
        internal static string? FindFirst(ScreenshotSchema request)
        {
            if (request.AnnotateElements)
            {
                return "--annotate-elements";
            }

            if (request.AnnotateRaycastGrid)
            {
                return "--annotate-raycast-grid";
            }

            return request.ElementsOnly ? "--elements-only" : null;
        }
    }
}
