using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEditor.Compilation;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Reads every compiler message of a finished compilation from the build Unity passes to
    /// CompilationPipeline.compilationFinished.
    /// Why not only assemblyCompilationFinished: Unity raises it for assemblies that failed or whose output
    /// changed. A clean build recompiles every assembly, but most outputs stay identical, so their warnings
    /// never reach that callback.
    /// Why reflection: Unity has no public API for these messages, and it writes them to the Console only
    /// after the finished callback, when the result must already be stored for the coming domain reload.
    /// </summary>
    internal static class FinishedCompilationMessageReader
    {
        private const BindingFlags InstanceMember =
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags StaticMember =
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const string ScriptCompilationNamespace = "UnityEditor.Scripting.ScriptCompilation.";

        /// <summary>
        /// Returns the messages in the form the public callbacks use, or null when the running Unity version
        /// does not have the expected members.
        /// </summary>
        internal static CompilerMessage[] Read(object compilationContext)
        {
            if (ReadProperty(compilationContext, "TaskObject") is not Task buildTask ||
                buildTask.Status != TaskStatus.RanToCompletion)
            {
                return null;
            }

            object buildResult = ReadProperty(buildTask, "Result");
            System.Reflection.Assembly editorAssembly = typeof(CompilationPipeline).Assembly;
            object editorCompilation = editorAssembly
                .GetType(ScriptCompilationNamespace + "EditorCompilationInterface")?
                .GetProperty("Instance", StaticMember)?
                .GetValue(null);
            object parsedMessages = InvokeStatic(
                editorAssembly.GetType(ScriptCompilationNamespace + "BeeScriptCompilation"),
                "ParseAllNodeResultsIntoCompilerMessages",
                ReadProperty(buildResult, "BeeDriverMessages"),
                ReadProperty(buildResult, "NodeFinishedMessages"),
                editorCompilation);
            if (parsedMessages is not object[] messagesByNode)
            {
                return null;
            }

            return ConvertToPublicMessages(editorCompilation.GetType(), messagesByNode);
        }

        private static CompilerMessage[] ConvertToPublicMessages(Type editorCompilationType, object[] messagesByNode)
        {
            List<CompilerMessage> messages = new();
            foreach (object nodeMessages in messagesByNode)
            {
                if (InvokeStatic(editorCompilationType, "ConvertCompilerMessages", nodeMessages)
                    is not CompilerMessage[] converted)
                {
                    return null;
                }

                messages.AddRange(converted);
            }

            return messages.ToArray();
        }

        private static object ReadProperty(object target, string propertyName)
        {
            return target?.GetType().GetProperty(propertyName, InstanceMember)?.GetValue(target);
        }

        // Passes only the leading arguments the method takes, because newer Unity versions dropped the last one of
        // the parser. Returns null for any other signature: a version like that must read as "not exposed" instead of
        // throwing inside Unity's compilation callback.
        private static object InvokeStatic(Type type, string methodName, params object[] arguments)
        {
            MethodInfo method = type?.GetMethods(StaticMember).FirstOrDefault(candidate =>
                candidate.Name == methodName && TakesLeadingArguments(candidate.GetParameters(), arguments));
            return method?.Invoke(null, arguments.Take(method.GetParameters().Length).ToArray());
        }

        private static bool TakesLeadingArguments(ParameterInfo[] parameters, object[] arguments)
        {
            return parameters.Length > 0 &&
                   parameters.Length <= arguments.Length &&
                   parameters.Zip(arguments, (parameter, argument) => parameter.ParameterType.IsInstanceOfType(argument))
                       .All(isAccepted => isAccepted);
        }
    }
}
