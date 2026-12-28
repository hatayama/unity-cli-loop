using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Where the code is that runs when a method is called. A hot reload can have replaced it, and an iterator or async
    /// method only starts code that lives in another one.
    /// </summary>
    internal sealed class RunningBody
    {
        /// <summary>The method as the scripts declare it.</summary>
        internal MethodBase Declared { get; }

        /// <summary>What a hot reload put in its place, or null.</summary>
        internal MethodBase Reloaded { get; }

        /// <summary>The method that holds the code.</summary>
        internal MethodBase Body { get; }

        /// <summary>The method to patch to add something to that code.</summary>
        internal MethodBase Target { get; }

        private RunningBody(MethodBase declared, MethodBase reloaded, MethodBase body, MethodBase target)
        {
            Declared = declared;
            Reloaded = reloaded;
            Body = body;
            Target = target;
        }

        /// <summary>
        /// Returns null when a hot reload replaced the method and its code is not known any more.
        /// </summary>
        internal static RunningBody Find(MethodBase declared, RunningCodeSymbols symbols, ScriptFiles files)
        {
            MethodBase compiledBody = FindStateMachineBody(declared) ?? declared;
            MethodBase reloaded = HotReloadPausePointCoordination.HotReloadSide?.GetActiveShimForMethod(declared);
            if (reloaded == null)
            {
                return new RunningBody(declared, null, compiledBody, compiledBody);
            }

            HotReloadShimFileLookup reload = FindReload(compiledBody, symbols, files);
            HotReloadShimMethodLookup entry = reload?.Methods.FirstOrDefault(method => Equals(method.OriginalMethod, declared));
            if (entry == null)
            {
                return null;
            }

            symbols.Add(reload);
            MethodBase stateMachineBody = FindStateMachineBody(reloaded);
            if (stateMachineBody != null)
            {
                return new RunningBody(declared, reloaded, stateMachineBody, stateMachineBody);
            }

            // Either the declared method forwards its calls, or the new code was copied into it.
            return new RunningBody(declared, reloaded, reloaded, entry.IsDelegation ? reloaded : declared);
        }

        private static HotReloadShimFileLookup FindReload(MethodBase compiledBody, RunningCodeSymbols symbols, ScriptFiles files)
        {
            IReadOnlyList<StatementStart> statements = symbols.ReadStatements(compiledBody);
            return statements.Count == 0
                ? null
                : HotReloadPausePointCoordination.HotReloadSide.GetShimLookupForFile(files.GetAssetPath(statements[0].Document.Url));
        }

        private static MethodBase FindStateMachineBody(MethodBase method)
        {
            return method.GetCustomAttribute<StateMachineAttribute>()?.StateMachineType
                .GetMethod("MoveNext", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        }
    }
}
