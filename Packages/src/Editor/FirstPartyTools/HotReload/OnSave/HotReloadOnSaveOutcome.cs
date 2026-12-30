using System;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// What a reload did with the saved content of one script.
    /// </summary>
    public enum HotReloadOnSaveOutcomeKind
    {
        /// <summary>The reload changed the running code to match the script.</summary>
        Applied = 0,

        /// <summary>The running code matched the script already.</summary>
        NothingToApply = 1,

        /// <summary>At least one edit of the script is not in the running code.</summary>
        NotLive = 2,

        /// <summary>
        /// Nothing of the script was applied, only because the reload refused another one that is
        /// applied together with it. Without that one the script may well go live.
        /// </summary>
        HeldBack = 3
    }

    /// <summary>
    /// What a reload made of one script.
    /// </summary>
    public sealed class HotReloadOnSaveOutcome
    {
        private HotReloadOnSaveOutcome(HotReloadOnSaveOutcomeKind kind, string path, string contentHash, string reason)
        {
            if (string.IsNullOrEmpty(path))
            {
                throw new ArgumentException("An outcome needs the path of its script.", nameof(path));
            }

            Kind = kind;
            Path = path;
            ContentHash = contentHash;
            Reason = reason;
        }

        /// <param name="path">Project-relative, with forward slashes.</param>
        /// <param name="contentHash">The content the reload read, or null when it did not say.</param>
        public static HotReloadOnSaveOutcome Applied(string path, string contentHash)
        {
            return new HotReloadOnSaveOutcome(HotReloadOnSaveOutcomeKind.Applied, path, contentHash, string.Empty);
        }

        /// <param name="path">Project-relative, with forward slashes.</param>
        /// <param name="contentHash">The content the reload read, or null when it did not say.</param>
        public static HotReloadOnSaveOutcome NothingToApply(string path, string contentHash)
        {
            return new HotReloadOnSaveOutcome(HotReloadOnSaveOutcomeKind.NothingToApply, path, contentHash, string.Empty);
        }

        /// <param name="path">Project-relative, with forward slashes.</param>
        /// <param name="contentHash">The content the reload read, or null when it did not say.</param>
        /// <param name="reason">Why the edit is not live, for the reader who has to act on it.</param>
        public static HotReloadOnSaveOutcome NotLive(string path, string contentHash, string reason)
        {
            return WithReason(HotReloadOnSaveOutcomeKind.NotLive, path, contentHash, reason);
        }

        /// <param name="path">Project-relative, with forward slashes.</param>
        /// <param name="contentHash">The content the reload read, or null when it did not say.</param>
        /// <param name="reason">Which script was refused, for the reader who has to act on it.</param>
        public static HotReloadOnSaveOutcome HeldBack(string path, string contentHash, string reason)
        {
            return WithReason(HotReloadOnSaveOutcomeKind.HeldBack, path, contentHash, reason);
        }

        public HotReloadOnSaveOutcomeKind Kind { get; }

        /// <summary>Whether the running code matches the whole script after the reload.</summary>
        public bool IsLive =>
            Kind == HotReloadOnSaveOutcomeKind.Applied || Kind == HotReloadOnSaveOutcomeKind.NothingToApply;

        public string Path { get; }

        public string ContentHash { get; }

        /// <summary>Empty when nothing of the script waits to go live.</summary>
        public string Reason { get; }

        // Why it stops here: an edit that is not live without a reason leaves the reader with nothing
        // to act on, in every response from then on.
        private static HotReloadOnSaveOutcome WithReason(
            HotReloadOnSaveOutcomeKind kind,
            string path,
            string contentHash,
            string reason)
        {
            if (string.IsNullOrEmpty(reason))
            {
                throw new ArgumentException("An edit that is not live needs a reason.", nameof(reason));
            }

            return new HotReloadOnSaveOutcome(kind, path, contentHash, reason);
        }
    }
}
