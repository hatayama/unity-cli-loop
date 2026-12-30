namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The numbers reload on save works with.
    /// </summary>
    internal static class HotReloadOnSaveLimits
    {
        internal const int MaxFilesPerReload = 50;

        // Long enough for the files of one save, short enough to go unnoticed.
        internal const double SettleSeconds = 0.1;

        internal const double MinRestSeconds = 0.1;

        // Nine times: the looks then take a tenth of one core at most, however many scripts a project
        // has, and only the time until a save is noticed grows with the project.
        internal const double RestPerLookSecond = 9;

        internal const double SecondsUntilEditorIsReady = 0.5;

        internal const double MinRestAfterFailedLookSeconds = 1;
    }
}
