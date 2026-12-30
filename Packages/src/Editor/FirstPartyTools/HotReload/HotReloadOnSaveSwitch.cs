namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// What a hot-reload request does with the reload on save of the project.
    /// Lowercase members: all are single-word CLI-own values (ADR 0006).
    /// </summary>
    public enum HotReloadOnSaveSwitch
    {
        unchanged = 0,
        on = 1,
        off = 2
    }
}
