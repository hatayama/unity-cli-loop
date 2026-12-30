namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Test mode selector shared between the CLI schema and the run-tests pipeline.
    /// </summary>
    public enum UnityCliLoopTestMode
    {
        EditMode = 0,
        PlayMode = 1,
        // Here for the --test-mode option only: the CLI sends one request for each mode, and Unity refuses this one.
        All = 2
    }

    /// <summary>
    /// Filter strategy that determines how the run-tests filter value is interpreted.
    /// </summary>
    public enum TestFilterType
    {
        all = 0,
        exact = 1,
        regex = 2,
        assembly = 3,
        // Why the verbatim identifier: the CLI spells the option value "class", and the schema
        // generator emits enum member names verbatim, so the C# keyword has to be escaped here.
        @class = 4,
        category = 5
    }

    /// <summary>
    /// How run-tests handles unsaved Scene and Prefab Stage changes before execution.
    /// </summary>
    public enum RunTestsUnsavedChangesMode
    {
        save = 0,
        fail = 1,
        discard = 2
    }

    /// <summary>
    /// Defines machine-readable run-tests result states returned to CLI callers.
    /// </summary>
    internal static class RunTestsExecutionStatus
    {
        public const string Passed = "Passed";
        public const string Failed = "Failed";
        public const string Inconclusive = "Inconclusive";
        public const string NoTestsFound = "NoTestsFound";
        public const string ExecutionFailed = "ExecutionFailed";
        public const string NothingToRerun = "NothingToRerun";
        public const string NothingAffected = "NothingAffected";
        public const string Listed = "Listed";
        // The answer to a CheckOnly request that nothing refuses. The CLI compares this value.
        public const string ReadyToRun = "ReadyToRun";
    }
}
