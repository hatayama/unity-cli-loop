using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

using HarmonyLib;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// A method whose statements are measured. It remembers the code its statements were found in, and only adds the clock
    /// to that code.
    /// </summary>
    internal sealed class MeasuredMethod
    {
        private readonly RunningBody _running;
        private readonly string[] _instructions;

        /// <summary>The method to patch.</summary>
        internal MethodBase Target => _running.Target;

        /// <summary>The method that holds the measured code.</summary>
        internal MethodBase Body => _running.Body;

        /// <summary>Whether it is an iterator or async method that a hot reload replaced.</summary>
        internal bool HasReloadedStateMachine => _running.Reloaded != null && _running.Body != _running.Reloaded;

        /// <summary>Whether it is a method the caller named, and not one that method uses.</summary>
        internal bool IsNamed { get; }

        internal IReadOnlyList<StatementStart> Statements { get; }

        /// <summary>The slot of the first statement. Those of the others follow in order.</summary>
        internal int FirstSlot { get; }

        /// <summary>The methods its code calls or passes on, for example as a lambda.</summary>
        internal IReadOnlyList<MethodBase> UsedMethods { get; }

        /// <summary>Whether the clock is in the code that runs now.</summary>
        internal bool HasClock { get; private set; }

        /// <summary>Whether other code ran in place of the measured one at some time.</summary>
        internal bool HasChanged { get; private set; }

        /// <param name="code">The instructions of the running code, before anything is added to them.</param>
        internal MeasuredMethod(
            RunningBody running,
            bool isNamed,
            IReadOnlyList<CodeInstruction> code,
            IReadOnlyList<StatementStart> statements,
            int firstSlot)
        {
            _running = running;
            _instructions = code.Select(NameOf).ToArray();
            IsNamed = isNamed;
            Statements = statements;
            FirstSlot = firstSlot;
            UsedMethods = code.Select(instruction => instruction.operand).OfType<MethodBase>().ToArray();
        }

        /// <summary>
        /// Adds the clock to the code Harmony is about to run for the target, unless it is not the code the statements were
        /// read from. Then their places are unknown, and the code stays as it is.
        /// </summary>
        internal void AddClockTo(List<CodeInstruction> code)
        {
            // A hot reload that copied its code into the method put a call counter in front of it.
            int bodyStart = _running.Reloaded != null && Target == _running.Declared
                ? HotReloadPausePointCoordination.HotReloadSide?.GetTransplantPreambleLength(Target) ?? 0
                : 0;
            HasClock = IsReloadCurrent() && IsMeasuredCode(code, bodyStart);
            if (!HasClock)
            {
                HasChanged = true;
                return;
            }

            // From the last to the first, so that the indexes of the statements before stay right.
            for (int i = Statements.Count - 1; i >= 0; i--)
            {
                LineClockInjection.InsertStep(code, bodyStart + Statements[i].InstructionIndex, FirstSlot + i);
            }

            LineClockInjection.InsertBegin(code, IsNamed);
        }

        /// <summary>
        /// Notices a hot reload that sent the calls somewhere else without touching the patched method.
        /// </summary>
        internal void CheckForReload()
        {
            HasChanged |= !IsReloadCurrent();
        }

        private bool IsReloadCurrent()
        {
            MethodBase current = HotReloadPausePointCoordination.HotReloadSide?.GetActiveShimForMethod(_running.Declared);
            return Equals(current, _running.Reloaded);
        }

        private bool IsMeasuredCode(List<CodeInstruction> code, int bodyStart)
        {
            return code.Count == bodyStart + _instructions.Length
                && !_instructions.Where((name, index) => name != NameOf(code[bodyStart + index])).Any();
        }

        // A hot reload replaces the short forms for local variables and jumps, which does not move any statement.
        private static string NameOf(CodeInstruction instruction)
        {
            string name = instruction.opcode.Name;
            bool isLocal = name.StartsWith("ldloc", StringComparison.Ordinal) || name.StartsWith("stloc", StringComparison.Ordinal);
            bool isShortJump = instruction.opcode.OperandType == OperandType.ShortInlineBrTarget;
            return isLocal || isShortJump ? name.Split('.')[0] : name;
        }
    }
}
