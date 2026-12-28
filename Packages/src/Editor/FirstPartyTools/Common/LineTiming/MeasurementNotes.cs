using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

using UnityEditor.Compilation;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Says what the reader of a report must know to trust its numbers. Each note only appears when it applies.
    /// </summary>
    internal static class MeasurementNotes
    {
        private const string ChangedCode =
            "Some of its code changed during the measurement. Measure again for the numbers of the new code.";

        private static readonly string[] PhysicsMessagePrefixes = { "OnCollision", "OnTrigger", "OnParticleCollision" };

        /// <summary>
        /// Returns the notes as one text, or null when there are none.
        /// </summary>
        /// <param name="reasonsAgainstNamed">Why overloads of the named method are left out.</param>
        internal static string Write(
            IReadOnlyList<MethodInfo> namedMethods,
            IReadOnlyList<string> reasonsAgainstNamed,
            IReadOnlyList<MeasuredMethod> methods,
            StatementTimes times,
            MeasuredSource source)
        {
            IEnumerable<string> notes = times.Calls == 0
                ? ExplainMissingCalls(namedMethods, methods, times)
                : ExplainNumbers(namedMethods, methods, times, source);
            string[] all = notes
                .Concat(reasonsAgainstNamed.Select(reason => $"An overload is not measured: {reason}."))
                .ToArray();
            return all.Length == 0 ? null : string.Join(" ", all);
        }

        private static IEnumerable<string> ExplainMissingCalls(
            IReadOnlyList<MethodInfo> namedMethods,
            IReadOnlyList<MeasuredMethod> methods,
            StatementTimes times)
        {
            if (times.HasRunOnOtherThread)
            {
                yield return "It ran on other threads, but only the main thread is measured.";
                yield break;
            }

            if (methods.Any(method => method.IsNamed && method.HasChanged))
            {
                yield return ChangedCode;
                yield break;
            }

            if (methods.Any(method => method.IsNamed && IsBuiltIntoCallers(method.Body)))
            {
                yield return "It is so small that the runtime may have built it into the methods that call it. "
                    + "Measure one of those.";
            }

            if (methods.Any(method => method.IsNamed && method.HasReloadedStateMachine))
            {
                yield return "A coroutine that already ran before the last hot reload goes on with its old code, "
                    + "which is not measured. Start it again.";
            }

            if (namedMethods.Any(IsPhysicsMessage))
            {
                yield return "Unity may go on calling the unmeasured code of objects that existed before. "
                    + "Create the object again while this measures, or name a method that this one calls.";
            }
        }

        private static IEnumerable<string> ExplainNumbers(
            IReadOnlyList<MethodInfo> namedMethods,
            IReadOnlyList<MeasuredMethod> methods,
            StatementTimes times,
            MeasuredSource source)
        {
            if (namedMethods.Any(method => method.IsDefined(typeof(StateMachineAttribute), false)))
            {
                yield return "It is an iterator or async method: each time it goes on counts as a call.";
            }

            if (times.HasRunOnOtherThread)
            {
                yield return "It also ran on other threads, which are not measured.";
            }

            if (methods.Any(method => method.HasChanged))
            {
                yield return ChangedCode;
            }

            if (methods.Any(method => HasRun(method, times) && source.HasNewerSource(method)))
            {
                yield return "The source is newer than the running code. Apply it with `uloop hot-reload` or `uloop compile` "
                    + "and measure again.";
            }
        }

        private static bool HasRun(MeasuredMethod method, StatementTimes times)
        {
            return Enumerable.Range(method.FirstSlot, method.Statements.Count).Any(slot => times.TotalsOf(slot).Runs > 0);
        }

        private static bool IsBuiltIntoCallers(MethodBase body)
        {
            return CompilationPipeline.codeOptimization == CodeOptimization.Release && InlinedMethods.IsLikelyInlined(body);
        }

        private static bool IsPhysicsMessage(MethodInfo method)
        {
            return PhysicsMessagePrefixes.Any(prefix => method.Name.StartsWith(prefix, StringComparison.Ordinal));
        }
    }
}
