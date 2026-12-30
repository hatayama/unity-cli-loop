namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// What reload on save says in the Console and in responses.
    /// </summary>
    internal static class HotReloadOnSaveTexts
    {
        // Format: script path, reason. Why no word on how much of the script is not live: the reason
        // says so when a part of it is.
        internal const string NotLiveFormat = "{0} is saved, but not live in the running game. {1}";

        // Format: number of scripts that are not live, the most one reload takes.
        internal const string TooManyFormat =
            "{0} saved scripts are not live: reload on save takes {1} at once at most. "
            + "Run 'uloop compile' to bring them all in.";

        internal const string CompilingMessage =
            "Unity is compiling or importing, so saved edits do not go live until that is done.";

        internal const string CompileHeldMessage =
            "Unity holds a compile back until Play Mode ends, so saved edits do not go live before that.";

        internal const string TakenOffReason =
            "Taken off by --revert-all. It comes back with the next save or 'uloop hot-reload'.";

        // Format: message of the exception.
        internal const string LookFailedFormat =
            "Reload on save cannot look for saved scripts, so the game may run old code: {0}";

        // Format: message of the exception.
        internal const string ReloadFailedFormat = "The reload broke down: {0}";

        internal const string LeftOutReason =
            "The reload did not say what became of it. Run 'uloop hot-reload' to try it again.";
    }
}
