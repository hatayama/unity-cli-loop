using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Builds the Message of a find-game-objects search: why a hierarchy path returned nothing, that a
    /// search was clipped, that only inactive objects match, or that an exact name search may need partial matching.
    /// </summary>
    internal static class FindGameObjectsSearchMessage
    {
        public static string Build(FindGameObjectsSchema parameters, GameObjectSearchResult searchResult, int returnedCount)
        {
            string path = parameters.NamePattern;
            GameObjectDetails resolved = searchResult.ResolvedPathObject;
            switch (searchResult.PathOutcome)
            {
                case PathLookupOutcome.Missing:
                    return $"No GameObject, active or inactive, exists at path '{path}'.";
                case PathLookupOutcome.HeldBack:
                    return $"Path '{path}' resolves to '{resolved.Path}', but {DescribeHoldBack(searchResult)}.";
                case PathLookupOutcome.Returned when returnedCount == 0:
                    return $"Path '{path}' resolves to '{resolved.Path}', but reading its components failed; see ProcessingErrors.";
            }

            if (searchResult.HasMore)
            {
                return $"More GameObjects match than --max-count {parameters.MaxCount} returned. Raise --max-count to see the rest.";
            }

            if (searchResult.InactiveMatchCount > 0)
            {
                return $"Left out as inactive in the hierarchy: {searchResult.InactiveMatchCount} of "
                    + $"{searchResult.InactiveMatchCount} matching GameObjects. Pass --include-inactive to find them.";
            }

            return BuildZeroHitExactModeHint(parameters, searchResult.Matches.Length);
        }

        private static string DescribeHoldBack(GameObjectSearchResult searchResult)
        {
            List<string> reasons = new();
            if (searchResult.HeldBackAsInactive)
            {
                string cause = searchResult.ResolvedPathObject.ActiveSelf
                    ? "an inactive parent hides it"
                    : "its own active state is off";
                reasons.Add($"it is inactive in the hierarchy ({cause}) and --include-inactive was not passed");
            }

            if (searchResult.MismatchedFilters.Length > 0)
            {
                reasons.Add($"it does not match {string.Join(", ", searchResult.MismatchedFilters)}");
            }

            return string.Join("; and ", reasons);
        }

        /// <summary>
        /// Builds a hint pointing agents at partial-matching search modes when an Exact name-pattern
        /// search finds nothing, since Exact is the tool's default and a literal-looking pattern
        /// (e.g. "Camera") silently misses partial matches (e.g. "Main Camera") without this hint.
        /// </summary>
        private static string BuildZeroHitExactModeHint(FindGameObjectsSchema parameters, int matchCount)
        {
            if (matchCount != 0 ||
                parameters.SearchMode != SearchMode.exact ||
                string.IsNullOrEmpty(parameters.NamePattern))
            {
                return null;
            }

            return $"Exact match found nothing for name pattern '{parameters.NamePattern}'. " +
                   "Try --search-mode contains or regex for partial matching.";
        }
    }
}
