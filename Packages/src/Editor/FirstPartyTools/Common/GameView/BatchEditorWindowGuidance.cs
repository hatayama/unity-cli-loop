namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Words a missing Editor window for a batch Editor, which shows no window unless a command or a script opened one,
    /// so the usual advice to open the window gives an agent no way to do it.
    /// </summary>
    internal static class BatchEditorWindowGuidance
    {
        internal const string BatchModeSentence =
            "This Editor runs in batch mode, so no Editor window is open unless a command or a script opened it.";

        internal const string OpenGameViewAction =
            "Run `uloop game-view-mode --to GameView` to open the Game view, then retry. The window stays visible on screen.";

        internal const string OpenWindowFromScriptAction =
            "Open the window from a script first, for example with `EditorWindow.GetWindow` through `uloop execute-dynamic-code`, then retry.";

        /// <summary>
        /// Adds the batch-mode sentence to a window-not-found message in a batch Editor; returns the message unchanged otherwise.
        /// </summary>
        internal static string DescribeMissingWindow(string message, bool isBatchMode)
        {
            if (!isBatchMode)
            {
                return message;
            }

            return message + ". " + BatchModeSentence;
        }
    }
}
