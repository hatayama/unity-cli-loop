namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Builds response warnings for operations affected by an unfocused Unity Editor.
    /// </summary>
    public static class EditorUnfocusedWarningBuilder
    {
        private const string KeyboardInputWarning =
            "Keyboard input was queued while the Unity Editor was unfocused, so the press edge was not observed. Run `uloop focus-window` before retrying; queued input may be delivered all at once when the Editor regains focus.";
        private const string PlayModeProgressHint =
            "Play Mode runs slowly while the Unity Editor is unfocused, because Run In Background is off. Stop Play Mode and start it with `uloop control-play-mode --action Play`, which keeps it running at full speed, or use the `pause-point --await`/`--trigger` flow instead of polling for progress.";

        /// <summary>
        /// Builds the keyboard warning when a successful press action lacks an observed edge while unfocused.
        /// Returns empty for a batch Editor.
        /// </summary>
        public static string BuildKeyboardInputWarning(
            bool isEditorFocused,
            bool isPressAction,
            bool? pressEdgeObserved,
            bool isSuccessful,
            bool isBatchMode)
        {
            // Why batch mode is excluded: a batch Editor reads as unfocused, focus-window does not act on it, and it
            // runs unthrottled without focus, so the advice could not be followed and is not needed.
            if (isEditorFocused || !isPressAction || pressEdgeObserved == true || !isSuccessful || isBatchMode)
            {
                return string.Empty;
            }

            return KeyboardInputWarning;
        }

        /// <summary>
        /// Builds the Play Mode progress hint when losing focus slows active Play Mode.
        /// Returns empty for a batch Editor and while Run In Background is on.
        /// </summary>
        public static string BuildPlayModeProgressHint(
            bool isPlaying,
            bool isEditorFocused,
            bool isPaused,
            bool isBatchMode,
            bool runsInBackground)
        {
            // Why batch mode is excluded: a batch Editor reads as unfocused, and it runs unthrottled without focus.
            // Why Run In Background is excluded: Play Mode then keeps its speed behind other applications, and a hint
            // to bring the Editor forward would take the user's screen for nothing.
            if (!isPlaying || isEditorFocused || isPaused || isBatchMode || runsInBackground)
            {
                return string.Empty;
            }

            return PlayModeProgressHint;
        }
    }
}
