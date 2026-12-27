using System;
using System.Reflection;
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
        private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        /// <summary>
        /// What: messages held by a finished build of the running Unity version are returned with their type and
        /// text, so a Unity version that changes these internal types fails here.
        /// </summary>
        [Test]
        public void Read_WithAFinishedUnityBuild_ReturnsItsMessages()
        {
            object build = CreateFinishedBuild("sample build error");

            CompilerMessage[] messages = FinishedCompilationMessageReader.Read(build);

            Assert.That(messages, Is.Not.Null);
            Assert.That(messages, Has.Length.EqualTo(1));
            Assert.That(messages[0].type, Is.EqualTo(CompilerMessageType.Error));
            Assert.That(messages[0].message, Does.Contain("sample build error"));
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

        private static object CreateFinishedBuild(string errorText)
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
            nodes.SetValue(result, Array.CreateInstance(nodes.PropertyType.GetElementType(), 0));

            object build = Activator.CreateInstance(buildType, nonPublic: true);
            MethodInfo fromResult = typeof(Task).GetMethod(nameof(Task.FromResult)).MakeGenericMethod(resultType);
            SetProperty(build, "TaskObject", fromResult.Invoke(null, new[] { result }));
            return build;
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
