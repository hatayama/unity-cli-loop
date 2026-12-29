using System;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// How the classes of a request's AffectedClasses match the tests that exist, for the CLI that sent them.
    /// </summary>
    public sealed class RunTestsAffectedTests
    {
        /// <summary>
        /// Number of tests of the requested mode that the change can affect.
        /// </summary>
        public int SelectedCount { get; }

        /// <summary>
        /// Number of tests that a run of that mode without a filter runs.
        /// </summary>
        public int TotalCount { get; }

        /// <summary>
        /// Number of tests of the other mode that the change can affect. This request leaves them out.
        /// </summary>
        public int OtherModeCount { get; }

        /// <summary>
        /// The classes of the request that a test of either mode runs with.
        /// </summary>
        public string[] Classes { get; }

        internal RunTestsAffectedTests(int selectedCount, int totalCount, int otherModeCount, string[] classes)
        {
            SelectedCount = selectedCount;
            TotalCount = totalCount;
            OtherModeCount = otherModeCount;
            Classes = classes ?? throw new ArgumentNullException(nameof(classes));
        }
    }
}
