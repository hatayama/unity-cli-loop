using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

using HarmonyLib;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The methods whose statements one measurement tells apart: the named ones, and the project methods they use. The time
    /// of anything else stays with the statement that calls it.
    /// </summary>
    internal sealed class MeasuredCode
    {
        // Each method takes a few milliseconds to patch, and the lines that matter are rarely many calls away.
        private const int MaxMethods = 50;

        private const string BurstAttributeName = "Unity.Burst.BurstCompileAttribute";

        private const string UnknownLines = "the lines of its running code are unknown. Run `uloop compile` first";

        private readonly RunningCodeSymbols _symbols;
        private readonly ScriptFiles _files;
        private readonly List<MeasuredMethod> _methods = new List<MeasuredMethod>();
        private readonly HashSet<MethodBase> _seenMethods = new HashSet<MethodBase>();
        private readonly HashSet<MethodBase> _targets = new HashSet<MethodBase>();
        private readonly HashSet<Assembly> _namedAssemblies = new HashSet<Assembly>();
        private readonly List<string> _reasonsAgainstNamed = new List<string>();

        /// <summary>The methods in the order they were found, the named ones first.</summary>
        internal IReadOnlyList<MeasuredMethod> Methods => _methods;

        /// <summary>Why named methods are left out, one entry for each of them.</summary>
        internal IReadOnlyList<string> ReasonsAgainstNamed => _reasonsAgainstNamed;

        /// <summary>How many slots the statements need, the entry slot included.</summary>
        internal int SlotCount { get; private set; } = StatementTimes.EntrySlot + 1;

        private MeasuredCode(RunningCodeSymbols symbols, ScriptFiles files)
        {
            _symbols = symbols;
            _files = files;
        }

        /// <summary>
        /// Finds the code of the named methods and of the project methods they use, the nearest ones first.
        /// </summary>
        internal static MeasuredCode Find(IReadOnlyList<MethodInfo> namedMethods, RunningCodeSymbols symbols, ScriptFiles files)
        {
            MeasuredCode code = new MeasuredCode(symbols, files);
            foreach (MethodInfo method in namedMethods)
            {
                code.AddNamed(method);
            }

            for (int i = 0; i < code._methods.Count; i++)
            {
                code.AddUsedMethods(code._methods[i]);
            }

            return code;
        }

        private void AddNamed(MethodInfo method)
        {
            _seenMethods.Add(method);
            _namedAssemblies.Add(method.Module.Assembly);
            string reason = Add(method, true);
            if (reason != null)
            {
                _reasonsAgainstNamed.Add(reason);
            }
        }

        private void AddUsedMethods(MeasuredMethod user)
        {
            foreach (MethodBase used in user.UsedMethods)
            {
                if (_methods.Count == MaxMethods)
                {
                    return;
                }

                if (_seenMethods.Add(used))
                {
                    Add(used, false);
                }
            }
        }

        // Returns why the method cannot be measured, or null.
        private string Add(MethodBase declared, bool isNamed)
        {
            string reason = FindReasonAgainst(declared);
            if (reason != null)
            {
                return reason;
            }

            RunningBody running = RunningBody.Find(declared, _symbols, _files);
            IReadOnlyList<StatementStart> statements = running == null
                ? Array.Empty<StatementStart>()
                : _symbols.ReadStatements(running.Body);
            if (statements.Count == 0)
            {
                return UnknownLines;
            }

            if (HasExceptionFilter(running.Body))
            {
                return "it contains `catch ... when`, which nothing can be added to. Name the method that calls it, or one it calls";
            }

            if (!isNamed && !IsWorthTellingApart(running.Body, statements))
            {
                return "its time belongs to the line that calls it";
            }

            if (!_targets.Add(running.Target))
            {
                return "it is measured already";
            }

            List<CodeInstruction> instructions = PatchProcessor.GetOriginalInstructions(running.Body);
            _methods.Add(new MeasuredMethod(running, isNamed, instructions, statements, SlotCount));
            SlotCount += statements.Count;
            return null;
        }

        private string FindReasonAgainst(MethodBase method)
        {
            // Asked first: the code and the attributes of other assemblies can refer to assemblies the project does not have.
            if (!_symbols.Cover(method.Module.Assembly))
            {
                return UnknownLines;
            }

            // A clock that calls itself would never end.
            if (method.Module.Assembly == typeof(LineClock).Assembly)
            {
                return "it is part of the measurement itself";
            }

            if (method.GetMethodBody() == null)
            {
                return "it has no code of its own. Name a method that calls or overrides it";
            }

            if (method.IsGenericMethod || method.DeclaringType.IsGenericType)
            {
                return "it is generic. Name the method that calls it";
            }

            if (method is MethodInfo { ReturnType: { IsByRef: true } })
            {
                return "it returns a reference. Name the method that calls it";
            }

            return HasBurstAttribute(method) || HasBurstAttribute(method.DeclaringType)
                ? "Burst compiles it. Name the method that calls it"
                : null;
        }

        // Harmony writes a filter back as an ordinary block, which the runtime refuses.
        private static bool HasExceptionFilter(MethodBase body)
        {
            return body.GetMethodBody().ExceptionHandlingClauses
                .Any(clause => clause.Flags == ExceptionHandlingClauseOptions.Filter);
        }

        private static bool HasBurstAttribute(MemberInfo member)
        {
            return member.GetCustomAttributes(false).Any(attribute => attribute.GetType().FullName == BurstAttributeName);
        }

        private bool IsWorthTellingApart(MethodBase body, IReadOnlyList<StatementStart> statements)
        {
            // A patch would keep the runtime from building the method into its caller, so the measured code would be slower
            // than the real one.
            if (InlinedMethods.IsLikelyInlined(body))
            {
                return false;
            }

            // Nobody can change the code of a downloaded package, unless they asked for that very package.
            return !statements[0].IsInPackageCache || _namedAssemblies.Contains(body.Module.Assembly);
        }
    }
}
