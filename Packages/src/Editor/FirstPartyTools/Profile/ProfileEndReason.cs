namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Why a measurement ended.
    /// </summary>
    internal enum ProfileEndReason
    {
        StopCommand,

        /// <summary>The command that measures was cancelled or its trigger failed, so it stopped early.</summary>
        Interrupted,
        TimeLimit,
        MemoryLimit,
        PlayModeExit,
        ScriptReload,
        EditorQuit
    }
}
