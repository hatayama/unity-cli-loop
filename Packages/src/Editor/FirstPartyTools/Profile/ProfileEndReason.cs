namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Why a measurement ended.
    /// </summary>
    internal enum ProfileEndReason
    {
        StopCommand,
        TimeLimit,
        PlayModeExit,
        ScriptReload,
        EditorQuit
    }
}
