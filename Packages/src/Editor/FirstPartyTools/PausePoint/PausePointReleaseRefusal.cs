namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Builds the refusal for a file:line pause point requested while Code Optimization is
    /// Release, telling the CLI whether it may switch to Debug and recompile on its own.
    /// </summary>
    internal static class PausePointReleaseRefusal
    {
        internal static PausePointResponse Create(
            bool isPlaying,
            bool recompilesWhilePlaying)
        {
            // Why refuse in Play Mode: the Debug switch itself asks Unity to recompile, and these
            // settings either hold that recompile until Play ends, leaving the Editor busy, or stop
            // Play right away. Both lose the Play Mode state the caller arranged.
            if (isPlaying && !recompilesWhilePlaying)
            {
                return PausePointFailureResponse.Create(
                    SourcePausePointConstants.ReleaseCodeOptimizationInPlayModeRejectionMessage,
                    SourcePausePointConstants.ErrorCodeReleaseCodeOptimizationInPlayMode,
                    SourcePausePointConstants.ReleaseCodeOptimizationInPlayModeRecommendedNextAction);
            }

            return PausePointFailureResponse.Create(
                SourcePausePointConstants.ReleaseCodeOptimizationRejectionMessage,
                SourcePausePointConstants.ErrorCodeReleaseCodeOptimization,
                SourcePausePointConstants.ReleaseCodeOptimizationRecommendedNextAction);
        }
    }
}
