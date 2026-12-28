namespace io.github.hatayama.UnityCliLoop.ToolContracts
{
    /// <summary>
    /// Machine-readable error codes for compile requests that Unity accepted but could not carry through.
    /// </summary>
    public static class CompileLifecycleErrorCodes
    {
        /// <summary>
        /// Unity reported isCompiling for the request but never raised compilationStarted within the
        /// pending-start timeout, so the compile is still queued inside the Editor.
        /// </summary>
        public const string CompileNotStartedErrorCodeText = "COMPILE_NOT_STARTED";

        /// <summary>
        /// The compile tool refused the request in Play Mode because Script Changes While Playing is Recompile
        /// After Finished Playing. A compile Unity already holds runs only after Play Mode ends.
        /// </summary>
        public const string CompileBlockedByPlayModeErrorCodeText = "COMPILE_BLOCKED_BY_PLAY_MODE";

        /// <summary>
        /// The result of the request is lost: a domain reload came before it was stored, or the compile ended
        /// without Unity's finish event.
        /// </summary>
        public const string CompileResultUnknownErrorCodeText = "COMPILE_RESULT_UNKNOWN";
    }
}
