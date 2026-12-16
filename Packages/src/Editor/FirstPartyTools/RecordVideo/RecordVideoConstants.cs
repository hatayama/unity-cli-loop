namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Shared messages, stop reasons, and encoder defaults for record-video.
    /// </summary>
    internal static class RecordVideoConstants
    {
        internal const string StoppedByCli = "cli";
        internal const string StoppedByMaxDuration = "max-duration";
        internal const string StoppedByPlayModeExit = "play-mode-exit";
        internal const string StoppedByAssemblyReload = "assembly-reload";
        internal const string StoppedByEditorQuit = "editor-quit";
        internal const string StoppedByWindowClosed = "window-closed";
        internal const string StoppedByFrameTextureLost = "frame-texture-lost";
        internal const string WebmExtension = ".webm";
        internal const string DefaultWindowFileNamePrefix = "window_";

        internal const string AlreadyRecordingMessage =
            "A recording is already in progress. Stop it first.";
        internal const string RenderTextureUnavailableMessage =
            "Play Mode view RenderTexture is not available. Open the Game View and make sure a camera renders.";
        internal const string FrameSizeTooSmallMessage =
            "Play Mode view size is too small to record after rounding to even encoder dimensions.";
        internal const string WindowLayoutTimedOutMessage =
            "Timed out waiting for the window to lay out; retry after focusing the Editor.";
        internal const string NoRecordingMessage = "No recording is in progress.";
        internal const string InvalidActionMessage = "Action must be Start, Stop, Status, or Mark.";
        internal const string StartedMessage = "Recording started.";
        internal const string StartedAndEndedMessage =
            "Recording started and has already ended. Run record-video --action stop to read its result.";
        internal const string StartedThrottledMessage =
            "Recording started, but Unity updates too slowly behind other windows to keep the frame rate, so frames will be "
            + "missing. Stop it and record with --seconds: that brings Unity to the front while recording and then gives "
            + "the front back.";
        internal const string StoppedMessage = "Recording stopped.";
        internal const string MarkedMessageFormat = "Marked at {0:F2} s.";
        internal const string StatusRecordingMessage = "Recording is in progress.";
        internal const string StatusIdleMessage = "No recording is in progress.";

        internal const string Mp4SearchPattern = "*.mp4";
        internal const string WebmSearchPattern = "*.webm";

        internal const uint H264GopSize = 25;
        internal const uint H264ConsecutiveBFrames = 2;
        internal const uint Vp8KeyframeDistance = 25;
    }
}
