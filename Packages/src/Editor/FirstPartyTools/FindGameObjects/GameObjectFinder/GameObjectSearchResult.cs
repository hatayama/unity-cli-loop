namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// What a hierarchy path resolved to, so the response can tell a missing object from one the
    /// active-state or component, tag, and layer filters held back.
    /// </summary>
    public enum PathLookupOutcome
    {
        NotPathSearch,
        Returned,
        HeldBack,
        Missing
    }

    /// <summary>
    /// Matches of an advanced GameObject search, whether MaxCount clipped them, how many inactive objects match when
    /// nothing else does, and for a path search the object the path resolved to and every reason the filters held it back.
    /// </summary>
    public sealed class GameObjectSearchResult
    {
        public GameObjectSearchResult(
            GameObjectDetails[] matches,
            bool hasMore,
            PathLookupOutcome pathOutcome,
            GameObjectDetails resolvedPathObject,
            bool heldBackAsInactive,
            string[] mismatchedFilters,
            int inactiveMatchCount)
        {
            Matches = matches ?? throw new System.ArgumentNullException(nameof(matches));
            MismatchedFilters = mismatchedFilters ?? throw new System.ArgumentNullException(nameof(mismatchedFilters));
            HasMore = hasMore;
            PathOutcome = pathOutcome;
            ResolvedPathObject = resolvedPathObject;
            HeldBackAsInactive = heldBackAsInactive;
            InactiveMatchCount = inactiveMatchCount;
        }

        public GameObjectDetails[] Matches { get; }

        public bool HasMore { get; }

        public PathLookupOutcome PathOutcome { get; }

        // Null unless a path search resolved to an object.
        public GameObjectDetails ResolvedPathObject { get; }

        // True when the resolved object was held back only because it is inactive and inactive objects were not asked for.
        public bool HeldBackAsInactive { get; }

        // CLI option names (for example --tag) of the filters the resolved object did not match.
        public string[] MismatchedFilters { get; }

        // Objects that only their inactive state kept out of a search without matches. A path search tells it with
        // HeldBackAsInactive instead.
        public int InactiveMatchCount { get; }
    }
}
