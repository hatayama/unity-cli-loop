using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

using HarmonyLib;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Adds the clock to measured methods while the game runs, and takes it out again. It is static because Harmony only
    /// calls static methods to rewrite code, and hands them nothing but the method.
    /// </summary>
    internal static class LineClockInjection
    {
        private const string HarmonyId = "io.github.hatayama.uloop.line-timing";

        private static readonly Harmony Patcher = new Harmony(HarmonyId);
        private static readonly MethodInfo BeginNamedMethod = Find(typeof(LineClock), nameof(LineClock.BeginNamedMethod));
        private static readonly MethodInfo BeginCalledMethod = Find(typeof(LineClock), nameof(LineClock.BeginCalledMethod));
        private static readonly MethodInfo Step = Find(typeof(LineClock), nameof(LineClock.Step));

        private static readonly Dictionary<MethodBase, MeasuredMethod> MethodsByTarget =
            new Dictionary<MethodBase, MeasuredMethod>();

        /// <summary>
        /// Adds the clock to a method. Returns why that was not possible, or null. Then the method is as it was before.
        /// </summary>
        internal static string Add(MeasuredMethod method)
        {
            MethodsByTarget.Add(method.Target, method);
            try
            {
                Patcher.Patch(
                    method.Target,
                    new HarmonyMethod(Find(typeof(LineClock), nameof(LineClock.Enter))),
                    null,
                    new HarmonyMethod(Find(typeof(LineClockInjection), nameof(AddClock))) { priority = Priority.Last },
                    new HarmonyMethod(Find(typeof(LineClock), nameof(LineClock.Exit))));
            }
            catch (Exception exception)
            {
                // Whether Harmony can rebuild a method shows only when it does, and one that it cannot rebuild must not end
                // the command with the other methods still patched.
                Remove(method);
                return $"its code cannot be rewritten ({exception.GetBaseException().Message})";
            }

            if (method.HasClock)
            {
                return null;
            }

            Remove(method);
            return "a pause point or another patch has changed its code. Clear the pause point first";
        }

        /// <summary>
        /// Takes the clock out of a method. Without another patch the method then runs its own compiled code again.
        /// </summary>
        internal static void Remove(MeasuredMethod method)
        {
            // Unpatch rebuilds the method even when nothing is in it, which fails again when that is why nothing is in it.
            if (Harmony.GetPatchInfo(method.Target)?.Owners.Contains(HarmonyId) == true)
            {
                Patcher.Unpatch(method.Target, HarmonyPatchType.All, HarmonyId);
                if (Harmony.GetPatchInfo(method.Target).Owners.Count == 0)
                {
                    RebuiltCode.Restore(method.Target);
                }
            }

            MethodsByTarget.Remove(method.Target);
        }

        /// <summary>
        /// Lets the clock know when the statement at the index begins.
        /// </summary>
        internal static void InsertStep(List<CodeInstruction> code, int index, int slot)
        {
            CodeInstruction statement = code[index];
            CodeInstruction step = new CodeInstruction(OpCodes.Ldc_I4, slot);

            // A jump to the statement, or a try block that starts with it, must not leave out its step. The end of a block
            // belongs to the last instruction in it.
            step.labels.AddRange(statement.labels);
            step.blocks.AddRange(statement.blocks.Where(IsStart));
            statement.labels.Clear();
            statement.blocks.RemoveAll(IsStart);

            code.Insert(index, step);
            code.Insert(index + 1, new CodeInstruction(OpCodes.Call, Step));
        }

        /// <summary>
        /// Lets the clock know when the body begins. A loop back to the first statement does not begin it again.
        /// </summary>
        internal static void InsertBegin(List<CodeInstruction> code, bool isNamedMethod)
        {
            code.Insert(0, new CodeInstruction(OpCodes.Call, isNamedMethod ? BeginNamedMethod : BeginCalledMethod));
        }

        private static IEnumerable<CodeInstruction> AddClock(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            List<CodeInstruction> code = instructions.ToList();
            MethodsByTarget[original].AddClockTo(code);
            return code;
        }

        private static bool IsStart(ExceptionBlock block)
        {
            return block.blockType != ExceptionBlockType.EndExceptionBlock;
        }

        private static MethodInfo Find(Type type, string name)
        {
            return type.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)
                ?? throw new MissingMethodException(type.Name, name);
        }
    }
}
