using System;
using System.Collections.Generic;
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
            object[] parseArguments =
            {
                ReadProperty(buildResult, "BeeDriverMessages"),
                ReadProperty(buildResult, "NodeFinishedMessages"),
                editorCompilation
            };
            MethodInfo parse = FindStaticMethod(
                editorAssembly.GetType(ScriptCompilationNamespace + "BeeScriptCompilation"),
                "ParseAllNodeResultsIntoCompilerMessages",
                parseArguments);
            if (parse?.Invoke(null, parseArguments) is not object[] messagesByNode)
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
                object[] convertArguments = { nodeMessages };
                MethodInfo convert = FindStaticMethod(
                    editorCompilationType,
                    "ConvertCompilerMessages",
                    convertArguments);
                if (convert?.Invoke(null, convertArguments) is not CompilerMessage[] converted)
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

        // Why the arguments are checked: a Unity version with another signature must read as "not exposed"
        // instead of throwing inside Unity's compilation callback.
        private static MethodInfo FindStaticMethod(Type type, string methodName, object[] arguments)
        {
            MethodInfo method = type?.GetMethod(methodName, StaticMember);
            if (method == null)
            {
                return null;
            }

            ParameterInfo[] parameters = method.GetParameters();
            if (parameters.Length != arguments.Length)
            {
                return null;
            }

            for (int i = 0; i < parameters.Length; i++)
            {
                if (!parameters[i].ParameterType.IsInstanceOfType(arguments[i]))
                {
                    return null;
                }
            }

            return method;
        }
    }
}
