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
        Inactive,
        FilteredOut,
        Missing
    }

    /// <summary>
    /// Matches of an advanced GameObject search, whether MaxCount clipped them, and for a path search the
    /// object the path resolved to even when the filters did not return it.
    /// </summary>
    public sealed class GameObjectSearchResult
    {
        public GameObjectSearchResult(
            GameObjectDetails[] matches,
            bool hasMore,
            PathLookupOutcome pathOutcome,
            GameObjectDetails resolvedPathObject)
        {
            Matches = matches ?? throw new System.ArgumentNullException(nameof(matches));
            HasMore = hasMore;
            PathOutcome = pathOutcome;
            ResolvedPathObject = resolvedPathObject;
        }

        public GameObjectDetails[] Matches { get; }

        public bool HasMore { get; }

        public PathLookupOutcome PathOutcome { get; }

        // Null unless a path search resolved to an object.
        public GameObjectDetails ResolvedPathObject { get; }
    }
}
