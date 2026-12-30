using System;
using System.Collections.Generic;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Builds and finds the run-level warnings about calls left running into retired added members and
    /// into added members of files that changed, for tests that pin whether a run reports them.
    /// </summary>
    internal static class HotReloadStaleAddedMemberCallsWarnings
    {
        internal static string Expected(params string[] callerCallsMemberPairs)
        {
            return string.Format(
                HotReloadStaleAddedMemberCallers.IntoRetiredMembersFormat,
                string.Join(", ", callerCallsMemberPairs));
        }

        internal static string ExpectedAfterChange(params string[] callerCallsMemberPairs)
        {
            return string.Format(
                HotReloadStaleAddedMemberCallers.IntoChangedFilesFormat,
                string.Join(", ", callerCallsMemberPairs));
        }

        internal static string Pair(string callerLabel, string memberLabel)
        {
            return callerLabel + " calls " + memberLabel;
        }

        /// <summary>
        /// Fails when any warning is one of these, whatever calls it names; the deactivation filters
        /// other tests use would let it through.
        /// </summary>
        internal static void AssertNone(IReadOnlyList<string> warnings)
        {
            AssertNoneOf(HotReloadStaleAddedMemberCallers.IntoRetiredMembersFormat, warnings);
            AssertNoneOf(HotReloadStaleAddedMemberCallers.IntoChangedFilesFormat, warnings);
        }

        private static void AssertNoneOf(string format, IReadOnlyList<string> warnings)
        {
            string prefix = format.Substring(0, format.IndexOf("{0}", StringComparison.Ordinal));
            Assert.That(warnings, Has.None.StartsWith(prefix));
        }
    }
}
