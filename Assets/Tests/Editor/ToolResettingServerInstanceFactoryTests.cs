using System.Collections.Generic;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.Application;
using io.github.hatayama.UnityCliLoop.CompositionRoot;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Test fixture that verifies when the bundled tools' server-scoped state is dropped.
    /// </summary>
    public sealed class ToolResettingServerInstanceFactoryTests
    {
        /// <summary>
        /// Verifies the tools are reset before every server is created, so no server that already answers requests
        /// loses the runtime of a command it is running.
        /// </summary>
        [Test]
        public void Create_ShouldResetToolsBeforeEveryServer()
        {
            List<string> calls = new List<string>();
            ToolResettingServerInstanceFactory factory = new ToolResettingServerInstanceFactory(
                new RecordingFactory(calls),
                () => calls.Add("reset"));

            factory.Create();
            factory.Create();

            Assert.That(calls, Is.EqualTo(new[] { "reset", "create", "reset", "create" }));
        }

        private sealed class RecordingFactory : IUnityCliLoopServerInstanceFactory
        {
            private readonly List<string> _calls;

            internal RecordingFactory(List<string> calls)
            {
                _calls = calls;
            }

            public IUnityCliLoopServerInstance Create()
            {
                _calls.Add("create");
                return null;
            }
        }
    }
}
