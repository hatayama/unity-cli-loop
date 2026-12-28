using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor.Compilation;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Tests reading the messages of a finished compilation against the build types of the running Unity version.
    /// </summary>
    [TestFixture]
    public sealed class FinishedCompilationMessageReaderTests
    {
        private const int LogSize = 4096;
        private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        /// <summary>
        /// What: the message of the build itself and the warnings of every compiled assembly are all returned, so
        /// neither a reader that stops early nor a Unity version that changes these internal types goes unnoticed.
        /// </summary>
        [Test]
        public void Read_WithWarningsInSeveralAssemblies_ReturnsAllOfThem()
        {
            object build = CreateFinishedBuild(
                "sample build error",
                "Assets/First.cs(3,5): warning CS0168: first\nAssets/First.cs(4,5): warning CS0168: second",
                "",
                "Assets/Last.cs(7,9): warning CS0414: last");

            CompilerMessage[] messages = FinishedCompilationMessageReader.Read(build);

            Assert.That(messages, Is.Not.Null);
            Assert.That(
                messages.Select(message => (message.type, message.file, message.line)),
                Is.EqualTo(new[]
                {
                    (CompilerMessageType.Error, messages[0].file, messages[0].line),
                    (CompilerMessageType.Warning, "Assets/First.cs", 3),
                    (CompilerMessageType.Warning, "Assets/First.cs", 4),
                    (CompilerMessageType.Warning, "Assets/Last.cs", 7)
                }));
            Assert.That(messages[0].message, Does.Contain("sample build error"));
            Assert.That(messages[3].message, Does.Contain("CS0414: last"));
        }

        /// <summary>
        /// What: a context without the expected members reads as "not exposed" instead of as "no messages".
        /// </summary>
        [Test]
        public void Read_WithAnUnknownContext_ReturnsNull()
        {
            Assert.That(FinishedCompilationMessageReader.Read(new object()), Is.Null);
            Assert.That(FinishedCompilationMessageReader.Read(null), Is.Null);
        }

        private static object CreateFinishedBuild(string errorText, params string[] compilerOutputs)
        {
            Type buildType = FindType("Bee.BeeDriver.ActiveBuild");
            Type resultType = FindType("Bee.BeeDriver.BeeDriverResult");
            Type messageType = resultType.GetNestedType("Message", BindingFlags.Public | BindingFlags.NonPublic);
            Type messageKindType = resultType.GetNestedType("MessageKind", BindingFlags.Public | BindingFlags.NonPublic);

            Array driverMessages = Array.CreateInstance(messageType, 1);
            driverMessages.SetValue(
                Activator.CreateInstance(
                    messageType,
                    AnyInstance,
                    null,
                    new[] { errorText, Enum.Parse(messageKindType, "Error") },
                    null),
                0);
            object result = Activator.CreateInstance(resultType, nonPublic: true);
            SetProperty(result, "BeeDriverMessages", driverMessages);
            PropertyInfo nodes = resultType.GetProperty("NodeFinishedMessages", AnyInstance);
            nodes.SetValue(result, CreateCompilerNodes(nodes.PropertyType.GetElementType(), compilerOutputs));

            object build = Activator.CreateInstance(buildType, nonPublic: true);
            MethodInfo fromResult = typeof(Task).GetMethod(nameof(Task.FromResult)).MakeGenericMethod(resultType);
            SetProperty(build, "TaskObject", fromResult.Invoke(null, new[] { result }));
            return build;
        }

        // Unity keeps the texts of build nodes in a byte log and gives each node positions into it, so the nodes
        // are built on a log that holds the wanted texts.
        private static Array CreateCompilerNodes(Type nodeType, string[] compilerOutputs)
        {
            Type logType = FindType("Bee.BinLog.BinLogReader");
            FieldInfo storageField = logType.GetField("_binLogStorage", AnyInstance);
            object storage = Activator.CreateInstance(storageField.FieldType, LogSize);
            List<byte[]> chunks = (List<byte[]>)storageField.FieldType.GetField("_chunks", AnyInstance).GetValue(storage);
            object log = FormatterServices.GetUninitializedObject(logType);
            storageField.SetValue(log, storage);

            // Position 0 means "no text" to Unity.
            int position = sizeof(int);
            int annotationPosition = position;
            position = WriteText(chunks[0], position, "Csc Library/Sample.dll");
            Array nodes = Array.CreateInstance(nodeType, compilerOutputs.Length);
            for (int i = 0; i < compilerOutputs.Length; i++)
            {
                object node = CreateNode(nodeType, log, annotationPosition, position);
                nodes.SetValue(node, i);
                position = WriteText(chunks[0], position, compilerOutputs[i]);
            }

            return nodes;
        }

        private static object CreateNode(Type nodeType, object log, int annotationPosition, int outputPosition)
        {
            Type infoType = nodeType.GetProperty("Node", AnyInstance).PropertyType;
            object info = CreateLogEntry(infoType, "_nodeInfoMessageRaw", "annotation", annotationPosition, log);
            object node = CreateLogEntry(nodeType, "_nodeFinishedMessageRaw", "output", outputPosition, log);
            nodeType.GetField("<Node>k__BackingField", AnyInstance).SetValue(node, info);
            return node;
        }

        private static object CreateLogEntry(Type type, string rawFieldName, string textName, int position, object log)
        {
            FieldInfo rawField = type.GetField(rawFieldName, AnyInstance);
            object raw = Activator.CreateInstance(rawField.FieldType);
            FieldInfo textField = rawField.FieldType.GetField(textName, AnyInstance);
            object text = Activator.CreateInstance(textField.FieldType);
            textField.FieldType.GetField("position_in_stream", AnyInstance).SetValue(text, position);
            textField.SetValue(raw, text);

            object entry = Activator.CreateInstance(type);
            type.GetField("_host", AnyInstance).SetValue(entry, log);
            rawField.SetValue(entry, raw);
            return entry;
        }

        // Writes the length and the text, and returns the next position that is aligned for a length.
        private static int WriteText(byte[] log, int position, string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            BitConverter.GetBytes(bytes.Length).CopyTo(log, position);
            bytes.CopyTo(log, position + sizeof(int));
            int end = position + sizeof(int) + bytes.Length;
            return (end + sizeof(int) - 1) / sizeof(int) * sizeof(int);
        }

        private static void SetProperty(object target, string name, object value)
        {
            target.GetType().GetProperty(name, AnyInstance).SetValue(target, value);
        }

        private static Type FindType(string fullName)
        {
            foreach (System.Reflection.Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(fullName);
                if (type != null)
                {
                    return type;
                }
            }

            throw new InvalidOperationException($"{fullName} was not found in the loaded assemblies.");
        }
    }
}
