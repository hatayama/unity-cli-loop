using System;
using System.Collections.Generic;

using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Words the run-level warnings for calls that live patches and registered added members still
    /// make into added members no generation registers any more, or registers from later content.
    /// </summary>
    /// <remarks>
    /// Why from the state at the end of the run rather than from what the run changed: such a call
    /// is left behind by a caller that did not apply, in this run or an earlier one, and it keeps
    /// running until the caller applies again.
    /// </remarks>
    internal sealed class HotReloadStaleAddedMemberCallers
    {
        // Format: each stale call as "caller calls member", joined with ", " in ordinal order.
        // Why it names the pair: the member is gone from the ledger and from --status, and the
        // caller that did not apply may have done so in an earlier run, so nothing else in the
        // response ties the body that keeps running to the call that still reaches it.
        internal const string IntoRetiredMembersFormat =
            "Methods that earlier hot reloads patched or added still call added members that are no "
            + "longer registered: {0}. Those calls still run the members' earlier bodies, which match "
            + "neither the compiled assembly nor the source on disk. Reload until the calling methods "
            + "apply again, or run 'uloop compile'.";

        // Format: as above.
        // Why "if": what is compared is the file, and the edit may have been to another member of it.
        internal const string IntoChangedFilesFormat =
            "Methods that earlier hot reloads patched or added still call added members as they were "
            + "before their file changed: {0}. If the change was to these members, those calls do not "
            + "show it. Reload until the calling methods apply again, or run 'uloop compile'.";

        /// <summary>
        /// The warnings naming each call into a member <paramref name="registeredMembers"/> does not
        /// hold, or holds from later content than the caller was applied against, whose caller's file or
        /// member's declaring file is in <paramref name="pathsInRun"/>: at most one for each kind.
        /// </summary>
        /// <remarks>
        /// Why only calls with an end in this run: a reload of an unrelated file would otherwise
        /// repeat the warning on every run until the call is gone.
        /// </remarks>
        internal IReadOnlyList<string> Describe(
            IReadOnlyList<HotReloadAddedMemberCall> calls,
            IReadOnlyList<HotReloadAddedMemberInfo> registeredMembers,
            IEnumerable<string> pathsInRun,
            Func<HotReloadCalledAddedMember, bool> isFromEarlierContent)
        {
            Debug.Assert(calls != null, "calls must not be null.");
            Debug.Assert(registeredMembers != null, "registeredMembers must not be null.");
            Debug.Assert(pathsInRun != null, "pathsInRun must not be null.");
            Debug.Assert(isFromEarlierContent != null, "isFromEarlierContent must not be null.");

            HashSet<string> registeredLabels = new HashSet<string>(StringComparer.Ordinal);
            foreach (HotReloadAddedMemberInfo member in registeredMembers)
            {
                registeredLabels.Add(member.MethodKey);
            }

            HashSet<string> touchedPaths = new HashSet<string>(
                pathsInRun,
                HotReloadSourcePathNormalizer.ProjectRelativePathComparer());
            SortedSet<string> intoRetiredMembers = new SortedSet<string>(StringComparer.Ordinal);
            SortedSet<string> intoChangedFiles = new SortedSet<string>(StringComparer.Ordinal);
            foreach (HotReloadAddedMemberCall call in calls)
            {
                if (!touchedPaths.Contains(call.CallerFilePath) && !touchedPaths.Contains(call.Callee.DeclaringFilePath))
                {
                    continue;
                }

                string description = call.CallerLabel + " calls " + call.Callee.Label;
                if (!registeredLabels.Contains(call.Callee.Label))
                {
                    intoRetiredMembers.Add(description);
                    continue;
                }

                if (isFromEarlierContent(call.Callee))
                {
                    intoChangedFiles.Add(description);
                }
            }

            List<string> warnings = new List<string>();
            AppendWarning(warnings, IntoRetiredMembersFormat, intoRetiredMembers);
            AppendWarning(warnings, IntoChangedFilesFormat, intoChangedFiles);
            return warnings;
        }

        private static void AppendWarning(List<string> warnings, string format, SortedSet<string> staleCalls)
        {
            if (staleCalls.Count > 0)
            {
                warnings.Add(string.Format(format, string.Join(", ", staleCalls)));
            }
        }
    }
}
