using System;
using System.Collections;
using System.Linq;
using System.Reflection;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Pure reflection lookup for the runs that the Test Framework has not ended yet. Separated so unit tests can
    /// exercise TF version differences without Unity assemblies.
    /// </summary>
    internal static class TestRunnerActiveRunLookup
    {
        // Why this list and not TestRunnerApi.IsRunActive(): in TF 1.1 that method only knows runs started from the
        // command line, and in TF 2.0 it takes other arguments. Every version keeps a run in this list until its
        // last cleanup step is done.
        public const string RunHolderTypeName = "UnityEditor.TestTools.TestRunner.TestRun.TestJobDataHolder";

        private const BindingFlags InstanceMember =
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        /// <summary>
        /// Returns a reader for the GUIDs of the runs that have not ended, their cleanup included; it must be called
        /// on the Unity main thread. Returns null when the type is missing or does not have the known shape.
        /// </summary>
        public static Func<string[]> Resolve(Type runHolderType)
        {
            // Why FlattenHierarchy: the holder inherits this property from ScriptableSingleton.
            PropertyInfo holder = runHolderType?.GetProperty(
                "instance",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.FlattenHierarchy);
            FieldInfo runs = runHolderType?.GetField("TestRuns", InstanceMember);
            Type runType = runs?.FieldType.GetGenericArguments().FirstOrDefault();
            FieldInfo guid = runType?.GetField("guid", InstanceMember);
            FieldInfo isRunning = runType?.GetField("isRunning", InstanceMember);
            if (holder == null || guid?.FieldType != typeof(string) || isRunning?.FieldType != typeof(bool))
            {
                return null;
            }

            return () => ((IEnumerable)runs.GetValue(holder.GetValue(null)))
                .Cast<object>()
                .Where(run => (bool)isRunning.GetValue(run))
                .Select(run => (string)guid.GetValue(run))
                .ToArray();
        }
    }
}
