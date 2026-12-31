using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;

using Debug = UnityEngine.Debug;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Makes the edit of a short method reach the callers that ran before it. The JIT copies a short
    /// body into its callers, and such a caller goes on with the old body until it is compiled again.
    /// </summary>
    internal sealed class HotReloadInlinedCallers
    {
        private const int MaxNamedCallers = 5;

        private readonly HotReloadDomain _domain;
        private readonly HotReloadPatcher _patcher;

        // Short methods patched since the last refresh. A run that is cancelled before its refresh
        // leaves them here for the next one.
        private readonly HashSet<MethodBase> _patchedSinceRefresh = new HashSet<MethodBase>();

        // The callers that could not be rebuilt, for every short method whose callers were looked up
        // once. A later edit of that method needs no second look: a patched method is never copied
        // again, so the callers that were rebuilt call it from then on.
        private readonly Dictionary<MethodBase, IReadOnlyList<string>> _staleCallersByMethod =
            new Dictionary<MethodBase, IReadOnlyList<string>>();

        internal HotReloadInlinedCallers(HotReloadDomain domain, HotReloadPatcher patcher)
        {
            Debug.Assert(domain != null, "domain must not be null.");
            Debug.Assert(patcher != null, "patcher must not be null.");
            _domain = domain;
            _patcher = patcher;
        }

        /// <summary>Tells that the body of <paramref name="method"/> was replaced.</summary>
        internal void NotePatched(MethodBase method)
        {
            if (HotReloadJitInliningRisk.MayBeInlined(method))
            {
                _patchedSinceRefresh.Add(method);
            }
        }

        /// <summary>
        /// Has every caller that may hold an old copy of a method noted since the last refresh
        /// compiled again. Returns the warning that names the callers for which that is not possible,
        /// or null when there are none. Call once every patch of the run is in place, on the Unity
        /// main thread.
        /// </summary>
        internal string Refresh(string projectRoot, HotReloadCompiledCallersRun compiledCallers, string correlationId)
        {
            List<MethodBase> notLookedUp =
                _patchedSinceRefresh.Where(method => !_staleCallersByMethod.ContainsKey(method)).ToList();
            if (notLookedUp.Count > 0)
            {
                RebuildCallers(projectRoot, compiledCallers, notLookedUp, correlationId);
            }

            string warning = BuildWarningOrNull();
            _patchedSinceRefresh.Clear();
            return warning;
        }

        private void RebuildCallers(
            string projectRoot,
            HotReloadCompiledCallersRun compiledCallers,
            List<MethodBase> methods,
            string correlationId)
        {
            Stopwatch search = Stopwatch.StartNew();
            // A short caller is copied into its own callers, together with the body it holds.
            IReadOnlyList<HotReloadLoadedCall> calls = compiledCallers.FindLoadedCallers(
                projectRoot,
                methods,
                caller => !_domain.IsPatchActive(caller) && HotReloadJitInliningRisk.MayBeInlined(caller));
            search.Stop();

            Stopwatch rebuild = Stopwatch.StartNew();
            List<MethodBase> callers = calls.Select(call => call.Caller)
                .Where(caller => caller != null && !_domain.IsPatchActive(caller))
                .Distinct()
                .ToList();
            HashSet<MethodBase> failed = RebuildAndCollectFailed(callers);
            // Why every patched method instead of the ones that call one of the methods: their bodies
            // come from the edited source, which the search does not read, and they are few.
            IReadOnlyList<MethodBase> patched = _domain.ListActiveMethods();
            HashSet<MethodBase> failedPatched = RebuildAndCollectFailed(patched);

            HotReloadOrchestratorLog.LogHotReloadInlinedCallersRebuilt(
                methods.Count,
                callers.Count,
                patched.Count,
                failed.Count + failedPatched.Count,
                search.ElapsedMilliseconds,
                rebuild.ElapsedMilliseconds,
                correlationId);

            ILookup<MethodBase, HotReloadLoadedCall> callsByTarget = calls.ToLookup(call => call.Target);
            foreach (MethodBase method in methods)
            {
                // Why each patched one: nothing says which of the methods its body calls.
                IEnumerable<string> stalePatched = failedPatched
                    .Where(other => other != method)
                    .Select(HotReloadMethodKeys.FormatMethodLabel);
                _staleCallersByMethod.Add(
                    method,
                    CollectStaleCallers(method, callsByTarget, failed).Union(stalePatched).ToList());
            }
        }

        private HashSet<MethodBase> RebuildAndCollectFailed(IReadOnlyList<MethodBase> methods)
        {
            HashSet<MethodBase> failed = new HashSet<MethodBase>();
            foreach (MethodBase method in methods)
            {
                if (!_patcher.TryRebuild(method))
                {
                    failed.Add(method);
                }
            }

            return failed;
        }

        // Goes from the method through its callers, their callers and so on, and names those that
        // still hold the old body.
        private static IReadOnlyList<string> CollectStaleCallers(
            MethodBase method,
            ILookup<MethodBase, HotReloadLoadedCall> callsByTarget,
            HashSet<MethodBase> failed)
        {
            SortedSet<string> labels = new SortedSet<string>(StringComparer.Ordinal);
            HashSet<MethodBase> visited = new HashSet<MethodBase> { method };
            Queue<MethodBase> pending = new Queue<MethodBase>(visited);
            while (pending.Count > 0)
            {
                foreach (HotReloadLoadedCall call in callsByTarget[pending.Dequeue()])
                {
                    if (call.Caller == null || failed.Contains(call.Caller))
                    {
                        labels.Add(call.CallerLabel);
                    }

                    if (call.Caller != null && visited.Add(call.Caller))
                    {
                        pending.Enqueue(call.Caller);
                    }
                }
            }

            return labels.ToList();
        }

        private string BuildWarningOrNull()
        {
            List<MethodBase> methods =
                _patchedSinceRefresh.Where(method => _staleCallersByMethod[method].Count > 0).ToList();
            if (methods.Count == 0)
            {
                return null;
            }

            List<string> callers = methods.SelectMany(method => _staleCallersByMethod[method])
                .Distinct()
                .OrderBy(label => label, StringComparer.Ordinal)
                .ToList();
            return FormatWarning(
                methods.Select(HotReloadMethodKeys.FormatMethodLabel).OrderBy(label => label, StringComparer.Ordinal).ToList(),
                callers);
        }

        internal static string FormatWarning(IReadOnlyList<string> methods, IReadOnlyList<string> callers)
        {
            Debug.Assert(methods != null && methods.Count > 0, "methods must not be empty.");
            Debug.Assert(callers != null && callers.Count > 0, "callers must not be empty.");

            // Why "may": a generic caller counts for all its type arguments, and none of them need
            // have run before the edit.
            return (callers.Count == 1 ? "1 caller" : callers.Count + " callers")
                + " may keep running the old body of " + JoinFirst(methods) + " until 'uloop compile': "
                + JoinFirst(callers)
                + ". The Mono JIT had copied the short body into them, and hot reload cannot have them compiled again.";
        }

        private static string JoinFirst(IReadOnlyList<string> labels)
        {
            string named = string.Join(", ", labels.Take(MaxNamedCallers));
            int others = labels.Count - MaxNamedCallers;
            return others > 0 ? named + " and " + others + " more" : named;
        }
    }
}
