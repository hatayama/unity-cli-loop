namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Outcome of applying or rejecting a hot-reload transplant patch.
    /// </summary>
    internal sealed class HotReloadPatchResult
    {
        public bool Success { get; }
        public HotReloadPatchFailureReason FailureReason { get; }
        public string ErrorMessage { get; }

        private HotReloadPatchResult(
            bool success,
            HotReloadPatchFailureReason failureReason,
            string errorMessage)
        {
            Success = success;
            FailureReason = failureReason;
            ErrorMessage = errorMessage;
        }

        public static HotReloadPatchResult SuccessResult()
        {
            return new HotReloadPatchResult(true, HotReloadPatchFailureReason.None, string.Empty);
        }

        public static HotReloadPatchResult Failure(HotReloadPatchFailureReason reason, string errorMessage)
        {
            return new HotReloadPatchResult(false, reason, errorMessage);
        }
    }
}
