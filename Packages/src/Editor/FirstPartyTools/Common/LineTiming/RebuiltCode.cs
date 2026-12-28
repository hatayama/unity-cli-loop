using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

using HarmonyLib;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Knows the rebuilt copies that Harmony lets run in place of changed methods. A copy has no debug information, so
    /// nothing that happens in it has a file and a line.
    /// It is static because it only reads records that Harmony keeps for the whole domain. Harmony has no public access to
    /// them; its library is part of this package, so they cannot change on their own.
    /// </summary>
    public static class RebuiltCode
    {
        private static readonly IDictionary Detours =
            (IDictionary)ReadRecords("HarmonyLib.PatchTools", "detours");

        private static readonly Dictionary<long, MethodBase[]> CopiesByCodeStart =
            (Dictionary<long, MethodBase[]>)ReadRecords("HarmonyLib.HarmonySharedState", "originalsMono");

        /// <summary>
        /// Returns the method whose copy starts at the address, or null when no copy does.
        /// </summary>
        public static MethodBase FindOriginal(long codeStart)
        {
            // Harmony takes the same locks.
            lock (CopiesByCodeStart)
            {
                return CopiesByCodeStart.TryGetValue(codeStart, out MethodBase[] copy) ? copy[0] : null;
            }
        }

        /// <summary>
        /// Lets a method run its own compiled code again. Harmony itself goes on with a copy when the last patch is gone.
        /// Only call it for a method without patches.
        /// </summary>
        internal static void Restore(MethodBase method)
        {
            lock (Detours)
            {
                if (Detours[method] is IDisposable detour)
                {
                    detour.Dispose();
                    Detours.Remove(method);
                }
            }
        }

        private static object ReadRecords(string typeName, string fieldName)
        {
            FieldInfo field = typeof(Harmony).Assembly.GetType(typeName, true)
                .GetField(fieldName, BindingFlags.Static | BindingFlags.NonPublic);
            return field?.GetValue(null) ?? throw new MissingFieldException(typeName, fieldName);
        }
    }
}
